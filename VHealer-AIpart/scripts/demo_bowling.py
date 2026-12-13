"""一条命令演示"标准保龄球数据 vs 实时采集"的完整比对。

演示不需要 Kinect：脚本把一条 UTD-MHAD 标准录制伪装成实时采集的 Kinect 数据，
逐帧喂进 RealtimeComparator（可选按 30fps 真实节奏），最后给出报告和对比图。

用法：
    python -m scripts.demo_bowling                 # 快速演示（不等待）
    python -m scripts.demo_bowling --realtime      # 按 30fps 播放，像真的在采集
    python -m scripts.demo_bowling --case a12_s5_t1
"""

import argparse
import json
import os
import sys
import time
from pathlib import Path

import numpy as np

# 允许从任意工作目录运行（IDE 直接点运行、双击、绝对路径调用都可以）
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare import compare, load_template, plot_comparison  # noqa: E402
from compare.io import list_utd_files, load_utd_mat  # noqa: E402
from compare.joints import utd_to_kinect  # noqa: E402
from compare.realtime import RealtimeComparator  # noqa: E402
from compare.report import format_report  # noqa: E402
from compare.template import build_template  # noqa: E402


def _stream(case_kinect: np.ndarray, comparator, realtime: bool) -> dict:
    """逐帧送入，模拟实时采集；打印进度。"""
    total = len(case_kinect)
    last = None
    for i, frame in enumerate(case_kinect):
        last = comparator.push(frame, is_kinect=True) or last
        if last and (i % 10 == 0 or i == total - 1):
            print(f"   [{i + 1:>3}/{total}] 进度 {last['progress']:.2f}  "
                  f"阶段 {last['stage']:<6s}  当前偏差 {last['deviation_cm']:5.1f} cm")
        if realtime:
            time.sleep(1 / 30)
    return last


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--case", default="a12_s3_t2", help="用来伪装成实时采集的那条标准录制")
    ap.add_argument("--realtime", action="store_true", help="按 30fps 播放，演示更真实")
    ap.add_argument("--workdir", default="compare/out")
    ap.add_argument("--no-plot", action="store_true")
    args = ap.parse_args()

    try:
        sys.stdout.reconfigure(encoding="utf-8")
    except Exception:
        pass

    files = [f for f in list_utd_files("data/Skeleton") if f.match("a12_*.mat")]
    case = next((f for f in files if f.stem.startswith(args.case)), None)
    if case is None:
        data_dir = Path("data/Skeleton").resolve()
        print(f"[错误] 在 {data_dir} 下没找到匹配 {args.case} 的 a12_*.mat")
        print(f"       当前工作目录：{Path.cwd()}，找到 {len(files)} 个骨架文件")
        return 1
    work = Path(args.workdir)
    work.mkdir(parents=True, exist_ok=True)

    print("=" * 68)
    print(" 演示：UTD-MHAD 标准保龄球数据  vs  实时采集骨架")
    print("=" * 68)
    print(f"\n[1/3] 构建标准模板（{len(files) - 1} 条参考，特意排除本次演示的录制）...")
    others = [f for f in files if f != case]
    tpl_path = work / "_demo_tpl.npz"
    build_template(others, tpl_path, verbose=False)
    print(f"      模板：{len(others)} 条参考录制 -> {tpl_path}")

    print(f"\n[2/3] 把 {case.name} 伪装成 Kinect 实时数据，逐帧比对 ...")
    raw = load_utd_mat(case)
    kinect_frames = utd_to_kinect(raw)
    comparator = RealtimeComparator(template_path=tpl_path)
    _stream(kinect_frames, comparator, args.realtime)

    print("\n[3/3] 采集结束，输出报告")
    result = comparator.finish()
    canon = result.pop("canonical")
    report = format_report(result, title=f"实时采集 vs 标准保龄球（{case.name}）")
    print("\n" + report)

    (work / "demo_report.json").write_text(
        json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    if not args.no_plot:
        png = plot_comparison(canon, load_template(tpl_path), result,
                              work / "demo_compare.png",
                              title=f"保龄球动作比对演示：{case.name}")
        print(f"对比图：{png}")
    print(f"报告文件：{work / 'demo_report.json'}")

    # 对照组：把同一动作的持球臂伸展幅度砍半，看分数怎么掉
    print("\n[对照] 同一条动作，持球臂伸展幅度减半（模拟“抬臂不到位”）：")
    tpl = load_template(tpl_path)
    half_arm = canon.copy()
    shoulder = canon[:, 8]                      # 右肩 (T, 3)
    for j in (9, 10, 11):                       # 右肘、右腕、右手
        half_arm[:, j] = shoulder + (canon[:, j] - shoulder) * 0.4
    bad = compare(half_arm, tpl, live_scale_m=result.get("scale_m"))
    print(f"      相似度 {bad['similarity']:.1f}  {bad['verdict']}  "
          f"整体偏差 {bad['rmse']['overall_cm']:.1f} cm")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
