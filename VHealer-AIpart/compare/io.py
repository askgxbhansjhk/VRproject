"""数据读取：UTD-MHAD 的 .mat、实时录制文件，以及模板的存取。"""

import json
from pathlib import Path

import numpy as np

from compare.joints import KINECT_JOINTS, UTD_JOINTS, kinect_to_utd


def load_utd_mat(path: str | Path) -> np.ndarray:
    """读取一个 UTD-MHAD 骨架文件，返回 (T, 20, 3)、单位为米、+Y 向上。"""
    import scipy.io as sio

    mat = sio.loadmat(str(path))
    keys = [k for k in mat if not k.startswith("__")]
    if not keys:
        raise ValueError(f"{path}: 没有找到骨架变量")
    skel = np.asarray(mat[keys[0]], dtype=np.float64)  # (20, 3, T)
    if skel.ndim != 3:
        raise ValueError(f"{path}: 骨架维度异常 {skel.shape}")
    # 统一成 (T, 20, 3)
    if skel.shape[0] == len(UTD_JOINTS) and skel.shape[1] == 3:
        return np.transpose(skel, (2, 0, 1))
    if skel.shape[-1] == len(UTD_JOINTS) and skel.shape[-2] == 3:
        return np.transpose(skel, (2, 1, 0))
    raise ValueError(f"{path}: 无法识别的骨架形状 {skel.shape}")


def utd_fps(path: str | Path) -> float:
    """UTD-MHAD 骨架录制为 30 fps；文件名里没有额外信息。"""
    return 30.0


def from_kinect_frames(frames) -> np.ndarray:
    """把 core.kinect_data_parser.Kinect.frames_record 转成 (T, 25, 3)。"""
    arr = np.asarray(frames, dtype=np.float64)
    arr = np.squeeze(arr)
    if arr.ndim == 2 and arr.shape[1] == len(KINECT_JOINTS) * 3:
        arr = arr.reshape(-1, len(KINECT_JOINTS), 3)
    if arr.ndim != 3 or arr.shape[1] != len(KINECT_JOINTS):
        raise ValueError(f"期望 (T, 25, 3) 的录制，实际 {arr.shape}")
    return arr


def load_kinect_recording(path: str | Path, fps: float = 30.0):
    """读取实时录制的骨架，返回 (T, 20, 3) 的 UTD 形式与帧率。

    支持：
      * .npy：形状 (T, 25, 3) 或 (T, 75)
      * .jsonl：每行 {"joints": [[x,y,z] * 25]} 或直接是长度 75 的数组
      * .txt / .csv：与 data/dataset/data.txt 相同的"每行 75 个浮点数"
    """
    path = Path(path)
    suffix = path.suffix.lower()
    if suffix == ".npy":
        raw = np.load(path)
    elif suffix in {".jsonl", ".ndjson"}:
        rows = []
        with open(path, "r", encoding="utf-8") as f:
            for line in f:
                line = line.strip()
                if not line:
                    continue
                obj = json.loads(line)
                if isinstance(obj, dict):
                    obj = obj.get("joints", obj.get("skeleton", obj.get("data")))
                rows.append(obj)
        raw = np.asarray(rows, dtype=np.float64)
    elif suffix in {".txt", ".csv"}:
        raw = np.loadtxt(path, delimiter="," if suffix == ".csv" else None)
    else:
        raise ValueError(f"不支持的录制格式：{path.suffix}")

    raw = np.asarray(raw, dtype=np.float64)
    if raw.ndim == 2 and raw.shape[1] == len(KINECT_JOINTS) * 3:
        raw = raw.reshape(-1, len(KINECT_JOINTS), 3)
    if raw.ndim != 3 or raw.shape[1] != len(KINECT_JOINTS):
        raise ValueError(f"{path}: 期望 (T, 25, 3) 或 (T, 75)，实际 {raw.shape}")
    return kinect_to_utd(raw), fps


def save_template(path: str | Path, data: dict) -> None:
    path = Path(path)
    path.parent.mkdir(parents=True, exist_ok=True)
    np.savez_compressed(path, **data)


def load_template(path: str | Path) -> dict:
    with np.load(str(path), allow_pickle=True) as npz:
        return {k: npz[k] for k in npz.files}


def list_utd_files(directory: str | Path) -> list[Path]:
    return sorted(Path(directory).glob("*.mat"))
