"""关节角度特征：既用于打分，也用于和 RULA 关注的角度对齐解释。"""

import numpy as np

from compare.joints import UTD_BONES, joint_index

DOWN = np.array([0.0, -1.0, 0.0])
UP = np.array([0.0, 1.0, 0.0])

ANGLE_NAMES = [
    "left_elbow",
    "right_elbow",
    "left_shoulder_elevation",
    "right_shoulder_elevation",
    "left_shoulder_abduction",
    "right_shoulder_abduction",
    "left_knee",
    "right_knee",
    "trunk_lean",
    "trunk_rotation",
    "wrist_above_hip",
]

_I = {n: joint_index(n) for n in
      ["head", "shoulder_center", "spine", "hip_center",
       "left_shoulder", "left_elbow", "left_wrist",
       "right_shoulder", "right_elbow", "right_wrist",
       "left_hip", "left_knee", "left_ankle",
       "right_hip", "right_knee", "right_ankle"]}


def _angle(u: np.ndarray, v: np.ndarray) -> np.ndarray:
    nu = np.linalg.norm(u, axis=-1)
    nv = np.linalg.norm(v, axis=-1)
    cos = np.sum(u * v, axis=-1) / np.maximum(nu * nv, 1e-9)
    return np.degrees(np.arccos(np.clip(cos, -1.0, 1.0)))


def joint_angles(motion: np.ndarray) -> dict:
    """输入 (T, 20, 3) 的规范骨架，输出各角度曲线（度）。"""
    m = np.asarray(motion, dtype=np.float64)
    out = {}

    for side in ("left", "right"):
        sh = m[:, _I[f"{side}_shoulder"]]
        el = m[:, _I[f"{side}_elbow"]]
        wr = m[:, _I[f"{side}_wrist"]]
        upper = el - sh
        lower = wr - el
        # 肘关节内角：180 度表示完全伸直
        out[f"{side}_elbow"] = _angle(sh - el, wr - el)
        # 上臂相对"竖直向下"的抬升角：0 度 = 手臂自然下垂
        out[f"{side}_shoulder_elevation"] = _angle(upper, DOWN)
        # 上臂相对躯干轴的夹角：0 度 = 贴着躯干
        trunk = m[:, _I["shoulder_center"]] - m[:, _I["hip_center"]]
        out[f"{side}_shoulder_abduction"] = _angle(upper, trunk)

    for side in ("left", "right"):
        hip = m[:, _I[f"{side}_hip"]]
        knee = m[:, _I[f"{side}_knee"]]
        ankle = m[:, _I[f"{side}_ankle"]]
        out[f"{side}_knee"] = _angle(hip - knee, ankle - knee)

    trunk = m[:, _I["shoulder_center"]] - m[:, _I["hip_center"]]
    out["trunk_lean"] = _angle(trunk, UP)

    shoulder_line = m[:, _I["left_shoulder"]] - m[:, _I["right_shoulder"]]
    hip_line = m[:, _I["left_hip"]] - m[:, _I["right_hip"]]
    # 水平面内肩线相对髋线的偏转角（转体程度），带符号
    a = np.degrees(np.arctan2(shoulder_line[:, 2], shoulder_line[:, 0]))
    b = np.degrees(np.arctan2(hip_line[:, 2], hip_line[:, 0]))
    out["trunk_rotation"] = (a - b + 180.0) % 360.0 - 180.0

    out["wrist_above_hip"] = (
        m[:, _I["right_wrist"], 1] - m[:, _I["hip_center"], 1]
    )
    return out


def bone_lengths(motion: np.ndarray) -> dict:
    """各骨段长度中位数（躯干长归一化后），可用来检查骨架比例是否异常。"""
    out = {}
    for a, b in UTD_BONES:
        d = np.linalg.norm(motion[:, a] - motion[:, b], axis=1)
        out[f"{a}-{b}"] = float(np.median(d))
    return out
