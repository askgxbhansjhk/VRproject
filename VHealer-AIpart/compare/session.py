"""比对会话：给源源不断的实时骨架加一个"开始 / 结束"的边界。

实时数据是持续流入的，而比对需要"一次完整动作"。所以需要两件事：
  1. 开关：什么时候开始记录、什么时候结束；
  2. 自动收尾：患者做完动作站定后自动结束，避免忘记按停止。

状态机：idle -> recording -> analyzing -> idle

结束方式（任意一个满足即结束）：
  * 显式调用 stop()；
  * 自动：检测到动作后，连续 still_seconds 秒没有明显运动；
  * 兜底：超过 max_seconds 秒。
"""

import json
import threading
import time
import traceback
from pathlib import Path

import numpy as np

from compare.evaluate import compare
from compare.io import load_template
from compare.joints import kinect_to_utd
from compare.preprocess import normalize
from compare.realtime import RealtimeComparator
from compare.report import format_report
from compare.template import DEFAULT_TEMPLATE

# 相邻两帧任一关节位移超过该值（米）就认为在动；静止抖动通常 < 3 mm
MOTION_THRESHOLD_M = 0.012


class ComparisonSession:
    """一次"采集 + 比对"的会话。

    参数
        template_path: 标准模板
        fps: 采集帧率
        min_frames: 少于此帧数不允许结束，避免误触
        max_seconds: 最长录制时长（兜底）
        still_seconds: 动作结束后静止多久自动收尾
        auto_stop: 是否启用自动收尾
        on_result: 比对完成回调，参数是报告 dict
        on_progress: 录制中的进度回调（默认关闭，避免拖慢 30fps 主循环）
    """

    def __init__(self, template_path=None, fps: float = 30.0, min_frames: int = 30,
                 max_seconds: float = 10.0, still_seconds: float = 1.2,
                 auto_stop: bool = True, on_result=None, on_progress=None,
                 progress_every: int = 10, track_progress: bool = True,
                 result_dir: str | Path = "compare/out", save_result: bool = True,
                 verbose: bool = True):
        self.template_path = Path(template_path or DEFAULT_TEMPLATE)
        self.fps = float(fps)
        self.min_frames = int(min_frames)
        self.max_seconds = float(max_seconds)
        self.still_seconds = float(still_seconds)
        self.auto_stop = bool(auto_stop)
        self.on_result = on_result
        self.on_progress = on_progress
        self.progress_every = max(1, int(progress_every))
        self.track_progress = bool(track_progress)
        self.result_dir = Path(result_dir)
        self.save_result = save_result
        self.verbose = verbose

        self._lock = threading.RLock()
        self._state = "idle"
        self._frames: list[np.ndarray] = []
        self._start_time = 0.0
        self._had_motion = False
        self._still_frames = 0
        self._progress_counter = 0
        self._comparator = None
        self._latest_feedback = None
        self.last_result = None
        self.last_canonical = None
        self.last_scale_m = None
        self.last_reason = ""        # 最近一次收尾的原因（自动收尾 / 超时 / 手动）

    # ---------- 状态 ----------
    @property
    def state(self) -> str:
        with self._lock:
            return self._state

    def status(self) -> dict:
        with self._lock:
            elapsed = time.monotonic() - self._start_time if self._state == "recording" else 0.0
            st = {
                "state": self._state,
                "frames": len(self._frames),
                "elapsed": round(elapsed, 2),
                "had_motion": self._had_motion,
                "min_frames": self.min_frames,
                "auto_stop": self.auto_stop,
            }
            fb = self._latest_feedback
        if fb:
            st.update({
                "progress": fb.get("progress", 0.0),
                "stage": fb.get("stage", ""),
                "deviation_cm": fb.get("deviation_cm"),
                "mean_deviation_cm": fb.get("mean_deviation_cm"),
                "scale_m": fb.get("scale_m"),
            })
        return st

    # ---------- 开关 ----------
    def start(self) -> dict:
        with self._lock:
            if self._state == "recording":
                return self.status()
            self._frames = []
            self._start_time = time.monotonic()
            self._had_motion = False
            self._still_frames = 0
            self._progress_counter = 0
            self._latest_feedback = None
            self.last_reason = ""
            self._state = "recording"
            self._comparator = (RealtimeComparator(template_path=self.template_path,
                                                   fps=self.fps)
                                if self.track_progress else None)
        if self.verbose:
            print("[Compare] 开始记录，请完成一次动作 ...")
        return self.status()

    def stop(self, reason: str = "manual") -> dict:
        with self._lock:
            if self._state != "recording":
                return self.status()
            frames = list(self._frames)
            self._state = "analyzing"
            self.last_reason = reason
        if self.verbose:
            print(f"[Compare] 结束记录（{reason}，{len(frames)} 帧），开始比对 ...")
        threading.Thread(target=self._finalize, args=(frames, reason), daemon=True).start()
        return self.status()

    # ---------- 每帧 ----------
    def on_frame(self, frame) -> dict | None:
        """把实时的一帧（25 关节，米制）送进来。录制中返回状态，否则返回 None。"""
        f = np.asarray(frame, dtype=np.float64)
        if f.shape != (25, 3):
            raise ValueError(f"单帧应为 (25,3) 的 Kinect 关节，实际 {f.shape}")

        should_stop, reason = False, ""
        with self._lock:
            if self._state != "recording":
                return None

            if self._frames:
                speed = float(np.linalg.norm(f - self._frames[-1], axis=1).max())
                if speed > MOTION_THRESHOLD_M:
                    self._had_motion = True
                    self._still_frames = 0
                elif self._had_motion:
                    self._still_frames += 1
            self._frames.append(f.copy())

            elapsed = time.monotonic() - self._start_time
            if self.auto_stop and self._had_motion and \
                    self._still_frames >= self.still_seconds * self.fps:
                should_stop, reason = True, "动作结束自动收尾"
            elif elapsed >= self.max_seconds:
                should_stop, reason = True, "达到最长录制时长"

        # 进度跟踪必须逐帧喂给 comparator（包括 min_frames 之前的帧），
        # 否则它的缓冲区会漏帧、永远凑不够帧数；对外回调再按 progress_every 节流。
        if self._comparator is not None:
            try:
                fb = self._comparator.push(f, is_kinect=True)
            except Exception:
                fb = None
                traceback.print_exc()
            if fb:
                with self._lock:
                    self._latest_feedback = fb
                if self.on_progress:
                    self._progress_counter += 1
                    if self._progress_counter % self.progress_every == 0:
                        self.on_progress(fb)

        if should_stop:
            self.stop(reason)
            return self.status()
        return self.status()

    # ---------- 收尾 ----------
    def _finalize(self, frames, reason: str) -> None:
        try:
            tpl = load_template(self.template_path)
            raw = np.stack(frames, axis=0)               # (T, 25, 3)
            utd = kinect_to_utd(raw)                     # (T, 20, 3)
            canon, info = normalize(utd, src_fps=self.fps,
                                    dst_fps=float(tpl["fps"]),
                                    trim_motion=True, target_len=None)
            result = compare(canon, tpl, live_scale_m=info["scale"], fps=self.fps)
            result["session"] = {"frames": len(frames), "reason": reason,
                                 "duration": round(len(frames) / self.fps, 2)}
            self.last_result = result
            # 供可视化直接使用（不写进 JSON，避免报告体积膨胀）
            self.last_canonical = canon
            self.last_scale_m = info["scale"]

            if self.verbose:
                print("\n" + format_report(result, title="本次采集 vs 标准保龄球动作"))
            if self.save_result:
                self.result_dir.mkdir(parents=True, exist_ok=True)
                path = self.result_dir / f"session_{time.strftime('%Y%m%d_%H%M%S')}.json"
                path.write_text(json.dumps(result, ensure_ascii=False, indent=2),
                                encoding="utf-8")
                if self.verbose:
                    print(f"[Compare] 报告已保存: {path}")
            if self.on_result:
                self.on_result(result)
        except Exception:
            traceback.print_exc()
        finally:
            with self._lock:
                self._state = "idle"
                self._frames = []
                self._comparator = None
