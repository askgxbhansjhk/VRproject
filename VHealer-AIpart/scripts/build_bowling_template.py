"""构建 UTD-MHAD 保龄球标准模板。

用法：
    python -m scripts.build_bowling_template
    python -m scripts.build_bowling_template --dir data/Skeleton --pattern "a12_*.mat"
"""

import argparse
import os
import sys
from pathlib import Path

# 允许从任意工作目录运行（IDE 直接点运行、绝对路径调用都可以）
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare.io import list_utd_files  # noqa: E402
from compare.template import build_template  # noqa: E402


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--dir", default="data/Skeleton")
    ap.add_argument("--pattern", default="a12_*.mat")
    ap.add_argument("--out", default="compare/templates/bowling_utd_a12.npz")
    ap.add_argument("--target-len", type=int, default=100)
    ap.add_argument("--fps", type=float, default=30.0)
    args = ap.parse_args()

    files = [p for p in list_utd_files(args.dir) if p.match(args.pattern)]
    if not files:
        print(f"[错误] {args.dir} 下没有匹配 {args.pattern} 的文件")
        return 1
    print(f"使用 {len(files)} 条参考录制构建模板 ...")
    build_template(files, args.out, fps=args.fps, target_len=args.target_len)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
