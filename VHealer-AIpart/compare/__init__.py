"""保龄球动作比对：UTD-MHAD 标准模板 vs 实时 Kinect 骨架。

典型用法::

    from compare import analyze_recording, plot_comparison

    result, canon, info = analyze_recording("recordings/my_rep.npy", fps=30)
    print(result["similarity"], result["verdict"])
    plot_comparison(canon, load_template(...), result, "out/compare.png")

在线实时链路里，直接用 ``Kinect.frames_record``::

    result, canon, info = analyze_kinect_frames(kinect.frames_record, fps=30)
"""

from pathlib import Path

import numpy as np

from compare.evaluate import compare, frame_timeline
from compare.io import (from_kinect_frames, list_utd_files, load_kinect_recording,
                        load_template, load_utd_mat)
from compare.preprocess import normalize
from compare.template import (DEFAULT_TEMPLATE, build_bowling_template,
                              build_template)
from compare.visualize import plot_comparison

__all__ = [
    "DEFAULT_TEMPLATE",
    "analyze_kinect_frames",
    "analyze_recording",
    "analyze_utd_file",
    "build_bowling_template",
    "build_template",
    "compare",
    "frame_timeline",
    "load_template",
    "normalize",
    "plot_comparison",
    "RealtimeComparator",
]


def analyze_realtime(*args, **kwargs):
    """让 ``from compare import analyze_realtime`` 不必提前 import 流式模块。"""
    from compare.realtime import RealtimeComparator

    return RealtimeComparator(*args, **kwargs)


def __getattr__(name):  # 延迟导入，避免循环依赖
    if name == "RealtimeComparator":
        from compare.realtime import RealtimeComparator

        return RealtimeComparator
    raise AttributeError(name)


def _analyze(motion_utd: np.ndarray, *, fps: float, template_path=None) -> tuple:
    tpl_path = Path(template_path or DEFAULT_TEMPLATE)
    if not tpl_path.exists():
        raise FileNotFoundError(
            f"模板不存在: {tpl_path}\n"
            f"先运行 python -m scripts.build_bowling_template 生成模板"
        )
    tpl = load_template(tpl_path)
    canon, info = normalize(motion_utd, src_fps=fps, dst_fps=float(tpl["fps"]),
                            trim_motion=True, target_len=None)
    result = compare(canon, tpl, live_scale_m=info["scale"], fps=fps)
    return result, canon, info


def analyze_utd_file(path, *, template_path=None, fps: float = 30.0):
    return _analyze(load_utd_mat(path), fps=fps, template_path=template_path)


def analyze_recording(path, *, fps: float = 30.0, template_path=None):
    motion, _ = load_kinect_recording(path, fps=fps)
    return _analyze(motion, fps=fps, template_path=template_path)


def analyze_kinect_frames(frames, *, fps: float = 30.0, template_path=None):
    from compare.joints import kinect_to_utd

    motion = kinect_to_utd(from_kinect_frames(frames))
    return _analyze(motion, fps=fps, template_path=template_path)
