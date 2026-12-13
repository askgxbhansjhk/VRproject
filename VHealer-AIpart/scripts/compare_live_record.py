"""把一段实时采集的骨架与标准模板比对，输出 JSON 报告和对比图。

支持三种录制格式（见 compare/io.py）：
    .npy   (T, 25, 3) 或 (T, 75)
    .jsonl 每行 {"joints": [[x,y,z] * 25]}
    .txt   每行 75 个浮点数（与 data/dataset/data.txt 同一格式）

用法：
    python -m scripts.compare_live_record --input recordings/rep1.npy --fps 30
"""

import argparse
import json
import os
import sys
from pathlib import Path

# 允许从任意工作目录运行（IDE 直接点运行、绝对路径调用都可以）
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare import analyze_recording, load_template, plot_comparison  # noqa: E402
from compare.report import print_report  # noqa: E402


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--input", required=True, help="实时录制文件")
    ap.add_argument("--fps", type=float, default=30.0)
    ap.add_argument("--template", default=None)
    ap.add_argument("--out", default="compare/out")
    ap.add_argument("--no-plot", action="store_true")
    args = ap.parse_args()

    result, canon, info = analyze_recording(args.input, fps=args.fps,
                                            template_path=args.template)
    out = Path(args.out)
    out.mkdir(parents=True, exist_ok=True)
    stem = Path(args.input).stem

    report = out / f"{stem}_report.json"
    report.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")
    print_report(result, title=f"保龄球动作比对：{Path(args.input).name}")
    print(f"报告: {report}")

    if not args.no_plot:
        tpl_path = args.template or "compare/templates/bowling_utd_a12.npz"
        png = plot_comparison(canon, load_template(tpl_path), result,
                              out / f"{stem}_compare.png",
                              title=f"保龄球动作比对：{Path(args.input).name}")
        print(f"对比图: {png}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
