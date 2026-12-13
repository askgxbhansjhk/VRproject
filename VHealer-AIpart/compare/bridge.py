"""VR 桥接：把比对会话包装成 VR 端可直接消费的接口。

VR（Unity）需要三类信息：
  1. 一次性下载标准动作骨架，用于渲染"幽灵示范"（避免每帧传坐标）；
  2. 录制过程中知道做到哪一步、当前偏差多少，用于实时提示；
  3. 结束后拿到评分和偏差部位，用于结果面板和下一关。

这里是进程内单例，socket 网关和 HTTP 网关共用同一个会话，避免两边各自记一份状态。
"""

import threading

import numpy as np

from compare.io import load_template
from compare.joints import UTD_JOINTS, kinect_for_render
from compare.report import ANGLE_CN, JOINT_CN
from compare.session import ComparisonSession
from compare.template import DEFAULT_TEMPLATE

# 下发给 VR 的结果字段尽量精简，避免 Unity 侧解析一堆嵌套结构
_WORST_JOINTS = 3
_KEY_ANGLES = ["right_elbow", "right_shoulder_elevation", "trunk_lean", "right_knee"]


class CompareBridge:
    def __init__(self, template_path=None):
        self.template_path = template_path or DEFAULT_TEMPLATE
        self.session = ComparisonSession(
            template_path=self.template_path,
            on_result=self._on_result,
        )
        self._lock = threading.Lock()
        self._listeners = []
        self.last_result = None
        self._template_payload = None

    # ---------- 供 Dispatcher / HTTP 调用 ----------
    def add_listener(self, fn) -> None:
        """注册回调：比对完成时调用，参数是完整报告 dict。"""
        self._listeners.append(fn)

    def start(self) -> dict:
        with self._lock:
            self.last_result = None
        return self.session.start()

    def stop(self, reason: str = "manual") -> dict:
        return self.session.stop(reason)

    def state(self) -> dict:
        """轻量状态，VR 每 0.2–0.5 秒轮询一次即可。"""
        st = dict(self.session.status())
        with self._lock:
            result = self.last_result
        if result and st["state"] == "idle":
            st["similarity"] = result["similarity"]
            st["verdict"] = result["verdict"]
        return st

    def result(self) -> dict | None:
        """给结果面板用的精简报告；还没比对完时返回 None。"""
        with self._lock:
            r = self.last_result
        if not r:
            return None
        return self._compact(r)

    def template_payload(self) -> dict:
        """标准动作骨架，场景加载时取一次，之后本地按 progress 插值渲染。"""
        if self._template_payload is None:
            tpl = load_template(self.template_path)
            poses = kinect_for_render(np.asarray(tpl["mean"], dtype=np.float64))
            self._template_payload = {
                "fps": float(tpl["fps"]),
                "frames": int(len(poses)),
                "joint_names": list(tpl["joint_names"]) if "joint_names" in tpl else UTD_JOINTS,
                "unit": "torso_length",          # 1.0 = 一个躯干长
                "scale_hint": 0.40,              # 平均躯干长（米），仅作初始缩放参考
                "axes": {"x": "person_left", "y": "up", "z": "forward"},
                "origin": "hip_center",          # 髋中心为原点
                "poses": np.round(poses, 6).tolist(),
            }
        return self._template_payload

    # ---------- 内部 ----------
    def _on_result(self, result: dict) -> None:
        with self._lock:
            self.last_result = result
        for fn in self._listeners:
            try:
                fn(result)
            except Exception:
                import traceback
                traceback.print_exc()

    @staticmethod
    def _compact(r: dict) -> dict:
        worst = [
            {"joint": w["joint"], "name": JOINT_CN.get(w["joint"], w["joint"]),
             "error_cm": w["error_cm"]}
            for w in r["rmse"]["worst_joints"][:_WORST_JOINTS]
        ]
        angles = r.get("angles", {}).get("mae_deg", {})
        return {
            "similarity": r["similarity"],
            "verdict": r["verdict"],
            "reference": r["match"]["reference"],
            "rmse_cm": r["rmse"]["overall_cm"],
            "inside_band": r["inside_template_band"],
            "worst_joints": worst,
            "key_angles": [
                {"angle": a, "name": ANGLE_CN.get(a, a), "mae_deg": angles[a]}
                for a in _KEY_ANGLES if a in angles
            ],
            "tempo": r.get("tempo", {}),
            "reliability": r.get("reliability", {}),
            "session": r.get("session", {}),
        }


BRIDGE = CompareBridge()
