"""分阶段诊断 Kinect 采集链路：看出到底断在哪一步。

`kinect_demo` 在真机模式下如果直接闪退，说明进程是被原生代码杀掉的（访问冲突），
Python 的 traceback 打不出来。这个探针把流程拆成 4 段，每段都先打印再执行，
并打开 faulthandler —— 崩溃时它会打印当时的 Python 调用栈。

用法：
    python -m scripts.kinect_probe              # 最多等 30 秒让人出现
    python -m scripts.kinect_probe --wait 60    # 等更久
    python -m scripts.kinect_probe --frames 90  # 找到人后再收 90 帧

退出码：0 = 全流程通过，2 = 没检测到人，1 = 中途抛异常（有 traceback）。
"""

import argparse
import faulthandler
import sys
import time
import traceback
from pathlib import Path

faulthandler.enable()   # 原生崩溃时打印 Python 调用栈


def log(msg: str) -> None:
    print(f"[probe] {msg}", flush=True)


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--wait", type=float, default=30.0, help="等人出现的最长秒数")
    ap.add_argument("--frames", type=int, default=90, help="找到人后最多再收多少帧")
    args = ap.parse_args()

    root = Path(__file__).resolve().parents[1]
    sys.path.insert(0, str(root))
    from scripts.kinect_demo import KinectSource, body_check

    log("step 1/4：打开传感器")
    source = KinectSource()
    log("step 1/4：完成")

    log(f"step 2/4：轮询 body frame（最多 {args.wait:.0f} 秒）")
    t0 = time.monotonic()
    seen = 0
    first = None
    while time.monotonic() - t0 < args.wait:
        frame = source.read()
        if frame is not None:
            seen += 1
            if first is None:
                first = frame
            ok, why = body_check(frame)
            if seen <= 3 or seen % 30 == 0:
                log(f"  第 {seen} 帧  ok={ok}  {why}")
            if seen >= args.frames:
                break
        time.sleep(0.01)
    log(f"step 2/4：结束，收到 {seen} 帧")
    if seen == 0:
        source.close()
        log("没有检测到人体，先解决“看不到人”的问题（站位/光线/距离）")
        return 2
    log(f"  首帧坐标范围 x[{first[:, 0].min():.2f},{first[:, 0].max():.2f}] "
        f"y[{first[:, 1].min():.2f},{first[:, 1].max():.2f}] "
        f"z[{first[:, 2].min():.2f},{first[:, 2].max():.2f}]")

    log("step 3/4：建比对会话，喂 60 帧")
    from compare.session import ComparisonSession

    session = ComparisonSession(verbose=True, save_result=False, track_progress=True)
    session.start()
    frame = first
    for i in range(60):
        got = source.read()
        if got is not None:
            frame = got
        session.on_frame(frame)
        time.sleep(1 / 30.0)
    log(f"step 3/4：结束，state={session.state} 帧数={session.status()['frames']}")
    session.stop("probe")
    log("step 3/4：已请求收尾")

    log("step 4/4：等比对完成")
    end = time.monotonic() + 20
    while session.state != "idle" and time.monotonic() < end:
        time.sleep(0.05)
    log(f"step 4/4：结束，state={session.state} 有结果={session.last_result is not None}")
    if session.last_result:
        log(f"  相似度 {session.last_result.get('similarity')}")

    source.close()
    log("全部通过")
    return 0


if __name__ == "__main__":
    code = 1
    try:
        code = main()
    except BaseException:
        traceback.print_exc()
    print(f"[probe] END exit={code}", flush=True)
    raise SystemExit(code)
