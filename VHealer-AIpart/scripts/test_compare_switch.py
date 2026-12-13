"""不用 Kinect 也能验证"开关"：把一条标准录制按 socket 协议喂给 Dispatcher。

它模拟的是真实链路：客户端向 14850 端口逐帧发送
    {"Class": "kinect", "Data": "<base64: 25*12 坐标字节 + 25*16 四元数字节>"}
然后发送 {"Class": "CompareStart"} / {"Class": "CompareStop"} 控制比对区间。

用法：
    python -m scripts.test_compare_switch
"""

import base64
import os
import struct
import sys
import time
from pathlib import Path

import numpy as np

# 允许从任意工作目录运行（IDE 直接点运行、绝对路径调用都可以）
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare.io import list_utd_files, load_utd_mat  # noqa: E402
from compare.joints import utd_to_kinect  # noqa: E402
from core.kinect_data_parser import Kinect  # noqa: E402
from util.dispatcher import Dispatcher  # noqa: E402


class FakeSocket:
    """记录服务端下发的消息，替代真实 socket。"""

    def __init__(self):
        self.sent = []

    def sendData(self, _class, _data):
        self.sent.append((_class, _data))


def encode_frame(frame25: np.ndarray) -> str:
    """按 Kinect 采集端的协议打包：25 个 xyz + 25 个四元数，base64。"""
    raw = b""
    for x, y, z in np.asarray(frame25, dtype=np.float64):
        raw += struct.pack("fff", x, y, z)
    for _ in range(25):  # 朝向用单位四元数占位，比对不使用
        raw += struct.pack("ffff", 0.0, 0.0, 0.0, 1.0)
    return base64.b64encode(raw).decode("ascii")


def wait_idle(dispatcher, timeout=15.0) -> bool:
    end = time.time() + timeout
    while time.time() < end:
        if dispatcher.session.state == "idle":
            return True
        time.sleep(0.05)
    return False


def main() -> int:
    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except Exception:
        pass

    mats = list_utd_files("data/Skeleton")
    mats = [p for p in mats if p.match("a12_*.mat")]
    if not mats:
        print(f"[错误] {Path('data/Skeleton').resolve()} 下没有 a12_*.mat 骨架文件")
        return 1
    frames = utd_to_kinect(load_utd_mat(mats[0]))
    server, client = FakeSocket(), FakeSocket()
    dispatcher = Dispatcher(server, client, kinect=Kinect())

    print("=" * 66)
    print(" 开关测试（模拟 socket 协议，无需 Kinect 硬件）")
    print("=" * 66)

    # 1) 开关没开时，帧只是流过，不应被记录
    for f in frames[:10]:
        dispatcher.dispatch("kinect", encode_frame(f))
    print(f"[1] 未开始时收到 10 帧 -> session 状态 {dispatcher.session.state}，"
          f"缓存 {dispatcher.session.status()['frames']} 帧")

    # 2) 开始 -> 逐帧送入 -> 动作结束后继续送静止帧，触发自动收尾
    print("[2] 发送 CompareStart，然后送入 1 次完整动作 ...")
    dispatcher.dispatch("CompareStart", None)
    for f in frames:
        dispatcher.dispatch("kinect", encode_frame(f))
    still = np.repeat(frames[-1][None], 45, axis=0)  # 站定 1.5 秒
    for f in still:
        dispatcher.dispatch("kinect", encode_frame(f))

    if not wait_idle(dispatcher):
        print("[失败] 15 秒内没有完成比对")
        return 1
    r = dispatcher.session.last_result
    print(f"    自动收尾 -> 相似度 {r['similarity']}（{r['verdict']}），"
          f"整体偏差 {r['rmse']['overall_cm']} cm，最近示范 {r['match']['reference']}")
    print(f"    服务端已下发消息类型：{sorted({c for c, _ in client.sent})}")

    # 3) 手动结束路径
    print("[3] 再测一次：开始 -> 40 帧 -> 手动 CompareStop ...")
    client.sent.clear()
    dispatcher.dispatch("CompareStart", None)
    for f in frames[:40]:
        dispatcher.dispatch("kinect", encode_frame(f))
    dispatcher.dispatch("CompareStop", None)
    if not wait_idle(dispatcher):
        print("[失败] 手动结束后没有完成比对")
        return 1
    r2 = dispatcher.session.last_result
    print(f"    手动结束 -> 相似度 {r2['similarity']}，帧数 {r2['session']['frames']}，"
          f"原因 {r2['session']['reason']}")

    # 4) 状态查询
    dispatcher.dispatch("CompareStatus", None)
    print(f"[4] CompareStatus 返回：{dispatcher.session.status()}")
    print("\n开关工作正常。报告文件在 compare/out/session_*.json")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
