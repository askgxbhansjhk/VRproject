"""标准动作模板：对同一动作的多条参考录制做时间归一化后统计。

模板保存：
  * refs：每条参考录制在时间归一化后的规范骨架 (N, T, 20, 3)，
    比对时取"最接近的那条参考"，避免平均模板抹平个体差异；
  * mean / std：所有参考的平均骨架和逐点波动范围（用于显示正常区间）；
  * angle_refs / angle_mean / angle_std：同样统计的关节角度曲线；
  * 元信息：参考文件、帧率、每条原始时长。
"""

from pathlib import Path

import numpy as np

from compare.angles import ANGLE_NAMES, joint_angles
from compare.io import list_utd_files, load_utd_mat, save_template
from compare.joints import UTD_JOINTS
from compare.preprocess import normalize

DEFAULT_FPS = 30.0
DEFAULT_TARGET_LEN = 100
DEFAULT_TEMPLATE = Path(__file__).parent / "templates" / "bowling_utd_a12.npz"


def _angle_matrix(angles: dict) -> np.ndarray:
    return np.stack([angles[n] for n in ANGLE_NAMES], axis=-1)


def build_template(
    files,
    out_path: str | Path,
    *,
    fps: float = DEFAULT_FPS,
    target_len: int = DEFAULT_TARGET_LEN,
    verbose: bool = True,
) -> dict:
    seqs, angle_seqs, meta = [], [], []
    for f in files:
        raw = load_utd_mat(f)
        canon, info = normalize(raw, src_fps=fps, dst_fps=fps,
                                trim_motion=True, target_len=target_len)
        seqs.append(canon)
        angle_seqs.append(_angle_matrix(joint_angles(canon)))
        meta.append({
            "file": Path(f).name,
            "raw_frames": int(raw.shape[0]),
            "raw_seconds": round(raw.shape[0] / fps, 3),
            "trimmed_frames": info["num_frames_used"],
        })
        if verbose:
            print(f"  + {Path(f).name}: {raw.shape[0]} 帧 -> 归一化 {target_len} 帧")

    stack = np.stack(seqs, axis=0)                 # (N, T, 20, 3)
    angle_stack = np.stack(angle_seqs, axis=0)     # (N, T, K)

    data = {
        "refs": stack.astype(np.float32),
        "mean": stack.mean(axis=0).astype(np.float32),
        "std": stack.std(axis=0).astype(np.float32),
        "angle_refs": angle_stack.astype(np.float32),
        "angle_mean": angle_stack.mean(axis=0).astype(np.float32),
        "angle_std": angle_stack.std(axis=0).astype(np.float32),
        "angle_names": np.array(ANGLE_NAMES, dtype=object),
        "joint_names": np.array(UTD_JOINTS, dtype=object),
        "names": np.array([m["file"] for m in meta], dtype=object),
        "raw_seconds": np.array([m["raw_seconds"] for m in meta], dtype=float),
        "fps": np.float64(fps),
        "target_len": np.int64(target_len),
    }
    save_template(out_path, data)
    if verbose:
        print(f"模板已保存: {out_path}  ({len(seqs)} 条参考录制)")
    return data


def build_bowling_template(
    skeleton_dir: str | Path = "data/Skeleton",
    out_path: str | Path = "compare/templates/bowling_utd_a12.npz",
    pattern: str = "a12_*.mat",
    **kwargs,
) -> dict:
    files = [p for p in list_utd_files(skeleton_dir) if p.match(pattern)]
    if not files:
        raise FileNotFoundError(f"{skeleton_dir} 下没有匹配 {pattern} 的文件")
    return build_template(files, out_path, **kwargs)


def template_duration(tpl: dict) -> float:
    return float(np.median(tpl["raw_seconds"]))
