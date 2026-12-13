"""比对结果可视化：3D 叠影 + 右腕轨迹 + 各关节偏差 + 角度曲线。"""

from pathlib import Path

import numpy as np

from compare.angles import ANGLE_NAMES, joint_angles
from compare.dtw import dtw, warp_like
from compare.joints import UTD_BONES, joint_index

_PLOT_JOINTS = ["left_shoulder", "left_elbow", "left_wrist",
                "right_shoulder", "right_elbow", "right_wrist",
                "left_knee", "right_knee", "left_ankle", "right_ankle",
                "head", "shoulder_center", "hip_center"]

_MAIN_ANGLES = ["right_elbow", "right_shoulder_elevation", "trunk_lean"]


def _draw(ax, pose, color, linestyle="-", alpha=1.0, lw=1.6, label=None):
    ax.scatter(pose[:, 0], pose[:, 2], pose[:, 1], s=10, color=color, alpha=alpha)
    for a, b in UTD_BONES:
        ax.plot([pose[a, 0], pose[b, 0]],
                [pose[a, 2], pose[b, 2]],
                [pose[a, 1], pose[b, 1]],
                color=color, alpha=alpha, ls=linestyle, lw=lw)
    if label:
        ax.plot([], [], [], color=color, ls=linestyle, label=label)


def plot_comparison(live_canon, tpl, result, out_path: str | Path,
                    title: str = "UTD-MHAD 保龄球动作比对"):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    # Windows 上优先用中文字体，避免图里中文变成方框
    plt.rcParams["font.sans-serif"] = ["Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "DejaVu Sans"]
    plt.rcParams["axes.unicode_minus"] = False

    mean = np.asarray(tpl["mean"], dtype=np.float64)
    std = np.asarray(tpl["std"], dtype=np.float64)
    live = np.asarray(live_canon, dtype=np.float64)

    idx = result.get("match", {}).get("index", -1)
    if idx is not None and idx >= 0 and "refs" in tpl:
        base = np.asarray(tpl["refs"][idx], dtype=np.float64)
        angle_base = np.asarray(
            tpl["angle_refs"][idx] if "angle_refs" in tpl else tpl["angle_mean"],
            dtype=np.float64)
        ref_name = str(tpl["names"][idx]) if "names" in tpl else f"ref_{idx}"
    else:
        base = mean
        angle_base = np.asarray(tpl["angle_mean"], dtype=np.float64)
        ref_name = "平均模板"

    _, path = dtw(base, live, band_ratio=0.3)
    warped = warp_like(base, path)

    fig = plt.figure(figsize=(16, 9))
    fig.suptitle(f"{title}\n相似度 {result['similarity']}  /  {result['verdict']}   "
                 f"（最近参考：{ref_name}）", fontsize=13)

    for k, p in enumerate([0.15, 0.45, 0.75]):
        ax = fig.add_subplot(2, 3, k + 1, projection="3d")
        i = int(round(p * (len(live) - 1)))
        _draw(ax, live[i], "#1f77b4", label="实时动作（蓝）")
        _draw(ax, warped[i], "#d62728", linestyle="--", alpha=0.85, label="标准参考（红虚线）")
        ax.set_title(f"相位 {int(p * 100)}%（第 {i} 帧）", fontsize=10)
        ax.set_xlabel("x"); ax.set_ylabel("z"); ax.set_zlabel("y")
        ax.view_init(elev=12, azim=-72)
        ax.legend(fontsize=7, loc="upper left")
        lo = np.minimum(live[i], warped[i]).min(0)
        hi = np.maximum(live[i], warped[i]).max(0)
        c, r = (lo + hi) / 2, max((hi - lo).max() / 2, 0.2)
        ax.set_xlim(c[0] - r, c[0] + r)
        ax.set_ylim(c[2] - r, c[2] + r)
        ax.set_zlim(c[1] - r, c[1] + r)

    ax2 = fig.add_subplot(2, 3, 4)
    hip = joint_index("hip_center")
    rw = joint_index("right_wrist")
    live_y = live[:, rw, 1] - live[:, hip, 1]
    tpl_y = base[:, rw, 1] - base[:, hip, 1]
    mean_y = mean[:, rw, 1] - mean[:, hip, 1]
    thr = np.linspace(0, 1, len(tpl_y))
    tl = np.linspace(0, 1, len(live_y))
    band = np.linalg.norm(std[:, rw], axis=1)
    ax2.fill_between(thr, mean_y - 2 * band, mean_y + 2 * band, color="#d62728",
                     alpha=0.13, label="参考总体 ±2σ")
    ax2.plot(thr, mean_y, color="#d62728", lw=0.9, ls=":", alpha=0.8, label="参考平均")
    ax2.plot(thr, tpl_y, color="#d62728", lw=2, label="最近参考")
    ax2.plot(tl, live_y, color="#1f77b4", lw=2, label="实时动作")
    ax2.axhline(0, color="#888", lw=0.6)
    ax2.set_xlabel("归一化动作相位"); ax2.set_ylabel("右腕高于髋（躯干长）")
    ax2.set_title("持球手（右腕）轨迹", fontsize=10); ax2.legend(fontsize=8); ax2.grid(alpha=0.3)

    ax3 = fig.add_subplot(2, 3, 5)
    per = result["rmse"]["per_joint_cm"]
    names = [n for n in _PLOT_JOINTS if n in per]
    vals = [per[n] for n in names]
    order = np.argsort(vals)
    ax3.barh([names[i] for i in order], [vals[i] for i in order], color="#4c9be8")
    ax3.set_xlabel("平均偏差 / cm"); ax3.set_title("逐关节偏差（越小越好）", fontsize=10)
    ax3.grid(axis="x", alpha=0.3)

    ax4 = fig.add_subplot(2, 3, 6)
    live_angles = joint_angles(live)
    for name in _MAIN_ANGLES:
        if name not in ANGLE_NAMES:
            continue
        k = ANGLE_NAMES.index(name)
        ref_c = np.zeros(len(live))
        cnt = np.zeros(len(live))
        for i, j in path:
            ref_c[j] += angle_base[i, k]
            cnt[j] += 1
        ref_c /= np.maximum(cnt, 1)
        ax4.plot(tl, ref_c, lw=1.5, ls="--", label=f"参考 {name}")
        ax4.plot(tl, live_angles[name], lw=1.5, label=f"实时 {name}")
    ax4.set_xlabel("归一化动作相位"); ax4.set_ylabel("角度 / 度")
    ax4.set_title("关键关节角度", fontsize=10)
    ax4.legend(fontsize=6, ncol=2); ax4.grid(alpha=0.3)

    fig.tight_layout(rect=[0, 0, 1, 0.94])
    out_path = Path(out_path)
    out_path.parent.mkdir(parents=True, exist_ok=True)
    fig.savefig(out_path, dpi=130)
    plt.close(fig)
    return out_path
