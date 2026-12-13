"""实时流式比对：把 Kinect 逐帧送进来，随时给出"做到哪一步、差多少"。

典型接法（在 util/dispatcher.py 的 'kinect' 分支里）::

    if comparator is None:
        comparator = RealtimeComparator()
    feedback = comparator.push(kinect.latest_joint_frame, is_kinect=True)
    if feedback:
        client_socket.sendData('Progress', feedback)

一整套动作做完后调用 ``comparator.finish()`` 得到完整比对报告。
"""

import numpy as np

from compare.evaluate import compare, frame_timeline
from compare.io import load_template
from compare.joints import kinect_to_utd
from compare.preprocess import normalize
from compare.template import DEFAULT_TEMPLATE


class RealtimeComparator:
    """边采集边比对的缓冲区。

    参数
        template_path: 标准模板 npz 路径
        fps: 采集帧率
        min_frames: 至少累积多少帧才开始给反馈（太少时归一化不稳定）
    """

    def __init__(self, template_path=None, fps: float = 30.0, min_frames: int = 15):
        self.template_path = template_path or DEFAULT_TEMPLATE
        self.tpl = load_template(self.template_path)
        self.fps = float(fps)
        self.min_frames = int(min_frames)
        self.reset()

    def reset(self) -> None:
        self.buffer: list[np.ndarray] = []
        self.scale_m = None
        self.last = None

    def push(self, frame, *, is_kinect: bool = True, frame_fps: float | None = None):
        """送入一帧（Kinect 25 关节或已是 UTD 20 关节），返回最新反馈或 None。"""
        f = np.asarray(frame, dtype=np.float64)
        f = f.reshape(25, 3) if (is_kinect and f.size == 75) else f
        if is_kinect and f.shape[0] == 25:
            f = kinect_to_utd(f[None])[0]
        if f.shape != (20, 3):
            raise ValueError(f"单帧形状应为 (25,3) 或 (20,3)，实际 {f.shape}")

        self.buffer.append(f)
        if len(self.buffer) < self.min_frames:
            return None

        fps = frame_fps or self.fps
        raw = np.stack(self.buffer, axis=0)
        canon, info = normalize(raw, src_fps=fps, dst_fps=float(self.tpl["fps"]),
                                trim_motion=True, target_len=None)
        if len(canon) < 10:
            return None
        self.scale_m = info["scale"]
        timeline = frame_timeline(canon, self.tpl)
        scale_cm = info["scale"] * 100.0
        self.last = {
            "frames": int(len(canon)),
            "progress": round(float(timeline["progress"][-1]), 3),
            "deviation_cm": round(float(timeline["distance"][-1]) * scale_cm, 1),
            "mean_deviation_cm": round(float(timeline["distance"].mean()) * scale_cm, 1),
            "scale_m": round(float(info["scale"]), 3),
            "stage": self._stage(float(timeline["progress"][-1])),
            "timeline_progress": timeline["progress"].round(3).tolist(),
            "timeline_deviation_cm": (timeline["distance"] * scale_cm).round(1).tolist(),
        }
        return self.last

    def finish(self) -> dict:
        """结束采集，输出与离线比对完全一致的报告。"""
        if len(self.buffer) < self.min_frames:
            raise ValueError("采集帧数过少，无法比对")
        raw = np.stack(self.buffer, axis=0)
        canon, info = normalize(raw, src_fps=self.fps, dst_fps=float(self.tpl["fps"]),
                                trim_motion=True, target_len=None)
        result = compare(canon, self.tpl, live_scale_m=info["scale"], fps=self.fps)
        result["canonical"] = canon
        result["scale_m"] = info["scale"]
        return result

    @staticmethod
    def _stage(p: float) -> str:
        if p < 0.2:
            return "准备/持球"
        if p < 0.45:
            return "助走/引臂"
        if p < 0.65:
            return "摆臂/出手"
        if p < 0.9:
            return "随挥"
        return "收势"
