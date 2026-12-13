"""直接基于 Kinect SDK 2.0 事件读取骨架帧，绕开 pykinect2 的后台线程。

为什么不用 `PyKinectRuntime`
---------------------------
pykinect2 的 runtime.py 在自己起的线程里做三件事：`GetAndRefreshBodyData` 把
IBody 指针写进一块 ctypes 缓冲、用这些指针构造 Python 对象、然后在**锁外**把
缓冲换成新的一块（代码里叫 "workaround for handling IBody referencing
exception"）。主线程随后通过 `get_last_body_frame()` 访问这些对象时，底层 COM
对象可能已经被释放，实测表现为：

    Windows fatal exception: access violation
      File "...pykinect2\\runtime.py", line 378 in kinect_frame_thread

即崩溃发生在库自己的线程里（`WaitForMultipleObjects`），Python 抓不到、也不会
打印 traceback。

这里的做法：在同一个线程里 "AcquireFrame -> GetJoints -> 立刻抄成 numpy ->
释放所有 COM 对象"，主线程只读 numpy 数组，永远不接触 COM 指针。

用法（单独自检）：
    python -m scripts.kinect_reader            # 打印 5 秒内的帧数与可见高度
    python -m scripts.kinect_reader --seconds 20
"""

import argparse
import ctypes
import threading
import time

import numpy as np

WAIT_OBJECT_0 = 0
WAIT_TIMEOUT = 258
WAIT_FAILED = 0xFFFFFFFF
JOINT_COUNT = 25


def _kernel32():
    k32 = ctypes.WinDLL("kernel32", use_last_error=True)
    k32.CreateEventW.restype = ctypes.c_void_p
    k32.CreateEventW.argtypes = [ctypes.c_void_p, ctypes.c_int,
                                 ctypes.c_int, ctypes.c_wchar_p]
    k32.SetEvent.argtypes = [ctypes.c_void_p]
    k32.SetEvent.restype = ctypes.c_int
    k32.CloseHandle.argtypes = [ctypes.c_void_p]
    k32.CloseHandle.restype = ctypes.c_int
    k32.WaitForMultipleObjects.argtypes = [ctypes.c_uint32,
                                           ctypes.POINTER(ctypes.c_void_p),
                                           ctypes.c_int, ctypes.c_uint32]
    k32.WaitForMultipleObjects.restype = ctypes.c_uint32
    return k32


class BodyReader:
    """后台线程收帧，主线程通过 read() 拿 25x3 的米制坐标（无新帧返回 None）。"""

    def __init__(self):
        from pykinect2 import api

        self._api = api
        self._k32 = _kernel32()
        self._lock = threading.Lock()
        self._latest = None
        self._seq = 0
        self._last_seq = 0
        self._error = None
        self._stop = threading.Event()
        self._total = 0      # 收到的原始体感帧（不管有没有人）
        self._with_body = 0  # 其中含被跟踪人体的帧
        self._last_event = 0.0

        sensor = ctypes.POINTER(api.IKinectSensor)()
        hr = ctypes.windll.kinect20.GetDefaultKinectSensor(ctypes.byref(sensor))
        if hr < 0 or not sensor:
            raise RuntimeError(f"找不到 Kinect 传感器（GetDefaultKinectSensor hr=0x{hr & 0xFFFFFFFF:08X}）")
        self._sensor = sensor
        self._sensor.Open()

        self._body_source = self._sensor.BodyFrameSource
        self.max_body_count = int(self._body_source.BodyCount)
        self._reader = self._body_source.OpenReader()
        handle = self._reader.SubscribeFrameArrived()
        if not handle or handle <= 0:
            raise RuntimeError(f"订阅体感帧事件失败（handle={handle}）")
        self._handle = handle

        self._close_event = self._k32.CreateEventW(None, False, False, None)
        if not self._close_event:
            raise RuntimeError("CreateEventW 失败")
        self._handles = (ctypes.c_void_p * 2)(self._close_event, handle)

        self._thread = threading.Thread(target=self._loop, name="kinect-body",
                                        daemon=True)
        self._thread.start()

    # ---------------- 主线程接口 ----------------
    def read(self):
        """有新的人体帧就返回 (25,3) float64，否则 None。"""
        with self._lock:
            if self._seq == self._last_seq or self._latest is None:
                return None
            self._last_seq = self._seq
            return self._latest.copy()

    def stats(self) -> dict:
        """实时统计：原始帧数、含人体帧数、最近一次收到帧的时间、传感器是否可用。"""
        with self._lock:
            total, with_body, last = self._total, self._with_body, self._last_event
        available = None
        try:
            available = bool(self._sensor.IsAvailable) if self._sensor is not None else False
        except Exception:
            available = None
        return {
            "total_frames": total,
            "body_frames": with_body,
            "seconds_since_last": (time.monotonic() - last) if last else None,
            "available": available,
            "error": self._error,
        }

    def close(self):
        if self._stop.is_set():
            return
        self._stop.set()
        self._k32.SetEvent(self._close_event)      # 先叫醒线程，再动句柄
        self._thread.join(timeout=2.0)
        try:
            self._reader.UnsubscribeFrameArrived(self._handle)
        except Exception:
            pass
        self._k32.CloseHandle(self._close_event)
        self._close_event = None
        self._reader = None
        self._body_source = None
        try:
            if self._sensor is not None:
                self._sensor.Close()
        except Exception:
            pass
        self._sensor = None

    # ---------------- 后台线程 ----------------
    def _loop(self):
        while not self._stop.is_set():
            rc = self._k32.WaitForMultipleObjects(2, self._handles, False, 200)
            if rc == WAIT_OBJECT_0:                 # close_event
                break
            if rc == WAIT_TIMEOUT:
                continue
            if rc != WAIT_OBJECT_0 + 1:             # body 事件以外的意外情况
                self._record_error(f"WaitForMultipleObjects rc=0x{rc:08X}")
                break
            try:
                self._grab()
            except Exception as e:                  # 单帧失败不该拖垮整个线程
                self._record_error(repr(e))

    def _grab(self):
        api = self._api
        data = self._reader.GetFrameArrivedEventData(self._handle)
        if data is None:
            return
        ref = data.FrameReference
        frame = ref.AcquireFrame() if ref is not None else None
        if frame is None:
            return
        with self._lock:
            self._total += 1
            self._last_event = time.monotonic()

        body_array = (ctypes.POINTER(api.IBody) * self.max_body_count)()
        frame.GetAndRefreshBodyData(self.max_body_count, body_array)

        picked = None
        for i in range(self.max_body_count):
            body = body_array[i]
            if not body:
                continue
            if not body.IsTracked:
                continue
            joints = (api._Joint * JOINT_COUNT)()
            body.GetJoints(JOINT_COUNT, ctypes.cast(joints, ctypes.POINTER(api._Joint)))
            picked = np.array([[j.Position.x, j.Position.y, j.Position.z]
                               for j in joints], dtype=np.float64)
            break

        # 所有 COM 引用都留在本线程、本函数里，出去之前全部丢掉
        body_array = None
        frame = None
        ref = None
        data = None

        if picked is None:
            return
        with self._lock:
            self._latest = picked
            self._seq += 1
            self._with_body += 1

    def _record_error(self, msg):
        self._error = msg
        print(f"[Kinect] 读帧异常：{msg}", flush=True)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--seconds", type=float, default=5.0, help="采样多少秒")
    args = ap.parse_args()

    reader = BodyReader()
    print(f"[reader] 已打开传感器，最多同时跟踪 {reader.max_body_count} 人；"
          f"采样 {args.seconds:.0f} 秒 ...")
    if reader.stats()["available"] is False:
        print("[reader] 警告：传感器报告“不可用”（红外红灯可能已灭）。"
              "常见原因：供电不足、USB 3.0 口/线材不稳、被其它程序占用。")
    print("[reader] 每秒一行：累计原始帧 / 其中含人体 / 最近一帧距今 / 传感器可用")
    t0 = time.monotonic()
    frames = 0
    last = None
    last_print = 0.0
    gaps = []
    last_total = 0
    while time.monotonic() - t0 < args.seconds:
        f = reader.read()
        if f is not None:
            frames += 1
            last = f
        now = time.monotonic()
        if now - last_print >= 1.0:
            st = reader.stats()
            since = st["seconds_since_last"]
            print(f"  {now - t0:4.1f}s  累计 {st['total_frames']:4d} 帧"
                  f"（含人体 {st['body_frames']:4d}）"
                  f"  最近一帧距今 {since if since is not None else -1:.2f}s"
                  f"  可用={st['available']}")
            if st["total_frames"] == last_total:
                gaps.append(round(now - t0, 1))
            last_total = st["total_frames"]
            last_print = now
        time.sleep(0.005)
    elapsed = time.monotonic() - t0
    st = reader.stats()
    reader.close()

    print(f"[reader] 结束：{elapsed:.1f} 秒内收到 {st['total_frames']} 个原始帧"
          f"（平均 {st['total_frames'] / elapsed:.1f} fps），"
          f"其中 {st['body_frames']} 帧含人体")
    if gaps:
        print(f"[reader] 出现过 {len(gaps)} 次“整秒没有新帧”，时间点：{gaps[:10]}")
    print(f"[reader] 错误：{st['error'] or '无'}")
    if last is not None:
        valid = np.linalg.norm(last, axis=1) > 1e-6
        span = float(last[valid, 1].max() - last[valid, 1].min())
        print(f"[reader] 最后一帧：有效关节 {int(valid.sum())}/25，"
              f"可见高度 {span:.2f} m，z 中位数 {float(np.median(last[valid, 2])):.2f} m")
        return 0
    if st["total_frames"] > 0:
        print("[reader] 传感器在出帧，但画面里没有被跟踪的人：站到 2.5–3.5 米、全身入镜")
        return 2
    print("[reader] 一个原始帧都没收到：传感器没在出流（供电/USB/驱动），不是脚本问题")
    return 3


if __name__ == "__main__":
    raise SystemExit(main())
