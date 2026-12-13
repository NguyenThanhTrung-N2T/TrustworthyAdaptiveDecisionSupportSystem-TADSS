"""Chọn tham số ánh xạ của `RiskAdjusted` và các chỉ số G-B / G-C / G-D (Epic 6D-C, task T11; plan Mục 4.2, Mục 5, Phụ lục A.3).

Mô phỏng đúng thứ được deploy trên dữ liệu khách sạn (quần thể A.3 của `risk_table.population`):
- **Default** (cấu hình PT): hạng luôn STANDARD ⇒ `APPROVED` 50 %; đơn `adr × số đêm ≥ 750 EUR` (`hotel_adapter.HIGH_VALUE_THRESHOLD`) ⇒ `NEED_APPROVAL`.
  Khách sạn không có bộ đếm không đến / hết hạn thanh toán nên hai luật còn lại của Default không bao giờ khớp.
- **RiskAdjusted** trên bảng đóng băng học tại đầu dải (`evaluate` mặc định mốc cắt = đầu dải − 24 giờ, đúng `hotel-v1` khi đầu dải là 01/09/2016):
  nền khác `APPROVED` ⇒ giữ nguyên; khách vãng lai (`is_repeated_guest = 0`) hoặc `Cancelled = 0` ⇒ giữ nền; còn lại `max(nền, r_risk)` làm tròn 4 chữ số.
- **Nhóm được định tuyến** = thành viên có `Cancelled > 0` (đúng `HasAdverseHistory` với bộ đếm `Cancelled` của PT). Khác T05 (`evaluate_new` tính
  cả khách vãng lai có `Cancelled > 0`): ghi trong đăng ký trước.

Chỉ số của nhóm được định tuyến (toàn bộ khách chỉ để mô tả):
- G-B: AUC của p̂ khách so với nhãn L2 (KTC 95 %); BSS so với **tỷ lệ chung của toàn tập học** (ô gốc bảng đóng băng: "mọi khách như nhau", A.1
  E1) là tham chiếu chính; BSS so với tỷ lệ của nhóm được định tuyến trên tập học (định nghĩa cũ của T05, bị trôi nền thổi phồng) chỉ để mô tả.
- G-C: ΔCoverage = trung bình (RiskAdjusted − Default) trên đơn gây thiệt hại, ΔBurden = như vậy trên đơn không gây thiệt hại, NB = ΔCoverage − ΔBurden
  (KTC 95 % bootstrap). `NEED_APPROVAL` giống nhau ở hai bên nên Δ = 0; Coverage / Burden tuyệt đối tính `NEED_APPROVAL` = 1 (PT-03).
- G-D: tỷ lệ đơn có cọc khác Default, số mức cọc, entropy (bit) của phân bố quyết định, Spearman(mức cọc, p̂) trên đơn `APPROVED`.
Bootstrap theo khối tuần ISO của `requestedAt`, 2.000 lần, seed `risk_table.BOOTSTRAP_SEED`.

Luật kết luận (`verdict`, Mục 4.2) và luật chọn tham số (`choose`) cố định ở đây TRƯỚC khi chạy lưới; `docs/research/PREREGISTRATION_RISK_ADJUSTED.md`
chép lại nguyên văn. Chạy (từ `tools/`): `python -m evidence.risk_selection --hotel-csv ../data/datasets/hotels.csv --out <thư mục>` — chỉ dải
01–04/2016 và 05–08/2016; `evaluate` từ chối dải chạm tập kiểm tra trừ khi được gọi với `open_test_set=True` (chỉ `preregistered_test.py`).
"""
from __future__ import annotations

import argparse
import json
import math
import random
import sys
from collections import Counter, defaultdict
from dataclasses import dataclass
from datetime import date
from decimal import Decimal
from pathlib import Path
from typing import Any, Sequence

from evidence import hotel_adapter, policy_metrics
from evidence import risk_table as rt

DEFAULT_RATE = Decimal("0.5")  # Default: StandardDepositRate; khách sạn luôn hạng STANDARD
HIGH_VALUE_THRESHOLD = hotel_adapter.HIGH_VALUE_THRESHOLD  # 750 EUR: Default ⇒ NEED_APPROVAL
NEED_APPROVAL_RATE = Decimal(1)  # Coverage / Burden tuyệt đối (PT-03, cách chính)
MIN_ROUTED, MIN_EVENTS = 300, 30  # dưới ngưỡng ⇒ "không đủ mẫu" (Mục 4.2)
MIN_COVERAGE_GAIN = 0.005  # ΔCoverage ≥ 0,5 điểm %
P = rt.MappingParams


def _params(p_lo: str, p_hi: str, r_lo: str, r_hi: str, m_customer: int) -> rt.MappingParams:
    return P(Decimal(p_lo), Decimal(p_hi), Decimal(r_lo), Decimal(r_hi), Decimal(20), Decimal(m_customer))


# Lưới 12 bộ (cố định trước khi chạy; M = 20 theo A.2). S01 = tham số khởi điểm. Ngưỡng nâng hiệu dụng với nền 50 %: p̂ > PLo + (0,5 − RLo)/(RHi − RLo)·(PHi − PLo).
GRID: tuple[tuple[str, rt.MappingParams], ...] = (
    ("S01", _params("0.10", "0.40", "0.2", "0.8", 5)),
    ("S02", _params("0.10", "0.40", "0.2", "0.8", 2)),
    ("S03", _params("0.10", "0.40", "0.2", "0.8", 10)),
    ("S04", _params("0.05", "0.35", "0.2", "0.8", 5)),
    ("S05", _params("0.15", "0.45", "0.2", "0.8", 5)),
    ("S06", _params("0.20", "0.50", "0.2", "0.8", 5)),
    ("S07", _params("0.10", "0.60", "0.2", "0.8", 5)),
    ("S08", _params("0.10", "0.30", "0.2", "0.8", 5)),
    ("S09", _params("0.10", "0.40", "0.2", "1.0", 5)),
    ("S10", _params("0.10", "0.40", "0.2", "0.6", 5)),
    ("S11", _params("0.10", "0.40", "0.5", "0.8", 5)),
    ("S12", _params("0.25", "0.55", "0.5", "1.0", 5)),
)


@dataclass(frozen=True)
class Decision:
    """Quyết định của một đơn: p̂ khách, mức Default / RiskAdjusted (`None` = `NEED_APPROVAL`), có được định tuyến không."""

    booking: rt.Booking
    p: float
    routed: bool
    default_rate: Decimal | None
    ra_rate: Decimal | None


def default_rate(booking: rt.Booking) -> Decimal | None:
    return None if booking.price >= HIGH_VALUE_THRESHOLD else DEFAULT_RATE


def decide(bookings: Sequence[rt.Booking], start: date, end: date, table: rt.RiskTable, params: rt.MappingParams) -> list[Decision]:
    """Quyết định của hai strategy cho mọi đơn đặt trong `[start, end)` (không tự kiểm tập kiểm tra: `evaluate` kiểm trước khi gọi)."""
    cache: dict[tuple[int, Decimal, Decimal, Decimal | None, bool], tuple[float, Decimal | None]] = {}
    decisions = []
    for booking in bookings:
        if not start <= booking.requested < end:
            continue
        n, k = rt.customer_counts(table, booking.history())
        routed = booking.member and k > 0
        base = default_rate(booking)
        key = (rt.lead_cell_index(booking.lead), n, k, base, routed)
        if key not in cache:
            p = float(rt.customer_probability(rt.cell_probability(table, params, booking.lead), params, n, k))
            ra = rt.score(table, params, base, n, k, booking.lead).rate if routed and base is not None else base
            cache[key] = (p, ra)
        p, ra = cache[key]
        decisions.append(Decision(booking, p, routed, base, ra))
    return decisions


def _rate(value: Decimal | None) -> float:
    return float(NEED_APPROVAL_RATE if value is None else value)


def _block(decision: Decision) -> tuple[int, int]:
    return decision.booking.requested.isocalendar()[:2]


def trade_off(decisions: Sequence[Decision], seed: int, iterations: int) -> dict[str, Any]:
    """G-C: ΔCoverage, ΔBurden, NB (RiskAdjusted − Default) và Coverage / Burden tuyệt đối; KTC 95 % bootstrap khối tuần."""
    blocks: dict[tuple[int, int], list[float]] = defaultdict(lambda: [0.0, 0.0, 0.0, 0.0])
    absolute = {"default": [0.0, 0.0], "risk_adjusted": [0.0, 0.0]}  # [tổng trên đơn thiệt hại, tổng trên đơn không thiệt hại]
    for d in decisions:
        delta = _rate(d.ra_rate) - _rate(d.default_rate)
        loss = d.booking.loss
        aggregate = blocks[_block(d)]
        aggregate[0 if loss else 2] += delta
        aggregate[1 if loss else 3] += 1
        absolute["default"][0 if loss else 1] += _rate(d.default_rate)
        absolute["risk_adjusted"][0 if loss else 1] += _rate(d.ra_rate)

    def measure(parts: Sequence[Sequence[float]]) -> tuple[float, float, float] | None:
        d_loss, n_loss, d_ok, n_ok = (sum(part[i] for part in parts) for i in range(4))
        if n_loss == 0 or n_ok == 0:
            return None
        return d_loss / n_loss, d_ok / n_ok, d_loss / n_loss - d_ok / n_ok

    point = measure(list(blocks.values()))
    positives = sum(d.booking.loss for d in decisions)
    negatives = len(decisions) - positives
    result: dict[str, Any] = {
        "coverage": {key: value[0] / positives if positives else None for key, value in absolute.items()},
        "burden": {key: value[1] / negatives if negatives else None for key, value in absolute.items()},
    }
    if point is None:
        return {**result, "delta_coverage": None, "delta_burden": None, "nb": None, "nb_ci95": {"low": None, "high": None, "samples": 0}}
    rnd, keys, samples = random.Random(seed), sorted(blocks), []
    for _ in range(iterations):
        sample = measure([blocks[rnd.choice(keys)] for _ in keys])
        if sample is not None:
            samples.append(sample[2])
    return {**result, "delta_coverage": point[0], "delta_burden": point[1], "nb": point[2], "nb_ci95": policy_metrics.ci95(samples)}


def _ranks(values: Sequence[float]) -> list[float]:
    order = sorted(range(len(values)), key=lambda i: values[i])
    ranks = [0.0] * len(values)
    i = 0
    while i < len(order):
        j = i
        while j + 1 < len(order) and values[order[j + 1]] == values[order[i]]:
            j += 1
        for position in range(i, j + 1):
            ranks[order[position]] = (i + j) / 2 + 1
        i = j + 1
    return ranks


def spearman(xs: Sequence[float], ys: Sequence[float]) -> float | None:
    """Spearman (hạng trung bình khi trùng); `None` khi ít hơn 2 điểm hoặc một bên hằng."""
    if len(xs) != len(ys) or len(xs) < 2:
        return None
    rx, ry = _ranks(xs), _ranks(ys)
    mx, my = sum(rx) / len(rx), sum(ry) / len(ry)
    sxy = sum((a - mx) * (b - my) for a, b in zip(rx, ry))
    sxx, syy = sum((a - mx) ** 2 for a in rx), sum((b - my) ** 2 for b in ry)
    return None if sxx == 0 or syy == 0 else sxy / math.sqrt(sxx * syy)


def flexibility(decisions: Sequence[Decision]) -> dict[str, Any]:
    """G-D: tỷ lệ đơn có cọc khác Default, số mức, entropy (bit) của quyết định (`NEED_APPROVAL` là một mức), Spearman(mức cọc, p̂) trên `APPROVED`."""
    outcomes = Counter("NEED_APPROVAL" if d.ra_rate is None else str(d.ra_rate) for d in decisions)
    total = len(decisions)
    entropy = -sum(c / total * math.log2(c / total) for c in outcomes.values()) if total else None
    approved = [d for d in decisions if d.ra_rate is not None]
    return {
        "changed_share": sum(d.ra_rate != d.default_rate for d in decisions) / total if total else None,
        "levels": len(outcomes), "entropy_bits": entropy,
        "spearman_rate_p": spearman([float(d.ra_rate) for d in approved if d.ra_rate is not None], [d.p for d in approved]),
    }


def evaluate(bookings: Sequence[rt.Booking], start: date, end: date, params: rt.MappingParams, *, seed: int = rt.BOOTSTRAP_SEED,
             iterations: int = rt.BOOTSTRAP_ITERATIONS, open_test_set: bool = False) -> dict[str, Any]:
    """G-B / G-C / G-D trên đơn đặt trong `[start, end)` với bảng đóng băng học ở đầu dải; nhóm chính là nhóm được định tuyến."""
    rt.ensure_outside_test_range(start, end, open_test_set)
    cutoff = start - rt.GRACE
    training = rt.training_rows(bookings, cutoff, rt.RULE_NEW)
    table = rt.learn_table(training, "hotel-v1")
    overall = table.root.k / table.root.n
    routed_training = [b for b in training if b.member and rt.customer_counts(table, b.history())[1] > 0]
    routed_rate = sum(b.loss for b in routed_training) / len(routed_training) if routed_training else None
    decisions = decide(bookings, start, end, table, params)
    groups = {"routed": [d for d in decisions if d.routed], "all": decisions}
    result: dict[str, Any] = {
        "range": [start.isoformat(), end.isoformat()], "params": params_document(params),
        "table": {"cutoff": cutoff.isoformat(), "document": rt.table_document(table), "overall_rate": overall,
                  "routed_training_n": len(routed_training), "routed_training_rate": routed_rate},
    }
    for name, group in groups.items():
        records = [(d.p, overall, d.booking.loss, _block(d)) for d in group]
        learn = rt._summarize(records, seed, iterations)
        old = rt._summarize([(d.p, routed_rate, d.booking.loss, _block(d)) for d in group], seed, iterations) if name == "routed" else None
        result[name] = {
            "n": learn["n"], "positives": learn["positives"],
            "g_b": {key: learn.get(key) for key in ("auc", "auc_ci95", "auc_undefined", "brier_model", "brier_base", "bss", "bss_ci95", "delta_r")}
            | ({"bss_vs_routed_training": old.get("bss"), "bss_vs_routed_training_ci95": old.get("bss_ci95")} if old else {}),
            "g_c": trade_off(group, seed, iterations), "g_d": flexibility(group),
        }
    result["verdict"] = verdict(result["routed"])
    return result


def params_document(params: rt.MappingParams) -> dict[str, str]:
    return {"PLo": str(params.p_lo), "PHi": str(params.p_hi), "RLo": str(params.r_lo), "RHi": str(params.r_hi), "M": str(params.m), "MCustomer": str(params.m_customer)}


def is_better(group: dict[str, Any]) -> bool:
    """Tiêu chí "tốt hơn" của Mục 4.2 (không xét ngưỡng mẫu): NB > 0, cận dưới KTC 95 % > 0, ΔCoverage ≥ 0,5 điểm %."""
    g_c = group["g_c"]
    low = g_c["nb_ci95"]["low"]
    return g_c["nb"] is not None and g_c["nb"] > 0 and low is not None and low > 0 and g_c["delta_coverage"] >= MIN_COVERAGE_GAIN


def enough_sample(group: dict[str, Any]) -> bool:
    return group["n"] >= MIN_ROUTED and group["positives"] >= MIN_EVENTS


def verdict(group: dict[str, Any]) -> dict[str, Any]:
    """Luật quyết định Mục 4.2, theo thứ tự: không đủ mẫu ⇒ như KTC chứa 0; cận trên KTC của NB < 0 ⇒ không PRIMARY; "tốt hơn" ⇒ PRIMARY "tốt hơn";
    còn lại ⇒ PRIMARY "chưa chứng minh được tốt hơn"."""
    high = group["g_c"]["nb_ci95"]["high"]
    if not enough_sample(group):
        code, primary = "INSUFFICIENT_SAMPLE", True
        text = (f"Không đủ mẫu (nhóm được định tuyến {group['n']} đơn / {group['positives']} sự kiện < {MIN_ROUTED} / {MIN_EVENTS}): xử lý như KTC chứa 0 ⇒ "
                "PRIMARY; chưa chứng minh được tốt hơn; an toàn đã chứng minh (G-A, G-F).")
    elif high is not None and high < 0:
        code, primary, text = "WORSE", False, "Cận trên KTC 95 % của NB < 0: tệ hơn Default một cách chắc chắn ⇒ không PRIMARY, giữ shadow."
    elif is_better(group):
        code, primary, text = "BETTER", True, "NB > 0, cận dưới KTC 95 % > 0 và ΔCoverage ≥ 0,5 điểm % ⇒ PRIMARY, tốt hơn Default."
    else:
        code, primary, text = "NOT_PROVEN", True, "KTC 95 % của NB chứa 0 ⇒ PRIMARY; chưa chứng minh được tốt hơn; an toàn đã chứng minh (G-A, G-F)."
    return {"code": code, "primary": primary, "text": text, "enough_sample": enough_sample(group), "better": is_better(group)}


def choose(development: dict[str, dict[str, Any]], confirmation: dict[str, dict[str, Any]]) -> dict[str, Any]:
    """Luật chọn (cố định trước khi chạy): (1) trên dải phát triển, bộ "đủ điều kiện" là bộ đạt `is_better` của nhóm được định tuyến (không xét ngưỡng
    mẫu); (2) xếp theo NB giảm dần, rồi ΔBurden tăng dần, rồi thứ tự lưới; (3) đi theo thứ hạng, bộ đầu tiên đạt trên dải xác nhận **đủ** tiêu chí
    "tốt hơn" của Mục 4.2 (gồm ngưỡng mẫu 300 / 30) được chọn; (4) không bộ nào đạt xác nhận ⇒ chọn bộ hạng 1 (hoặc S01 nếu không bộ nào đủ điều kiện),
    ghi "xác nhận trượt" và vẫn đi tiếp theo luật Mục 4.2."""
    order = [set_id for set_id, _ in GRID]
    eligible = [set_id for set_id in order if is_better(development[set_id]["routed"])]
    ranked = sorted(eligible, key=lambda s: (-development[s]["routed"]["g_c"]["nb"], development[s]["routed"]["g_c"]["delta_burden"], order.index(s)))
    confirmed = [s for s in ranked if is_better(confirmation[s]["routed"]) and enough_sample(confirmation[s]["routed"])]
    chosen = confirmed[0] if confirmed else (ranked[0] if ranked else order[0])
    return {"eligible": eligible, "ranked": ranked, "confirmed": confirmed, "chosen": chosen, "confirmation_passed": bool(confirmed),
            "fallback_to_start": not ranked}


def run(hotel_csv: Path, out_dir: Path, iterations: int = rt.BOOTSTRAP_ITERATIONS) -> dict[str, Any]:
    digest = rt.verify_dataset(hotel_csv)
    bookings, stats = rt.population(hotel_adapter.load_rows(hotel_csv))  # population bỏ mọi dòng từ 01/09/2016 ngay khi đọc
    development = {set_id: evaluate(bookings, *rt.DEV_RANGE, params, iterations=iterations) for set_id, params in GRID}
    confirmation = {set_id: evaluate(bookings, *rt.CONFIRM_RANGE, params, iterations=iterations) for set_id, params in GRID}
    report = {"dataset": {"sha256": digest, "filters": stats}, "bootstrap": {"unit": "ISO week of requestedAt", "iterations": iterations, "seed": rt.BOOTSTRAP_SEED},
              "grid": {set_id: params_document(params) for set_id, params in GRID}, "development": development, "confirmation": confirmation,
              "selection": choose(development, confirmation)}
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "risk_selection.json").write_text(json.dumps(report, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    return report


def _f(value: float | None, digits: int = 3) -> str:
    return "–" if value is None else f"{value:.{digits}f}".replace(".", ",")


def markdown(report: dict[str, Any]) -> str:
    """Bảng đủ 12 bộ × hai dải (nhóm được định tuyến) cho báo cáo / đăng ký trước."""
    lines = []
    for range_name in ("development", "confirmation"):
        lines += [f"**{range_name}**", "", "| Bộ | n / sự kiện | AUC (KTC) | BSS chung | ΔCoverage | ΔBurden | NB (KTC 95 %) | Đổi cọc | Mức | Tốt hơn |",
                  "| :--- | ---: | :--- | ---: | ---: | ---: | :--- | ---: | ---: | :---: |"]
        for set_id, _ in GRID:
            g = report[range_name][set_id]["routed"]
            b, c, d = g["g_b"], g["g_c"], g["g_d"]
            lines.append(f"| {set_id} | {g['n']} / {g['positives']} | {_f(b['auc'])} ({_f(b['auc_ci95']['low'])}; {_f(b['auc_ci95']['high'])}) | {_f(b['bss'])} | "
                         f"{_f(c['delta_coverage'], 4)} | {_f(c['delta_burden'], 4)} | {_f(c['nb'], 4)} ({_f(c['nb_ci95']['low'], 4)}; {_f(c['nb_ci95']['high'], 4)}) | "
                         f"{_f(d['changed_share'])} | {d['levels']} | {'có' if is_better(g) else 'không'} |")
        lines.append("")
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python -m evidence.risk_selection", description="Chạy lưới 12 bộ tham số trên dải 01–04 và 05–08/2016 (không chạm tập kiểm tra).")
    parser.add_argument("--hotel-csv", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True, help="thư mục ghi risk_selection.json")
    parser.add_argument("--iterations", type=int, default=rt.BOOTSTRAP_ITERATIONS)
    arguments = parser.parse_args(argv)
    for stream in (sys.stdout, sys.stderr):
        getattr(stream, "reconfigure", lambda **_: None)(encoding="utf-8")
    try:
        report = run(arguments.hotel_csv, arguments.out, arguments.iterations)
    except (OSError, ValueError) as error:
        print(f"LỖI: {error}", file=sys.stderr)
        return 2
    print(markdown(report))
    print(json.dumps(report["selection"], ensure_ascii=False))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
