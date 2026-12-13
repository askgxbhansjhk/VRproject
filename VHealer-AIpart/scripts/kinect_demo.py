"""只用 Kinect 的现场演示：站到相机前做一次保龄球动作，立刻出分、出图。

不经过 Unity、不经过 socket 服务器，直接用 pykinect2 读取 Kinect v2 的 25 个关节，
喂给比对会话，最后打印报告并打开对比图。

用法：
    python -m scripts.kinect_demo              # 真机（需要 Kinect v2 + Kinect SDK 2.0）
    python -m scripts.kinect_demo --simulate   # 没有硬件时，用标准数据回放演示流程

真机模式会先等人站稳（全身入镜）再倒计时，等多久不算进录制时长；
单次录制上限默认 15 秒，可用 --max-seconds 调整，等待上限用 --ready-timeout 调整。
"""

import argparse
import json
import os
import sys
import time
from pathlib import Path

import numpy as np

# 允许从任意工作目录运行
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare.io import list_utd_files, load_template, load_utd_mat  # noqa: E402
from compare.joints import utd_to_kinect  # noqa: E402
from compare.report import format_report  # noqa: E402
from compare.session import ComparisonSession  # noqa: E402
from compare.template import DEFAULT_TEMPLATE  # noqa: E402
from compare.visualize import plot_comparison  # noqa: E402


READY_FRAMES = 15        # 连续这么多帧都看到完整人体，才算站稳（约 0.5 秒）
MIN_BODY_SPAN_M = 1.0    # 头顶到脚尖的可见高度；低于它说明大半个身子在画面外
MIN_VALID_JOINTS = 20    # 25 个关节里至少这么多个有有效坐标（Kinect 丢关节时给 0,0,0）


def stage_of(progress: float) -> str:
    if progress is None:
        return "等待动作开始"
    if progress < 0.2:
        return "准备/持球"
    if progress < 0.45:
        return "助走/引臂"
    if progress < 0.65:
        return "摆臂/出手"
    if progress < 0.9:
        return "随挥"
    return "收势"


def body_check(frame) -> tuple[bool, str]:
    """粗判这一帧是不是一个完整入镜的人，返回 (是否可用, 给用户看的说明)。

    只看骨架几何，不依赖 pykinect2 的 TrackingState：丢掉的关节在相机坐标系里
    是 (0,0,0)，先用长度过滤掉，再看竖直方向的跨度够不够一个人高。
    """
    f = np.asarray(frame, dtype=np.float64)
    if f.shape != (25, 3):
        return False, f"关节数据形状异常：{f.shape}"
    valid = np.linalg.norm(f, axis=1) > 1e-6
    n = int(valid.sum())
    if n < MIN_VALID_JOINTS:
        return False, f"只识别到 {n}/25 个关节，可能被遮挡、离得太远或光线太暗"
    span = float(f[valid, 1].max() - f[valid, 1].min())
    if span < MIN_BODY_SPAN_M:
        return False, f"只看到约 {span:.1f} m 高的身体，请后退让全身入镜"
    return True, f"全身已入镜（可见高度 {span:.1f} m）"


def wait_ready(source, timeout: float = 60.0) -> bool:
    """倒计时之前先等人站稳：连续 READY_FRAMES 帧都是完整人体才返回 True。

    这一步不计入录制时长，所以站着调整站位不会消耗掉单次录制上限。
    """
    print("\n" + "=" * 60)
    print(" 准备：请站到相机前，距离约 2.5–3.5 米，全身入镜")
    start = time.monotonic()
    last_draw = 0.0
    stable = 0
    hint = "还没检测到人，请站到镜头前"
    while True:
        frame = source.read()
        if frame is None:
            stable = 0
            hint = "还没检测到人，请站到镜头前"
        else:
            ok, why = body_check(frame)
            hint = why
            stable = stable + 1 if ok else 0
            if stable >= READY_FRAMES:
                print(f"   就绪：{why}".ljust(72))
                return True
        waited = time.monotonic() - start
        info = source.stats() if callable(getattr(source, "stats", None)) else None
        if info:
            # 区分“设备没出流”和“出流但画面里没人”，否则很容易误判成站位问题
            since = info.get("seconds_since_last")
            if info.get("available") is False:
                hint = "传感器不可用（红灯可能已灭）：检查供电、USB 3.0 口、是否有别的程序占用"
            elif since is None and waited > 3:
                hint = "传感器一直没有出流：检查供电与 USB 3.0 连接（红灯是否亮）"
            elif since is not None and since > 3:
                hint = f"传感器已 {since:.0f} 秒没有出流：检查供电与 USB 3.0 连接"
        if timeout and waited > timeout:
            print(f"   等待超时（{waited:.1f} 秒）：{hint}".ljust(72))
            return False
        now = time.monotonic()
        if now - last_draw > 0.1:          # 约 10Hz 刷新，别把终端刷爆
            last_draw = now
            line = f"   {waited:4.1f}s  {hint}"
            if 0 < stable < READY_FRAMES:
                line += f"（稳定 {stable}/{READY_FRAMES}）"
            print(line.ljust(72), end="\r", flush=True)
        time.sleep(0.01)


def recording_line(st: dict, seconds_without_body: float = 0.0) -> str:
    """录制中实时刷新的一行状态：时长、帧数、相位进度条、阶段。"""
    progress = st.get("progress")
    bar = 0 if progress is None else max(0, min(20, int(progress * 20)))
    line = (f"   {float(st.get('elapsed') or 0):4.1f}s  "
            f"{int(st.get('frames') or 0):3d} 帧  "
            f"[{'#' * bar}{'.' * (20 - bar)}] {stage_of(progress)}")
    if seconds_without_body > 1.5:
        line += "  · 未检测到人，请调整站位"
    elif progress is None:
        line += "  · 等待识别动作…"
    return line


# ---------------------------------------------------------------- 数据源
class KinectSource:
    """真实的 Kinect v2：返回 25x3 的米制坐标。

    默认走 SDK 直读（scripts.kinect_reader），绕开 pykinect2 后台线程里那个会偶发
    access violation 的缓冲重建逻辑；`--reader pykinect2` 可以退回旧实现对比。
    """

    ready_wait = True  # 真机要先等人站稳再倒计时

    def __init__(self, backend: str = "sdk"):
        self.backend = backend
        self._sdk = None
        self.runtime = None
        if backend == "sdk":
            from scripts.kinect_reader import BodyReader

            self._sdk = BodyReader()
            print(f"[Kinect] 已打开传感器（SDK 直读），"
                  f"最多同时跟踪 {self._sdk.max_body_count} 人")
        elif backend == "pykinect2":
            from pykinect2 import api, runtime

            self.runtime = runtime.PyKinectRuntime(api.FrameSourceTypes_Body)
            self._api = api
            print(f"[Kinect] 已打开传感器（pykinect2 线程），"
                  f"最多同时跟踪 {self.runtime.max_body_count} 人")
        else:
            raise ValueError(f"未知的读取方式：{backend}")

    def read(self):
        if self._sdk is not None:
            return self._sdk.read()
        if not self.runtime.has_new_body_frame():
            return None
        frame = self.runtime.get_last_body_frame()
        if frame is None:
            return None
        for i in range(self.runtime.max_body_count):
            body = frame.bodies[i]
            if body.is_tracked and body.joints:
                return np.array([[j.Position.x, j.Position.y, j.Position.z]
                                 for j in body.joints])
        return None

    def stats(self):
        """传感器健康状态（SDK 直读才有）；回放模式下没有。"""
        return self._sdk.stats() if self._sdk is not None else None

    def close(self):
        if self._sdk is not None:
            try:
                self._sdk.close()
            except Exception:
                pass
            return
        try:
            self.runtime.close()
        except Exception:
            pass


class ReplaySource:
    """没有硬件时：把一条标准录制伪装成 Kinect 实时数据。"""

    ready_wait = False  # 回放不需要等人体

    def __init__(self, case: str, fps: float = 30.0, fast: bool = False):
        mats = [p for p in list_utd_files("data/Skeleton") if p.match("a12_*.mat")]
        if not mats:
            raise FileNotFoundError("data/Skeleton 下没有 a12_*.mat")
        path = next((p for p in mats if p.stem.startswith(case)), mats[0])
        self.path = path
        self.frames = utd_to_kinect(load_utd_mat(path))
        self.fps = fps
        self.fast = fast
        self.i = 0
        self.name = path.name
        print(f"[Replay] 数据源：{path.name}（{len(self.frames)} 帧，"
              f"{len(self.frames) / fps:.1f} 秒）")

    def read(self):
        if not self.fast:
            time.sleep(1.0 / self.fps)
        if self.i < len(self.frames):
            f = self.frames[self.i]
            self.i += 1
            return f
        return self.frames[-1].copy()  # 播完后保持最后一帧，触发自动收尾

    def close(self):
        pass


def holdout_template(case_path: Path) -> Path:
    """演示模板排除被回放的那条录制，避免"自己比自己"拿到接近满分。"""
    from compare.template import build_template

    files = [p for p in list_utd_files("data/Skeleton")
             if p.match("a12_*.mat") and p != case_path]
    out = Path("compare/out/_sim_tpl.npz")
    build_template(files, out, verbose=False)
    print(f"[Replay] 演示模板已排除 {case_path.name}（{len(files)} 条参考），分数更真实")
    return out


# ---------------------------------------------------------------- 录制一次
def run_one(session: ComparisonSession, source, args) -> dict | None:
    for s in (3, 2, 1):
        print(f"   {s} ...", end="\r", flush=True)
        time.sleep(1)
    print("   开始！做一次保龄球动作（右手持球，向前摆臂出手）      ")

    session.start()
    session.last_result = None
    t_start = time.monotonic()
    last_draw = 0.0
    last_st = session.status()
    body_seen = time.monotonic()   # 最近一次读到人体的时刻
    warned_stall = False           # 掉线只提醒一次，别刷屏
    while session.state == "recording":
        frame = source.read()
        if frame is not None:
            body_seen = time.monotonic()
            warned_stall = False
            st = session.on_frame(frame)
        else:
            st = session.status()
        if st:
            last_st = st
        now = time.monotonic()      # 和 body_seen 同一个时钟，别混用 time.time()
        if now - body_seen > 3.0 and not warned_stall:
            warned_stall = True
            info = source.stats() if callable(getattr(source, "stats", None)) else None
            tail = f"（传感器可用={info.get('available')}）" if info else ""
            print("\n   [警告] 已 3 秒没有新的人体帧" + tail
                  + "：若是传感器掉线，本次录制会作废，请检查供电 / USB 3.0 连接。")
        if now - last_draw > 0.1:
            last_draw = now
            print(recording_line(last_st, now - body_seen).ljust(78),
                  end="\r", flush=True)
        time.sleep(0.004)

    print(recording_line(last_st).ljust(78))   # 把进度条定格并换行，别让后面的输出盖掉它
    frames = int(last_st.get("frames") or 0)
    elapsed = time.monotonic() - t_start       # 收尾后 status() 的 elapsed 会归零，自己算
    reason = getattr(session, "last_reason", "") or ""
    tail = f"（{reason}）" if reason else ""
    print(f"   采集 {frames} 帧 / {elapsed:.1f} 秒{tail}，正在比对 ...")
    if frames == 0:
        print("   [提示] 整个录制过程都没读到人体：确认有人站在相机前、全身在画面内。")

    end = time.monotonic() + 15
    while session.state != "idle" and time.monotonic() < end:
        time.sleep(0.05)
    if session.state != "idle":
        print("   [警告] 比对超过 15 秒仍未结束，本次结果可能不完整。")
    if session.last_result is None:
        print("   [提示] 这次没有产出结果：帧数太少或比对失败，建议重做一次。")
    return session.last_result


def save_outputs(session: ComparisonSession, result: dict, out_dir: Path,
                 title: str, open_it: bool) -> None:
    out_dir.mkdir(parents=True, exist_ok=True)
    stamp = time.strftime("%Y%m%d_%H%M%S")
    report_path = out_dir / f"kinect_{stamp}.json"
    report_path.write_text(json.dumps(result, ensure_ascii=False, indent=2),
                           encoding="utf-8")

    png = None
    if session.last_canonical is not None:
        png = out_dir / f"kinect_{stamp}.png"
        plot_comparison(session.last_canonical, load_template(DEFAULT_TEMPLATE),
                        result, png, title=title)
    print(f"   报告：{report_path}")
    if png:
        print(f"   对比图：{png}")
        if open_it:
            try:
                os.startfile(str(png))  # 直接弹出来，演示时最省事
            except Exception:
                pass


# ---------------------------------------------------------------- 入口
def main() -> int:
    # 真机链路一旦出现原生崩溃（访问冲突），Python 的 traceback 是打不出来的；
    # 打开 faulthandler 后至少能在崩溃时看到当时的调用栈，方便定位。
    try:
        import faulthandler
        faulthandler.enable()
    except Exception:
        pass

    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--simulate", action="store_true", help="不用 Kinect，回放标准数据")
    ap.add_argument("--case", default="a12_s3_t2", help="--simulate 时回放哪条录制")
    ap.add_argument("--fast", action="store_true", help="--simulate 时不按 30fps 等待")
    ap.add_argument("--no-open", action="store_true", help="跑完不自动打开图片")
    ap.add_argument("--out", default="compare/out")
    ap.add_argument("--ready-timeout", type=float, default=60.0,
                    help="真机模式下最多等多久让人站好（秒，0 = 一直等）")
    ap.add_argument("--max-seconds", type=float, default=15.0,
                    help="单次动作最长录制时长（秒）")
    ap.add_argument("--reader", choices=["sdk", "pykinect2"], default="sdk",
                    help="真机读帧方式：sdk = SDK 直读（默认，稳定）；"
                         "pykinect2 = 旧的库内线程实现（会偶发崩溃）")
    args = ap.parse_args()

    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except Exception:
        pass

    print("=" * 60)
    print(" VHealer · 保龄球动作比对现场演示")
    print("=" * 60)

    source = None
    try:
        source = (ReplaySource(args.case, fast=args.fast) if args.simulate
                  else KinectSource(args.reader))
    except ImportError as e:
        print(f"\n[错误] 导入 pykinect2 失败：{e}")
        print(f"       当前解释器：{sys.executable}")
        print("       需要 jiang131072/pykinect2 提供的 api / runtime 模块；")
        print("       PyPI 上的 pykinect2 0.1.0 只有 PyKinectV2 / PyKinectRuntime，装了也会报这个错。")
        print("       推荐直接用项目自带环境：")
        print(r"       .\.venv312\Scripts\python.exe -m scripts.kinect_demo")
        print("       没有硬件时可以用：python -m scripts.kinect_demo --simulate")
        return 1
    except Exception as e:
        print(f"\n[错误] 打开数据源失败：{e}")
        if not args.simulate:
            print("       请确认 Kinect v2 已连接、Kinect SDK 2.0 已安装、pykinect2 可导入；")
            print("       没有硬件时可以用：python -m scripts.kinect_demo --simulate")
        return 1

    def on_result(r):
        print("\n" + format_report(r, title="本次动作 vs 标准保龄球"))

    session_kwargs = {}
    if args.simulate:
        session_kwargs["template_path"] = holdout_template(source.path)
    session = ComparisonSession(verbose=False, on_result=on_result,
                                max_seconds=args.max_seconds, **session_kwargs)

    try:
        while True:
            if getattr(source, "ready_wait", False):
                if not wait_ready(source, args.ready_timeout):
                    info = source.stats() if callable(getattr(source, "stats", None)) else None
                    if info and (info.get("available") is False
                                 or info.get("total_frames", 0) == 0):
                        print("\n[提示] 传感器没有出流，本次不录制。按顺序检查：")
                        print("       1) 电源适配器插好、指示灯亮；镜头那盏红外红灯是否亮起")
                        print("       2) 换主板原生 USB 3.0 口（蓝色），不要用 hub 或延长线")
                        print("       3) 拔掉电源和 USB，等 10 秒再插回（SDK 卡死时最有效）")
                        print("       4) 关掉其它占用设备的程序（Kinect Studio、另一个演示窗口）")
                        print("       5) 只想验证流程：python -m scripts.kinect_demo --simulate")
                    else:
                        print("\n[提示] 没有等到合适的人体画面，本次不录制。可以检查：")
                        print("       1) 相机前 2.5–3.5 米处有人站直、全身在画面内")
                        print("       2) 光线不要太暗，也不要正对强光/逆光")
                        print("       3) 只想验证流程不接硬件：python -m scripts.kinect_demo --simulate")
                    return 1
            result = run_one(session, source, args)
            if result:
                save_outputs(session, result, Path(args.out),
                             title="Kinect 采集 vs 标准保龄球", open_it=not args.no_open)
            ans = input("\n再做一次？[Enter 继续 / q 退出] ").strip().lower()
            if ans == "q":
                break
    except KeyboardInterrupt:
        print("\n已退出。")
    finally:
        source.close()
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
