"""把任意来源的骨架序列整理成可比对的规范形式。

三个关键处理，缺一不可：
1. 去平移：每帧减去 hip_center，消除站位/相机距离带来的整体位移；
2. 去朝向：用起始若干帧的髋部左右连线做水平基准，绕 Y 轴旋转到统一朝向，
   之后的躯干转动、转体动作仍然保留（只对齐"站姿朝向"这一次）；
3. 去尺度：除以躯干长度（shoulder_center 到 hip_center 的中位距离），
   让不同身高、不同相机距离的骨架落到同一量纲，误差可用"占躯干长的比例"表示。
"""

import numpy as np

from compare.joints import UTD_JOINTS, joint_index

UP = np.array([0.0, 1.0, 0.0])

HIP_CENTER = joint_index("hip_center")
SHOULDER_CENTER = joint_index("shoulder_center")
LEFT_HIP = joint_index("left_hip")
RIGHT_HIP = joint_index("right_hip")
RIGHT_WRIST = joint_index("right_wrist")


def ensure_valid(motion: np.ndarray, name: str = "sequence") -> np.ndarray:
    """校验形状并把 NaN / inf / 全零帧标记出来。全零帧视为该帧无效。"""
    motion = np.asarray(motion, dtype=np.float64)
    if motion.ndim != 3 or motion.shape[1] != len(UTD_JOINTS) or motion.shape[2] != 3:
        raise ValueError(
            f"{name}: 期望 (T, {len(UTD_JOINTS)}, 3)，实际 {motion.shape}"
        )
    if len(motion) < 3:
        raise ValueError(f"{name}: 帧数过少 ({len(motion)})，无法比对")
    motion = np.nan_to_num(motion, nan=0.0, posinf=0.0, neginf=0.0)
    return motion


def frame_valid_mask(motion: np.ndarray, zero_eps: float = 1e-6) -> np.ndarray:
    """逐帧判断数据是否有效：同一帧内所有关节都落在原点附近，说明该帧丢失。"""
    still = np.linalg.norm(motion, axis=2).max(axis=1) < zero_eps
    return ~still


def drop_invalid(motion: np.ndarray) -> np.ndarray:
    mask = frame_valid_mask(motion)
    if mask.sum() < 3:
        raise ValueError("有效帧不足 3 帧，实时数据可能没有正确解析")
    return motion[mask]


def body_scale(motion: np.ndarray) -> float:
    """躯干长（米），作为长度归一化的分母。"""
    sh = motion[:, SHOULDER_CENTER]
    hip = motion[:, HIP_CENTER]
    d = np.linalg.norm(sh - hip, axis=1)
    d = d[d > 1e-3]
    return float(np.median(d)) if len(d) else 1.0


def facing_basis(motion: np.ndarray, window: int = 10):
    """用序列开头若干帧估计站姿朝向，返回 3x3 旋转矩阵（行 = 基向量）。"""
    left = motion[:, LEFT_HIP]
    right = motion[:, RIGHT_HIP]
    axis = left - right
    axis[:, 1] = 0.0  # 投到水平面
    ref = axis[: min(window, len(axis))].mean(axis=0)
    n = np.linalg.norm(ref)
    if n < 1e-6:  # 退化时退回"面朝 +Z"
        x = np.array([1.0, 0.0, 0.0])
    else:
        x = ref / n
    z = np.cross(x, UP)
    z /= max(np.linalg.norm(z), 1e-6)
    return np.stack([x, UP, z])


def canonicalize(motion: np.ndarray):
    """去平移 + 去朝向 + 去尺度，返回 (motion_norm, info)。"""
    motion = ensure_valid(motion)
    motion = drop_invalid(motion)
    scale = body_scale(motion)
    R = facing_basis(motion)
    hip = motion[:, HIP_CENTER]
    centred = motion - hip[:, None, :]
    out = centred @ R.T
    out /= scale
    info = {
        "scale": scale,
        "rotation": R.tolist(),
        "num_frames": int(len(motion)),
    }
    return out.astype(np.float64), info


def motion_onset(motion: np.ndarray, rel_threshold: float = 0.12, pad: int = 2):
    """按关节平均速度找出动作起止帧，去掉首尾静立/等待。

    返回 (start, end) 半开区间。
    """
    speed = np.linalg.norm(np.diff(motion, axis=0), axis=2).mean(axis=1)
    if speed.max() <= 1e-8:
        return 0, len(motion)
    th = speed.max() * rel_threshold
    active = np.flatnonzero(speed > th)
    if len(active) == 0:
        return 0, len(motion)
    start = max(int(active[0]) - pad, 0)
    end = min(int(active[-1]) + pad + 2, len(motion))
    return start, end


def trim(motion: np.ndarray, rel_threshold: float = 0.12, pad: int = 2) -> np.ndarray:
    start, end = motion_onset(motion, rel_threshold, pad)
    return motion[start:end]


def resample(motion: np.ndarray, target_frames: int) -> np.ndarray:
    """线性插值到固定帧数（时间归一化）。"""
    src = len(motion)
    if target_frames == src:
        return motion.copy()
    src_t = np.linspace(0.0, 1.0, src)
    dst_t = np.linspace(0.0, 1.0, target_frames)
    flat = motion.reshape(src, -1)
    out = np.empty((target_frames, flat.shape[1]), dtype=np.float64)
    for k in range(flat.shape[1]):
        out[:, k] = np.interp(dst_t, src_t, flat[:, k])
    return out.reshape(target_frames, motion.shape[1], 3)


def resample_to_fps(motion: np.ndarray, src_fps: float, dst_fps: float) -> np.ndarray:
    """按时间轴重采样，把不规则到达的实时帧变成等间隔帧。"""
    if abs(src_fps - dst_fps) < 1e-6:
        return motion
    duration = len(motion) / float(src_fps)
    n = max(int(round(duration * dst_fps)), 3)
    return resample(motion, n)


def normalize(
    motion: np.ndarray,
    *,
    src_fps: float = 30.0,
    dst_fps: float = 30.0,
    trim_motion: bool = True,
    target_len: int | None = None,
):
    """完整预处理链：校验 -> 丢无效帧 -> 去平移/朝向/尺度 -> 裁掉静立段 -> 重采样。"""
    motion = ensure_valid(motion)
    motion = drop_invalid(motion)
    motion = resample_to_fps(motion, src_fps, dst_fps)
    canon, info = canonicalize(motion)
    if trim_motion:
        canon = trim(canon)
    if target_len is not None:
        canon = resample(canon, target_len)
    info["num_frames_used"] = int(len(canon))
    info["fps"] = dst_fps
    return canon, info
