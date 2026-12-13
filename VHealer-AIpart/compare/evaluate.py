"""把一段实时骨架与标准模板比对，输出可解释的指标。

比对方式：对模板里的每条参考录制分别做 DTW，取"最接近的那条"作为本次动作的参照。
这样既保留了"标准动作"的判定（是否像任何一次规范示范），又不会被平均模板抹平
不同人的合理动作差异；同时还能指出"你最接近哪一次示范"。
"""

import numpy as np

from compare.angles import ANGLE_NAMES, joint_angles
from compare.dtw import dtw, warp_like
from compare.joints import KEY_JOINTS, UTD_JOINTS, joint_index
from compare.template import template_duration

# 相似度标定：DTW 距离以"躯干长"为单位，同类动作最近参考距离约 0.10-0.13，
# 取此尺度后规范动作落在 80-90 分，明显走形会掉到 50 分以下。
SIM_SCALE = 0.55

RIGHT_WRIST = joint_index("right_wrist")
HIP = joint_index("hip_center")


def _warp_curve(curve: np.ndarray, path) -> np.ndarray:
    """把模板长度的时间曲线按 DTW 路径取成实时序列的长度。path 为 (模板帧, 实时帧)。"""
    n_live = path[-1][1] + 1
    acc = np.zeros(n_live, dtype=np.float64)
    cnt = np.zeros(n_live, dtype=np.float64)
    for i, j in path:
        acc[j] += curve[i]
        cnt[j] += 1
    return acc / np.maximum(cnt, 1)


def _curve_profile(curve: np.ndarray) -> dict:
    n = len(curve)
    t = np.linspace(0.0, 1.0, n)
    at = {f"{int(p * 100)}%": float(np.interp(p, t, curve)) for p in (0, 0.25, 0.5, 0.75, 1.0)}
    i_min = int(np.argmin(curve))
    i_max = int(np.argmax(curve))
    return {
        "min": float(curve[i_min]),
        "max": float(curve[i_max]),
        "min_at": float(t[i_min]),
        "max_at": float(t[i_max]),
        "at_phase": at,
    }


def match_reference(live: np.ndarray, tpl: dict):
    """在模板参考里找 DTW 距离最小的一条，返回 (距离, 下标, 路径)。"""
    refs = tpl.get("refs")
    if refs is None:  # 兼容只有 mean 的旧模板
        mean = np.asarray(tpl["mean"], dtype=np.float64)
        d, path = dtw(mean, live, band_ratio=0.3)
        return d, -1, path
    best = (np.inf, -1, None)
    for k, ref in enumerate(refs):
        d, path = dtw(np.asarray(ref, dtype=np.float64), live, band_ratio=0.3)
        if d < best[0]:
            best = (d, k, path)
    return best


def frame_timeline(live: np.ndarray, tpl: dict, ref_index: int = -1,
                   max_advance: int = 2, slack: float = 0.35) -> dict:
    """逐帧跟踪模板进度，给出"动作阶段"和"当前偏差"。

    直接取最近姿态会跳变（保龄球的引臂姿态和随挥姿态很像），所以用两条约束：
      * 时间先验：按已用时长 / 模板时长估计应该走到哪一帧，允许 ±35% 的节奏差异；
      * 速度上限：每帧最多推进 ``max_advance`` 个模板帧，避免开局就冲到结尾。
    进度单调不倒退。
    """
    live = np.asarray(live, dtype=np.float64)
    if ref_index is not None and ref_index >= 0 and "refs" in tpl:
        base = np.asarray(tpl["refs"][ref_index], dtype=np.float64)
    else:
        base = np.asarray(tpl["mean"], dtype=np.float64)

    d = np.linalg.norm(live[:, None, :, :] - base[None, :, :, :], axis=3).mean(axis=2)
    n, m = d.shape
    fps = float(tpl.get("fps", 30.0))
    duration = max(template_duration(tpl), 1e-3)

    nearest = np.zeros(n, dtype=int)
    dist = np.zeros(n, dtype=np.float64)
    j = 0
    for i in range(n):
        prior = min(1.0, (i + 1) / fps / duration) * (m - 1)
        lo = int(max(j, prior - slack * m))
        hi = int(min(m - 1, prior + slack * m, j + max_advance))
        if hi < lo:
            hi = min(m - 1, j)
        j = lo + int(np.argmin(d[i, lo:hi + 1]))
        nearest[i] = j
        dist[i] = d[i, j]
    progress = nearest / max(m - 1, 1)
    return {"progress": progress, "distance": dist, "nearest_frame": nearest}



def compare(live_canon: np.ndarray, tpl: dict, *, live_scale_m: float | None = None,
            fps: float | None = None) -> dict:
    """live_canon 需已走 compare.preprocess.normalize（去平移/朝向/尺度 + 裁静立）。

    live_scale_m 是实时骨架的躯干长度（米），用来把归一化误差换算成厘米。
    """
    tpl_std = np.asarray(tpl["std"], dtype=np.float64)
    live = np.asarray(live_canon, dtype=np.float64)
    names = list(tpl.get("names", []))

    dist, idx, path = match_reference(live, tpl)
    if idx >= 0:
        base = np.asarray(tpl["refs"][idx], dtype=np.float64)
        angle_base = np.asarray(tpl["angle_refs"][idx], dtype=np.float64)
        ref_name = names[idx] if idx < len(names) else f"ref_{idx}"
    else:
        base = np.asarray(tpl["mean"], dtype=np.float64)
        angle_base = np.asarray(tpl["angle_mean"], dtype=np.float64)
        ref_name = "mean_template"

    warped = warp_like(base, path)
    diff = live - warped
    joint_dist = np.linalg.norm(diff, axis=2)               # (T, 20)
    per_joint = np.sqrt((joint_dist ** 2).mean(axis=0))     # (20,)
    overall = float(np.sqrt((joint_dist ** 2).mean()))

    scale_cm = (live_scale_m or 0.5) * 100.0
    per_joint_cm = {UTD_JOINTS[i]: float(per_joint[i] * scale_cm)
                    for i in range(len(UTD_JOINTS))}

    # 是否落在参考录制的正常波动范围内（±2σ）
    band = np.linalg.norm(tpl_std, axis=2)                  # (T, 20)
    band_warped = warp_like(band[:, :, None].repeat(3, axis=2), path)[:, :, 0]
    inside = joint_dist <= 2.0 * np.maximum(band_warped, 1e-6)

    # 逐帧对平均模板的误差，用于找可疑帧
    mean = np.asarray(tpl["mean"], dtype=np.float64)
    _, mean_path = dtw(mean, live, band_ratio=0.4)
    mean_warped = warp_like(mean, mean_path)
    frame_err = np.linalg.norm(live - mean_warped, axis=2).mean(axis=1)
    med = float(np.median(frame_err)) or 1e-6
    suspicious = np.flatnonzero(frame_err > 3.0 * med)

    # 角度对比（对匹配到的那条参考）
    live_angles = joint_angles(live)
    angle_mae, angle_peak = {}, {}
    for k, n in enumerate(ANGLE_NAMES):
        a = live_angles[n]
        b = _warp_curve(angle_base[:, k], path)
        angle_mae[n] = float(np.mean(np.abs(a - b)))
        angle_peak[n] = {
            "live_max": float(a.max()),
            "reference_max": float(b.max()),
            "delta_peak": float(a.max() - b.max()),
            "phase_of_peak": float(np.argmax(a) / max(len(a) - 1, 1)),
        }

    # 右腕高度相位曲线
    live_curve = live[:, RIGHT_WRIST, 1] - live[:, HIP, 1]
    ref_curve = base[:, RIGHT_WRIST, 1] - base[:, HIP, 1]
    phases = {"right_wrist": {"live": _curve_profile(live_curve),
                              "reference": _curve_profile(ref_curve)}}

    sim = 100.0 * float(np.exp(-dist / SIM_SCALE))
    fps = fps or float(tpl.get("fps", 30.0))
    live_seconds = len(live) / fps
    tpl_seconds = template_duration(tpl)

    verdict = ("动作标准" if sim >= 85 else
               "基本一致" if sim >= 70 else
               "偏差明显" if sim >= 55 else "与标准动作差异大")

    worst = sorted(per_joint_cm.items(), key=lambda kv: kv[1], reverse=True)[:5]
    key_dev = {k: per_joint_cm[k] for k in KEY_JOINTS}

    return {
        "similarity": round(sim, 1),
        "verdict": verdict,
        "match": {"reference": ref_name, "index": int(idx),
                  "dtw_distance": round(float(dist), 4)},
        "rmse": {
            "overall": round(overall, 4),
            "overall_cm": round(overall * scale_cm, 1),
            "per_joint_cm": {k: round(v, 1) for k, v in per_joint_cm.items()},
            "key_joints_cm": {k: round(v, 1) for k, v in key_dev.items()},
            "worst_joints": [{"joint": k, "error_cm": round(v, 1)} for k, v in worst],
        },
        "inside_template_band": round(float(inside.mean()), 3),
        "angles": {
            "mae_deg": {k: round(v, 1) for k, v in angle_mae.items()},
            "peak": {k: {kk: round(vv, 2) if isinstance(vv, float) else vv
                         for kk, vv in v.items()} for k, v in angle_peak.items()},
        },
        "phases": phases,
        "tempo": {
            "live_seconds": round(live_seconds, 2),
            "reference_seconds": round(tpl_seconds, 2),
            "speed_ratio": round(live_seconds / max(tpl_seconds, 1e-6), 2),
        },
        "reliability": {
            "suspicious_frame_ratio": round(float(len(suspicious)) / len(live), 3),
            "suspicious_frames": suspicious.tolist()[:20],
        },
        "frames": int(len(live)),
    }
