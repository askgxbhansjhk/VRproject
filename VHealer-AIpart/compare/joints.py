"""关节定义与 Kinect / UTD-MHAD 两套骨架的对应关系。

两套数据的关节数不同：
  * 实时采集（Kinect v2）：25 个关节，单位米，相机坐标系 +Y 向上；
  * UTD-MHAD 标准数据：20 个关节，20 x 3 x N，已转成 +Y 向上的米制坐标。

比对前统一投影到 UTD-MHAD 的 20 关节语义上，这样模板和实时数据是同一套定义。
"""

import numpy as np

# UTD-MHAD 关节顺序（见 data/Skeleton/Skeleton_joint_order.txt）
UTD_JOINTS = [
    "head",
    "shoulder_center",
    "spine",
    "hip_center",
    "left_shoulder",
    "left_elbow",
    "left_wrist",
    "left_hand",
    "right_shoulder",
    "right_elbow",
    "right_wrist",
    "right_hand",
    "left_hip",
    "left_knee",
    "left_ankle",
    "left_foot",
    "right_hip",
    "right_knee",
    "right_ankle",
    "right_foot",
]

# Kinect v2 (SDK 2.0) 25 关节顺序，与 core/kinect_data_parser.py 的 25 * 12 字节一致
KINECT_JOINTS = [
    "spine_base",
    "spine_mid",
    "neck",
    "head",
    "shoulder_left",
    "elbow_left",
    "wrist_left",
    "hand_left",
    "shoulder_right",
    "elbow_right",
    "wrist_right",
    "hand_right",
    "hip_left",
    "knee_left",
    "ankle_left",
    "foot_left",
    "hip_right",
    "knee_right",
    "ankle_right",
    "foot_right",
    "spine_shoulder",
    "hand_tip_left",
    "thumb_left",
    "hand_tip_right",
    "thumb_right",
]

# (Kinect 下标, UTD 下标)。优先用 hand_tip(21/23) 而不是 wrist 旁的 hand(7/11)，
# 因为 UTD 的 *_hand 是腕之后的手部关节，和 hand_tip 语义更接近。
KINECT_TO_UTD = np.array(
    [
        (0, 3),    # spine_base      -> hip_center
        (1, 2),    # spine_mid       -> spine
        (20, 1),   # spine_shoulder  -> shoulder_center
        (3, 0),    # head            -> head
        (4, 4),    # shoulder_left   -> left_shoulder
        (5, 5),
        (6, 6),
        (21, 7),   # hand_tip_left   -> left_hand
        (8, 8),    # shoulder_right  -> right_shoulder
        (9, 9),
        (10, 10),
        (23, 11),  # hand_tip_right  -> right_hand
        (12, 12),
        (13, 13),
        (14, 14),
        (15, 15),
        (16, 16),
        (17, 17),
        (18, 18),
        (19, 19),
    ]
)

# 画骨架用的连接表（UTD 下标）
UTD_BONES = [
    (0, 1), (1, 2), (2, 3),                    # 头-肩心-脊柱-髋心
    (1, 4), (4, 5), (5, 6), (6, 7),            # 左臂
    (1, 8), (8, 9), (9, 10), (10, 11),         # 右臂
    (3, 12), (12, 13), (13, 14), (14, 15),     # 左腿
    (3, 16), (16, 17), (17, 18), (18, 19),     # 右腿
]

# 比对时使用的关键关节（保龄球主要看持球臂、躯干和下肢支撑）
KEY_JOINTS = [
    "right_shoulder", "right_elbow", "right_wrist",
    "left_shoulder", "left_elbow", "left_wrist",
    "shoulder_center", "hip_center",
    "left_knee", "right_knee", "left_ankle", "right_ankle",
]


def kinect_to_utd(motion: np.ndarray) -> np.ndarray:
    """(T, 25, 3) 的 Kinect 骨架 -> (T, 20, 3) 的 UTD 骨架。"""
    motion = np.asarray(motion, dtype=np.float64)
    if motion.ndim != 3 or motion.shape[1] != 25:
        raise ValueError(f"期望 (T, 25, 3) 的 Kinect 数据，实际 {motion.shape}")
    return _scatter(motion, KINECT_TO_UTD)


def _scatter(motion: np.ndarray, mapping: np.ndarray) -> np.ndarray:
    out = np.zeros((motion.shape[0], len(UTD_JOINTS), 3), dtype=np.float64)
    out[:, mapping[:, 1], :] = motion[:, mapping[:, 0], :]
    return out


def utd_to_kinect(motion: np.ndarray) -> np.ndarray:
    """(T, 20, 3) 的 UTD 骨架 -> (T, 25, 3) 的 Kinect 骨架（未使用的关节置零）。

    主要用于回放/联调：把标准数据伪装成实时 Kinect 数据走一遍完整链路。
    """
    motion = np.asarray(motion, dtype=np.float64)
    if motion.ndim != 3 or motion.shape[1] != len(UTD_JOINTS):
        raise ValueError(f"期望 (T, 20, 3) 的 UTD 数据，实际 {motion.shape}")
    out = np.zeros((motion.shape[0], len(KINECT_JOINTS), 3), dtype=np.float64)
    out[:, KINECT_TO_UTD[:, 0], :] = motion[:, KINECT_TO_UTD[:, 1], :]
    return out


def joint_index(name: str) -> int:
    return UTD_JOINTS.index(name)


def kinect_for_render(motion_utd: np.ndarray) -> np.ndarray:
    """(T, 20, 3) -> (T, 25, 3)，并补齐 Kinect 有、UTD 没有的关节。

    UTD 的 20 关节映射到 Kinect 25 关节后，neck / hand / thumb 会留在原点，
    直接给 Unity 渲染会出现"关节飞到屁股上"的现象，所以这里按解剖位置补齐。
    """
    out = utd_to_kinect(motion_utd)
    out[:, 2] = 0.5 * (out[:, 20] + out[:, 3])   # neck：肩中心与头之间
    out[:, 7] = out[:, 21]                        # hand_left  <- hand_tip_left
    out[:, 11] = out[:, 23]                       # hand_right <- hand_tip_right
    out[:, 22] = out[:, 21]                       # thumb_left  <- hand_tip_left
    out[:, 24] = out[:, 23]                       # thumb_right <- hand_tip_right
    return out
