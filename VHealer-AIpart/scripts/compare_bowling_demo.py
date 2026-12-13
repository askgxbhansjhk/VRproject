"""留一交叉验证 + 对比报告示例。

对每条 UTD-MHAD 录制，用它之外的所有录制建模板，再拿它当"实时数据"比一次，
以此检验比对流程本身是否稳定，并给出相似度分布；最后对一条录制做完整报告和可视化。

用法：
    python -m scripts.compare_bowling_demo
    python -m scripts.compare_bowling_demo --plot a12_s3_t2 --skip-loo
"""

import argparse
import json
import os
import sys
from pathlib import Path

import numpy as np

# 允许从任意工作目录运行（IDE 直接点运行、绝对路径调用都可以）
PROJECT_ROOT = Path(__file__).resolve().parents[1]
os.chdir(PROJECT_ROOT)
sys.path.insert(0, str(PROJECT_ROOT))

from compare import analyze_utd_file, load_template, plot_comparison  # noqa: E402
from compare.io import list_utd_files  # noqa: E402
from compare.template import build_template  # noqa: E402


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--dir", default="data/Skeleton")
    ap.add_argument("--pattern", default="a12_*.mat")
    ap.add_argument("--workdir", default="compare/out")
    ap.add_argument("--plot", default="a12_s3_t2", help="输出可视化图的那条录制前缀")
    ap.add_argument("--skip-loo", action="store_true", help="跳过留一验证")
    args = ap.parse_args()

    files = [p for p in list_utd_files(args.dir) if p.match(args.pattern)]
    if len(files) < 3:
        print(f"[错误] {args.dir} 下匹配 {args.pattern} 的文件不足 3 条")
        return 1
    work = Path(args.workdir)
    work.mkdir(parents=True, exist_ok=True)

    # 1) 正式模板：全部参考录制
    tpl_path = Path("compare/templates/bowling_utd_a12.npz")
    print(f"[1/3] 构建模板：{len(files)} 条参考录制 -> {tpl_path}")
    build_template(files, tpl_path, verbose=False)

    # 2) 留一验证
    if not args.skip_loo:
        print(f"[2/3] 留一验证（每条都用其余 {len(files) - 1} 条做模板）...")
        sims, rows = [], []
        for held in files:
            others = [f for f in files if f != held]
            build_template(others, work / "_loo_tmp.npz", verbose=False)
            res, _, _ = analyze_utd_file(held, template_path=work / "_loo_tmp.npz")
            sims.append(res["similarity"])
            rows.append({
                "file": held.name,
                "similarity": res["similarity"],
                "verdict": res["verdict"],
                "rmse_cm": res["rmse"]["overall_cm"],
                "matched_reference": res["match"]["reference"],
                "worst_joint": res["rmse"]["worst_joints"][0]["joint"],
                "worst_cm": res["rmse"]["worst_joints"][0]["error_cm"],
            })
        sims = np.array(sims)
        print(f"      相似度：均值 {sims.mean():.1f}  中位 {np.median(sims):.1f}  "
              f"范围 {sims.min():.1f}~{sims.max():.1f}  标准差 {sims.std():.1f}")
        print(f"      70 分以上占比 {(sims >= 70).mean() * 100:.0f}%")
        (work / "loo_report.json").write_text(
            json.dumps(rows, ensure_ascii=False, indent=2), encoding="utf-8")
        print(f"      明细: {work / 'loo_report.json'}")
    else:
        print("[2/3] 已跳过留一验证")

    # 3) 示例：拿一条没参与建模板的录制做比对（留出法，避免自己比自己）
    print("[3/3] 示例比对与可视化")
    target = next((f for f in files if f.stem.startswith(args.plot)), files[0])
    others = [f for f in files if f != target]
    build_template(others, work / "_demo_tpl.npz", verbose=False)
    res, canon, info = analyze_utd_file(target, template_path=work / "_demo_tpl.npz")
    (work / "example_report.json").write_text(
        json.dumps(res, ensure_ascii=False, indent=2), encoding="utf-8")
    summary = {k: res[k] for k in ("similarity", "verdict", "match", "rmse", "tempo")}
    print(json.dumps(summary, ensure_ascii=False, indent=2))

    png = plot_comparison(canon, load_template(work / "_demo_tpl.npz"), res,
                          work / "compare_example.png",
                          title=f"UTD-MHAD 保龄球比对示例（留出）：{target.name}")
    print(f"      图片: {png}")
    print(f"      报告: {work / 'example_report.json'}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
