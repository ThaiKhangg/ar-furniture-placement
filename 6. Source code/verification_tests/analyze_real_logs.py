"""
Cong cu tong hop va ve bieu do tu du lieu do that tren thiet bi Android (5. Data/real_logs/):
- Doc ar_experiment_metrics.csv -> tinh TB +- SD theo 3 cau hinh BaselineA / ProposedB / ProposedC
  (FPS trung binh, FPS 1% low, Solver ms, RAM MB, ty le va cham ao/vat that/vuot bien, thoi gian thao tac).
- Doc ar_ruler_measurements.csv -> tinh sai so TB +- SD (cm), sai so cuc dai, ty le dat <= 2 cm.
- Xuat bang Markdown + bieu do PNG vao 5. Data/real_logs/ de dua truc tiep vao Chuong 4.
"""

import csv
import os
import sys
from collections import defaultdict
import numpy as np


def mean_std(vals):
    if not vals:
        return 0.0, 0.0
    arr = np.array(vals, dtype=np.float64)
    return float(np.mean(arr)), float(np.std(arr, ddof=1)) if len(arr) > 1 else 0.0


def analyze_metrics_csv(path):
    by_mode = defaultdict(list)
    with open(path, "r", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            by_mode[row["mode"]].append(row)

    summary_lines = [
        "## Ket qua do tren thiet bi Android that (A / B / C)",
        "",
        "| Cau hinh | So phien | FPS TB | FPS 1% low | Solver (ms) | RAM (MB) | Va cham/Vuot bien (%) | Thoi gian (s) |",
        "|:---|:---:|:---:|:---:|:---:|:---:|:---:|:---:|",
    ]
    chart_data = {}
    for mode in ("BaselineA", "ProposedB", "ProposedC"):
        rows = by_mode.get(mode, [])
        if not rows:
            continue
        fps_m, fps_s = mean_std([float(r["avg_fps"]) for r in rows])
        f1_m, f1_s = mean_std([float(r["fps_1pct_low"]) for r in rows])
        slv_m, slv_s = mean_std([float(r["avg_solver_ms"]) for r in rows])
        mem_m, _ = mean_std([float(r["mem_mb"]) for r in rows])
        col_m, col_s = mean_std([float(r["collision_rate_pct"]) for r in rows])
        tsk_m, tsk_s = mean_std([float(r["task_time_s"]) for r in rows])
        summary_lines.append(
            f"| {mode} | {len(rows)} | {fps_m:.1f} +- {fps_s:.1f} | {f1_m:.1f} +- {f1_s:.1f} | "
            f"{slv_m:.2f} +- {slv_s:.2f} | {mem_m:.0f} | {col_m:.1f} +- {col_s:.1f} | {tsk_m:.1f} +- {tsk_s:.1f} |"
        )
        chart_data[mode] = (fps_m, f1_m, col_m, slv_m, tsk_m)

    return "\n".join(summary_lines), chart_data


def analyze_ruler_csv(path):
    errs = []
    within2 = 0
    sources = defaultdict(int)
    with open(path, "r", encoding="utf-8") as f:
        for row in csv.DictReader(f):
            gt = float(row.get("groundtruth_m", 0.0))
            if gt <= 0.0:
                continue
            err = float(row["abs_error_cm"])
            errs.append(err)
            if err <= 2.0:
                within2 += 1
            sources[row.get("source", "Unknown")] += 1

    if not errs:
        return "Chua co mau do AR Ruler co groundtruth > 0."

    em, es = mean_std(errs)
    emax = max(errs)
    pct2 = 100.0 * within2 / len(errs)
    src_str = ", ".join(f"{k}: {v}" for k, v in sources.items())
    return (
        "## Ket qua do thuoc AR Ruler tren thiet bi that\n\n"
        f"- So doan do hop le: **{len(errs)}** ({src_str})\n"
        f"- Sai so tuyet doi trung binh: **{em:.2f} +- {es:.2f} cm**\n"
        f"- Sai so cuc dai: **{emax:.2f} cm**\n"
        f"- Ty le doan dat sai so <= 2.0 cm: **{pct2:.1f}%** ({within2}/{len(errs)})\n"
    )


def save_chart(chart_data, out_png):
    import matplotlib
    matplotlib.use("Agg")
    import matplotlib.pyplot as plt

    modes = [m for m in ("BaselineA", "ProposedB", "ProposedC") if m in chart_data]
    if not modes:
        return
    fps_vals = [chart_data[m][0] for m in modes]
    fps1_vals = [chart_data[m][1] for m in modes]
    col_vals = [chart_data[m][2] for m in modes]

    fig, axes = plt.subplots(1, 2, figsize=(10.5, 4.2), dpi=150)
    x = np.arange(len(modes))
    axes[0].bar(x - 0.18, fps_vals, 0.34, label="FPS TB", color="#1b6e4e")
    axes[0].bar(x + 0.18, fps1_vals, 0.34, label="FPS 1% low", color="#5da389")
    axes[0].axhline(30.0, color="#c0392b", linestyle="--", linewidth=1.0, label="Nguong 30 FPS")
    axes[0].set_xticks(x)
    axes[0].set_xticklabels(modes)
    axes[0].set_ylabel("FPS")
    axes[0].set_title("Hieu nang khung hinh tren Android")
    axes[0].legend(fontsize=8)

    axes[1].bar(x, col_vals, 0.45, color=["#c0392b", "#2980b9", "#1b6e4e"][: len(modes)])
    axes[1].set_xticks(x)
    axes[1].set_xticklabels(modes)
    axes[1].set_ylabel("Ty le vi pham (%)")
    axes[1].set_title("Ty le va cham / vuot bien")

    plt.tight_layout()
    plt.savefig(out_png, dpi=150)
    plt.close(fig)


def main():
    root = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
    log_dir = os.path.join(root, "5. Data", "real_logs")
    metrics_csv = os.path.join(log_dir, "ar_experiment_metrics.csv")
    ruler_csv = os.path.join(log_dir, "ar_ruler_measurements.csv")

    if "--check" in sys.argv:
        print("analyze_real_logs.py syntax & imports OK.")
        return

    report_parts = ["# Tong hop ket qua thuc nghiem tren thiet bi that", ""]
    if os.path.isfile(metrics_csv):
        md, cdata = analyze_metrics_csv(metrics_csv)
        report_parts.append(md)
        save_chart(cdata, os.path.join(log_dir, "real_device_benchmark_chart.png"))
        print(md)
    else:
        print(f"Chua tim thay {metrics_csv}. Hay chep tep CSV tu dien thoai Android vao 5. Data/real_logs/.")

    if os.path.isfile(ruler_csv):
        rmd = analyze_ruler_csv(ruler_csv)
        report_parts.append("")
        report_parts.append(rmd)
        print(rmd)
    else:
        print(f"Chua tim thay {ruler_csv}.")

    if os.path.isfile(metrics_csv) or os.path.isfile(ruler_csv):
        out_md = os.path.join(log_dir, "real_device_summary.md")
        with open(out_md, "w", encoding="utf-8") as f:
            f.write("\n".join(report_parts) + "\n")
        print(f"Da luu bao cao tong hop tai: {out_md}")


if __name__ == "__main__":
    main()

