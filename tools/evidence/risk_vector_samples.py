"""Vector đối chiếu Python ↔ C# của strategy `RiskAdjusted` (Epic 6D-C, task T10): **500 mẫu ngẫu nhiên có seed** (`build_sampled`,
`RiskAdjustedSampledVectors.json`), cùng dạng ca và cùng hàm kỳ vọng với `risk_vectors.py`; file đơn thật SmashCourt ở `risk_vector_replay.py`.

`random.Random(SAMPLE_SEED)` (seed ghi trong file), xen kẽ hai bảng thật `smashcourt-v1` (VND) / `hotel-v1` (EUR); bộ đếm theo bảy kiểu phủ biên (nhỏ,
lớn, rất lớn tới `int.MaxValue`, k = 0, k = n, p̂ sát PLo, p̂ sát PHi); thiệt hại chia ngẫu nhiên giữa các `LossCounters`, phần còn lại của `n` giữa
các bộ đếm `ExposureCounters` khác, bộ đếm ngoài bảng ngẫu nhiên nhỏ; đặt trước: một phần tư đúng / ngay trước ranh giới 8, 31, 91, 181 ngày, còn lại
chọn đều một trong năm khoảng (−3…7, 8…30, 31…90, 91…180, 181…400 ngày) để ca được chấm không dồn về ô cuối; nền giả (`stub`) chủ yếu `APPROVED`
với mức trong bộ mức tròn hoặc lẻ tới 4 chữ số, một phần `REJECTED` / `NEED_APPROVAL`; một phần khách vãng lai, không lịch sử, tiền tệ khác bảng;
tổng tiền VND nguyên / EUR 2 chữ số.
"""
from __future__ import annotations

import random
from decimal import Decimal
from typing import Any

from evidence import risk_table as rt
from evidence import risk_vectors as rv

SAMPLE_SEED = 20261214
SAMPLE_COUNT = 500
SAMPLE_TABLES = (("smashcourt-v1", "VND"), ("hotel-v1", "EUR"))
KINDS = ("small", "small", "large", "huge", "k-zero", "k-equals-n", "near-plo", "near-phi")
ROUND_RATES = ("0", "0.2", "0.3", "0.4", "0.5", "1")
TIERS = ("STANDARD", "SILVER", "GOLD", "PLATINUM", "DIAMOND")


def _counts(rng: random.Random, kind: str, cell_p: Decimal, params: rt.MappingParams) -> tuple[int, int]:
    """(n, k) theo kiểu mẫu; p̂ sát PLo / PHi: k = làm tròn của mục tiêu·(n + MCustomer) − MCustomer·p̂_ô, lệch thêm −1…1."""
    if kind == "small":
        n = rng.randint(0, 12)
        return n, rng.randint(0, n)
    if kind == "large":
        n = rng.randint(13, 100_000)
        return n, rng.randint(0, n)
    if kind == "huge":
        n = rng.randint(1_000_000_000, rv.INT_MAX)
        return n, rng.choice((1, rng.randint(0, n), n))
    if kind == "k-zero":
        return rng.randint(0, 500), 0
    if kind == "k-equals-n":
        n = rng.choice((1, 2, rng.randint(3, 2000)))
        return n, n
    target = params.p_lo if kind == "near-plo" else params.p_hi
    n = rng.randint(1, 3000)
    k = int((target * (n + params.m_customer) - params.m_customer * cell_p).to_integral_value()) + rng.randint(-1, 1)
    return n, min(max(k, 0), n)


def _split(rng: random.Random, total: int, names: list[str], into: dict[str, int]) -> None:
    """Chia `total` ngẫu nhiên vào các bộ đếm `names` (mỗi phần ≤ int.MaxValue)."""
    remaining = total
    for index, name in enumerate(names):
        last = index == len(names) - 1
        low = max(0, remaining - rv.INT_MAX * (len(names) - index - 1))
        share = remaining if last else rng.randint(low, min(remaining, rv.INT_MAX))
        into[name] += share
        remaining -= share


def _history(rng: random.Random, table: rt.RiskTable, n: int, k: int) -> dict[str, int]:
    hist = rv.history()
    _split(rng, k, list(table.loss_counters), hist)
    _split(rng, n - k, [name for name in table.exposure_counters if name not in table.loss_counters], hist)
    for name in rt.COUNTERS:
        if name not in table.exposure_counters:
            hist[name] = rng.randint(0, 6)
    return hist


LEAD_RANGES = ((-3, 8), (8, 31), (31, 91), (91, 181), (181, 401))  # ngày, [đầu, cuối)


def _lead(rng: random.Random) -> int:
    if rng.random() < 0.25:
        return rng.choice((8, 31, 91, 181)) * rv.DAY - rng.randint(0, 1)
    low, high = rng.choice(LEAD_RANGES)
    return rng.randint(low * rv.DAY, high * rv.DAY - 1)


def sampled_inputs(seed: int = SAMPLE_SEED, count: int = SAMPLE_COUNT) -> list[dict[str, Any]]:
    params, tables, _ = rv.load_config()
    rng = random.Random(seed)
    cases = []
    for index in range(count):
        table_id, currency = SAMPLE_TABLES[index % len(SAMPLE_TABLES)]
        table, kind, lead = tables[table_id], rng.choice(KINDS), _lead(rng)
        n, k = _counts(rng, kind, rt.cell_probability(table, params, lead / rv.DAY), params)
        hist = None if rng.random() < 0.03 else _history(rng, table, n, k)
        status = rng.choices(("APPROVED", "REJECTED", "NEED_APPROVAL"), (90, 5, 5))[0]
        rate = (rng.choice(ROUND_RATES) if rng.random() < 0.5 else str(Decimal(rng.randint(0, 10_000)) / 10_000)) if status == "APPROVED" else None
        if rng.random() < 0.04:
            currency = "EUR" if currency == "VND" else "VND"
        total = str(rng.randint(0, 5_000_000)) if currency == "VND" else str(Decimal(rng.randint(0, 500_000)) / 100)
        cases.append(rv.case(f"sample-{index:03d}", f"sample-{kind}", hist, table=table_id, tier=rng.choice(TIERS), guest=rng.random() < 0.05,
                             lead=lead, total=total, currency=currency, base=("stub", status, rate)))
    return cases


EVENT_SEED = 20261216
EVENT_COUNT = 200
EVENT_HALF_LIVES = (1, 30, 90, 365, 730, 36_500, 2_147_483_647)


def _event_ages(rng: random.Random, half_life: int) -> int:
    """Tuổi (phút) một sự kiện: phần lớn đều trong 1 phút…1.500 ngày, một phần đúng biên (1 phút, đúng 1 / 2 nửa đời, 64 nửa đời, 100 năm)."""
    if rng.random() < 0.15:
        # Mọi biên chặn ở 100 năm: nửa đời rất lớn (int.MaxValue ngày) không được đẩy ngày sự kiện ra ngoài miền DateTimeOffset.
        edges = (half_life, 2 * half_life, 64 * half_life, 36_500)
        return rng.choice((1, *(min(days, 36_500) * rv.DAY for days in edges)))
    return rng.randint(1, 1500 * rv.DAY)


def sampled_event_inputs(seed: int = EVENT_SEED, count: int = EVENT_COUNT) -> list[dict[str, Any]]:
    """T26: mẫu có sự kiện có ngày (`sample-ev-NNN`, seed riêng nên 500 mẫu cũ giữ nguyên): bộ đếm nhỏ, mọi sự kiện của khách có tuổi ngẫu nhiên,
    giữ tối đa 20 mới nhất (đôi khi ít hơn); 30 % đè nửa đời; chủ yếu `smashcourt-v1`, một phần `hotel-v1`."""
    rng = random.Random(seed)
    cases = []
    for index in range(count):
        table_id, currency = SAMPLE_TABLES[0] if rng.random() < 0.8 else SAMPLE_TABLES[1]
        half_life = rng.choice(EVENT_HALF_LIVES) if rng.random() < 0.3 else None
        hist = rv.history(rng.randint(0, 30), rng.randint(0, 3), rng.randint(0, 4), rng.randint(0, 4), rng.randint(0, 6))
        if rng.random() < 0.9 and hist["NoShow"] + hist["LateCancelled"] + hist["Cancelled"] == 0:
            hist["NoShow" if table_id == "smashcourt-v1" else "Cancelled"] = 1
        timeline = [(kind, _event_ages(rng, half_life or 180)) for kind, name in rt.EVENT_COUNTERS.items() for _ in range(hist[name])]
        timeline.sort(key=lambda pair: pair[1])
        keep = min(len(timeline), 20)
        keep = rng.randint(1, keep) if keep and rng.random() < 0.2 else keep
        if not keep:
            timeline, keep = [("COMPLETED", 60 * rv.DAY)], 1
            hist["Completed"] = max(hist["Completed"], 1)
        rate = rng.choice(ROUND_RATES) if rng.random() < 0.5 else str(Decimal(rng.randint(0, 10_000)) / 10_000)
        total = str(rng.randint(0, 5_000_000)) if currency == "VND" else str(Decimal(rng.randint(0, 500_000)) / 100)
        item = rv.case(f"sample-ev-{index:03d}", "sample-events", hist, table=table_id, tier=rng.choice(TIERS), lead=_lead(rng), total=total,
                       currency=currency, base=("stub", "APPROVED", rate))
        item["customer"]["events"] = [{"type": kind, "ageMinutes": age} for kind, age in timeline[:keep]]
        if half_life is not None:
            item["halfLifeDays"] = half_life
        cases.append(item)
    return cases


def build_sampled(seed: int = SAMPLE_SEED, count: int = SAMPLE_COUNT) -> dict[str, Any]:
    _, _, thresholds = rv.load_config()
    return {
        "_comment": f"Sinh bằng tools/evidence/risk_vector_samples.py (seed {seed}, {count} mẫu) từ appsettings.json; không sửa tay. Chạy lại (từ tools/): python -m evidence.risk_vectors",
        "seed": seed,
        "requestedAt": rv.REQUESTED_AT,
        "thresholds": thresholds,
        "eventSeed": EVENT_SEED,
        "cases": rv.with_expectations(sampled_inputs(seed, count) + sampled_event_inputs()),
    }
