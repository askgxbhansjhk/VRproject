"""验证 VR 侧的 HTTP 接口：模板下载、开始/结束、进度轮询、结果获取。

不需要 Unity，也不需要 Kinect：
  * 骨架按真实 socket 协议喂给 Dispatcher（和 VR 采集端一致）；
  * 再用 Flask 的 test_client 扮演 VR，走 /compare/* 接口。

用法：
    python -m scripts.test_vr_bridge
"""

import base64
import os
import struct
import sys
import time
from pathlib import Path

import numpy as np

# 允许从任意工作目录运行
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare.bridge import BRIDGE  # noqa: E402
from compare.io import list_utd_files, load_utd_mat  # noqa: E402
from compare.joints import utd_to_kinect  # noqa: E402
from core.kinect_data_parser import Kinect  # noqa: E402
from net.server import FlaskServer  # noqa: E402
from util.dispatcher import Dispatcher  # noqa: E402


class FakeSocket:
    def __init__(self):
        self.sent = []

    def sendData(self, _class, _data):
        self.sent.append((_class, _data))


def encode_frame(frame25) -> str:
    raw = b""
    for x, y, z in np.asarray(frame25, dtype=np.float64):
        raw += struct.pack("fff", x, y, z)
    for _ in range(25):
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

    mats = [p for p in list_utd_files("data/Skeleton") if p.match("a12_*.mat")]
    if not mats:
        print("[错误] data/Skeleton 下没有 a12_*.mat")
        return 1
    frames = utd_to_kinect(load_utd_mat(mats[0]))

    server, client = FakeSocket(), FakeSocket()
    dispatcher = Dispatcher(server, client, kinect=Kinect())
    flask_server = FlaskServer()
    vr = flask_server.app.test_client()

    print("=" * 68)
    print(" VR 接口测试（HTTP /compare/*，等价于 Unity 端的调用顺序）")
    print("=" * 68)

    # 1) 场景加载：下载标准动作骨架（只下一次）
    tpl = vr.get("/compare/template").get_json()
    print(f"[1] GET /compare/template -> {tpl['frames']} 帧 × {len(tpl['poses'][0])} 关节，"
          f"单位 {tpl['unit']}，坐标 {tpl['axes']}")
    print(f"    首帧 spine_base(0/髋) = {tpl['poses'][0][0]}，head(3) 高度 = "
          f"{tpl['poses'][0][3][1]:.2f} 个躯干长")

    # 2) 开始
    print("[2] POST /compare/start ->", vr.post("/compare/start").get_json())

    # 3) 逐帧送骨架（等价于采集端），中途查一次进度
    for i, f in enumerate(frames):
        dispatcher.dispatch("kinect", encode_frame(f))
        if i == 50:
            st = vr.get("/compare/state").get_json()
            print(f"    第 50 帧时 GET /compare/state -> 进度 {st.get('progress')}，"
                  f"阶段 {st.get('stage')}，偏差 {st.get('deviation_cm')} cm，"
                  f"缩放 {st.get('scale_m')} m")

    # 4) 站定，触发自动收尾
    for _ in range(45):
        dispatcher.dispatch("kinect", encode_frame(frames[-1]))
    if not wait_idle(dispatcher):
        print("[失败] 超时，比对没有完成")
        return 1

    # 5) 结果
    result = vr.get("/compare/result").get_json()
    print(f"[3] GET /compare/result -> 相似度 {result['similarity']}（{result['verdict']}），"
          f"整体偏差 {result['rmse_cm']} cm，最近参考 {result['reference']}")
    print(f"    最差关节：{[(w['name'], w['error_cm']) for w in result['worst_joints']]}")
    print(f"    关键角度：{[(a['name'], a['mae_deg']) for a in result['key_angles']]}")
    print(f"    节奏：{result['tempo']['speed_ratio']}×，可疑帧 "
          f"{result['reliability']['suspicious_frame_ratio'] * 100:.0f}%")

    # 6) socket 通道也同步收到了结果（旧客户端走这条路）
    types = sorted({c for c, _ in client.sent})
    print(f"[4] socket 通道下发消息类型：{types}")
    print(f"    compare 状态：{BRIDGE.state()['state']}，结果已缓存：{BRIDGE.result() is not None}")
    print("\nVR 接口正常。")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
