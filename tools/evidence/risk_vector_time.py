"""Phần thời gian của vector `RiskAdjusted` (Epic 6D-C, task T26; plan Mục 3.2 ý 4, Mục 6.1 P9, Mục 6.2 UT-18 "Phần thời gian").

Sự kiện của một ca nằm ở `customer.events` (chỉ khi ca có sự kiện, ca cũ giữ nguyên từng byte): `[{"type": "NO_SHOW", "ageMinutes": 576000}, ...]`,
mới nhất trước; tuổi là **số phút trước `requestedAt`** (tương đối, không có ngày tuyệt đối — giữ ẩn danh). Test C# dựng `occurredAt = requestedAt −
ageMinutes`. Ca có thể đè nửa đời bằng khóa `halfLifeDays` (mặc định `HalfLifeDays` của appsettings).

`decay_expectation` tính `k` có trọng số bằng `risk_table.weighted_adverse` (thuật toán số nguyên dùng chung với C# `RiskEventWeight`) và phần kỳ
vọng `decay` cho dòng lý do thời gian: `weightedAdverse` (4 chữ số), `lastAdverse` (loại + tuổi của thiệt hại mới nhất trong danh sách, hoặc null khi
mọi thiệt hại nằm ngoài danh sách), `completedSince` (số `COMPLETED` mới hơn thiệt hại đó; ngoài danh sách: mọi `COMPLETED` trong danh sách — "ít nhất"),
`oldestAgeMinutes` (tuổi sự kiện cũ nhất).
"""
from __future__ import annotations

import json
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path
from typing import Any

from evidence import risk_table as rt

TICKS_PER_MINUTE = 600_000_000
DAY = 1440
EVENT_TYPES = tuple(rt.EVENT_COUNTERS)


def half_life_days(appsettings: Path) -> int:
    return int(json.loads(appsettings.read_text(encoding="utf-8"))["Tadss"]["Strategies"]["RiskAdjusted"]["HalfLifeDays"])


def events(*pairs: tuple[str, int]) -> list[dict[str, Any]]:
    """Danh sách sự kiện từ cặp (loại, tuổi phút), sắp mới nhất trước (tuổi tăng dần, ổn định khi trùng tuổi)."""
    return [{"type": kind, "ageMinutes": age} for kind, age in sorted(pairs, key=lambda pair: pair[1])]


def decay_expectation(table: rt.RiskTable, hist: dict[str, int], items: list[dict[str, Any]] | None, half_life: int) -> tuple[Decimal, dict[str, Any] | None]:
    """(k có trọng số, phần kỳ vọng `decay` hoặc None khi ca không có sự kiện)."""
    pairs = [(item["type"], item["ageMinutes"] * TICKS_PER_MINUTE) for item in items or []]
    weighted = rt.weighted_adverse(table, hist, pairs, half_life)
    if not pairs:
        return weighted, None
    loss = [index for index, item in enumerate(items or []) if rt.EVENT_COUNTERS[item["type"]] in table.loss_counters]
    newest = loss[0] if loss else None
    listed = items or []
    completed = sum(1 for item in (listed[:newest] if newest is not None else listed) if item["type"] == "COMPLETED")
    return weighted, {
        "weightedAdverse": str(weighted.quantize(Decimal("0.0001"), rounding=ROUND_HALF_UP)),
        "lastAdverse": None if newest is None else {"type": listed[newest]["type"], "ageMinutes": listed[newest]["ageMinutes"]},
        "completedSince": completed,
        "oldestAgeMinutes": listed[-1]["ageMinutes"],
    }


def time_case_inputs() -> list[dict[str, Any]]:
    """Ca thời gian có tên (UT-18 "Phần thời gian (T26)"; P9 / P9b nằm ở chân dung của `risk_vectors`): 3 ngày so với 2 năm, sát `requestedAt`,
    đúng một nửa đời, rất cũ, hỗn hợp loại, 20 `COMPLETED` gần đây với thiệt hại ngoài danh sách, danh sách thiếu một phần thiệt hại, danh sách
    chỉ có sự kiện không phải thiệt hại (thiệt hại nằm ngoài), nhiều mức nền, nửa đời rất lớn / rất nhỏ, danh sách đầy bị đẩy (giới hạn đã biết)."""
    from evidence import risk_vectors as rv  # tránh import vòng: risk_vectors dùng module này khi tính kỳ vọng

    no_show = rv.history(no_show=1)
    gold, stub0 = ("default", "APPROVED", "0.3"), ("stub", "APPROVED", "0")
    cases = [
        with_events(rv.case("time-no-show-3d", "time", no_show), events(("NO_SHOW", 3 * DAY))),
        with_events(rv.case("time-no-show-730d", "time", no_show), events(("NO_SHOW", 730 * DAY))),
        with_events(rv.case("time-no-show-1-minute", "time", no_show), events(("NO_SHOW", 1))),
        with_events(rv.case("time-no-show-half-life", "time", no_show), events(("NO_SHOW", 180 * DAY))),
        with_events(rv.case("time-no-show-100-years", "time", no_show), events(("NO_SHOW", 36_500 * DAY))),
        with_events(rv.case("time-gold-400d", "time", rv.history(completed=2, no_show=1), tier="GOLD", base=gold), events(("NO_SHOW", 400 * DAY), ("COMPLETED", 30 * DAY), ("COMPLETED", 500 * DAY))),
        with_events(rv.case("time-base-0-400d", "time", no_show, base=stub0), events(("NO_SHOW", 400 * DAY))),
        with_events(rv.case("time-mixed", "time", rv.history(completed=4, no_show=1, cancelled=1, late=2, expired=1)),
              events(("COMPLETED", 2 * DAY), ("LATE_CANCELLED", 10 * DAY), ("COMPLETED", 40 * DAY), ("NO_SHOW", 90 * DAY), ("CANCELLED", 120 * DAY),
                     ("LATE_CANCELLED", 200 * DAY), ("PAYMENT_EXPIRED", 260 * DAY), ("COMPLETED", 300 * DAY), ("COMPLETED", 420 * DAY))),
        with_events(rv.case("time-20-completed-no-show-outside", "time", rv.history(completed=25, no_show=1)),
              events(*(("COMPLETED", (index + 1) * 7 * DAY) for index in range(20)))),
        with_events(rv.case("time-partial-list", "time", rv.history(completed=3, no_show=1, late=2)),
              events(("COMPLETED", 5 * DAY), ("LATE_CANCELLED", 20 * DAY), ("COMPLETED", 60 * DAY))),
        with_events(rv.case("time-only-non-loss-events", "time", rv.history(completed=3, no_show=1, cancelled=1, expired=1)),
              events(("COMPLETED", 3 * DAY), ("CANCELLED", 9 * DAY), ("PAYMENT_EXPIRED", 15 * DAY))),
        with_events(rv.case("time-same-instant", "time", rv.history(completed=1, no_show=1)), events(("NO_SHOW", 50 * DAY), ("COMPLETED", 50 * DAY))),
        with_events(rv.case("time-half-life-max", "time", no_show), events(("NO_SHOW", 3 * DAY)), 2_147_483_647),
        with_events(rv.case("time-half-life-1", "time", no_show), events(("NO_SHOW", 3 * DAY)), 1),
        with_events(rv.case("time-hotel-cancelled", "time", rv.history(completed=2, cancelled=1), table="hotel-v1", tier="GOLD", lead=40 * DAY,
                      total="1234.57", currency="EUR", base=gold), events(("CANCELLED", 365 * DAY), ("COMPLETED", 700 * DAY))),
        # Giới hạn đã biết của quy tắc "ngoài danh sách lấy trọng số cũ nhất" (review T26 I1, plan Mục 11.3): danh sách đã đầy 20, chơi thêm một lần
        # đẩy lần hủy muộn 1.000 ngày ra ngoài ⇒ 10 lần hủy muộn lấy trọng số của sự kiện 19 ngày ⇒ cọc TĂNG (50 % ⇒ 61,09 %)
        with_events(rv.case("time-full-list-push-out-before", "time", rv.history(completed=19, late=10)),
                    events(*(("COMPLETED", day * DAY) for day in range(1, 20)), ("LATE_CANCELLED", 1000 * DAY))),
        with_events(rv.case("time-full-list-push-out-after", "time", rv.history(completed=20, late=10)),
                    events(("COMPLETED", DAY // 2), *(("COMPLETED", day * DAY) for day in range(1, 20)))),
        # Review cuối 6D-C (T26 M2): danh sách < 20 chỉ có sự kiện không phải thiệt hại, lần không đến nằm ngoài danh sách và ca vẫn bị nâng
        # (ca `time-only-non-loss-events` cùng dạng nhưng không bị nâng nên trọng số "ngoài danh sách" không đổi mức cọc ở ca đó)
        with_events(rv.case("time-non-loss-list-no-show-outside-raised", "time", rv.history(completed=1, no_show=1, cancelled=1)),
                    events(("COMPLETED", 2 * DAY), ("CANCELLED", 30 * DAY))),
    ]
    return cases


def with_events(item: dict[str, Any], items: list[dict[str, Any]], half_life: int | None = None) -> dict[str, Any]:
    item["customer"]["events"] = items
    if half_life is not None:
        item["halfLifeDays"] = half_life
    return item


WEIGHT_SEED = 20261215
WEIGHT_HALF_LIVES = (1, 30, 90, 180, 365, 730, 36_500, 2_147_483_647)
INT64_MAX = 9_223_372_036_854_775_807


def _log_uniform(span: int, u: float) -> int:
    """`floor(span ** u)` bằng Decimal (đúng cho mọi nền tảng): `span ** u` kiểu float dùng libm nên Windows và Linux lệch ulp, làm vector đổi theo máy."""
    from decimal import Decimal, localcontext

    with localcontext() as ctx:
        ctx.prec = 60
        return int((Decimal(span).ln() * Decimal(u)).exp())


def weight_vectors(seed: int = WEIGHT_SEED, count: int = 1000) -> dict[str, Any]:
    """Vector trọng số `event_weight` ↔ C# `RiskEventWeight.Of` (so từng chữ số): biên (tuổi 0, 1 tick, quanh đúng 1 / 2 / 63 / 64 nửa đời,
    `long.MaxValue`) cho mọi nửa đời mẫu, rồi `count` cặp ngẫu nhiên có seed (tuổi phân bố theo log tới 200 nửa đời, nửa đời 1…5.000 ngày)."""
    import random

    rng = random.Random(seed)
    pairs: list[tuple[int, int]] = []
    for half_life in WEIGHT_HALF_LIVES:
        period = half_life * rt.TICKS_PER_DAY
        for age in (0, 1, period - 1, period, period + 1, 2 * period, 63 * period, 64 * period - 1, 64 * period, 64 * period + 1, INT64_MAX):
            if age <= INT64_MAX:
                pairs.append((age, half_life))
    for _ in range(count):
        half_life = rng.choice(WEIGHT_HALF_LIVES) if rng.random() < 0.3 else rng.randint(1, 5000)
        span = min(200 * half_life * rt.TICKS_PER_DAY, INT64_MAX)
        pairs.append((min(_log_uniform(span, rng.random()) + rng.randint(0, 9), INT64_MAX), half_life))
    return {
        "_comment": f"Sinh bằng tools/evidence/risk_vector_time.py (seed {seed}); trọng số 0,5^(tuổi/HalfLifeDays) làm tròn 12 chữ số. Không sửa tay.",
        "seed": seed,
        "cases": [{"ageTicks": age, "halfLifeDays": half_life, "weight": format(rt.event_weight(age, half_life), "f")} for age, half_life in pairs],
    }


SENSITIVITY_HALF_LIVES = (30, 90, 180, 365, 730)
SENSITIVITY_AGES = (0, 30, 90, 180, 400, 1000)
# (mã, mô tả, bộ đếm, mức nền): chân dung plan Mục 6.1 có thiệt hại; P9 chính là P1 với lần không đến lùi về quá khứ
SENSITIVITY_PERSONAS = (
    ("P1/P9", "1 lần không đến, chưa chơi đủ lần nào (STANDARD 50 %)", {"NoShow": 1}, "0.5"),
    ("P3", "4 lần hủy muộn, 6 lần chơi đủ (STANDARD 50 %)", {"Completed": 6, "LateCancelled": 4}, "0.5"),
    ("P5", "GOLD, 1 lần không đến, 5 lần chơi đủ (nền GOLD 30 %)", {"Completed": 5, "NoShow": 1}, "0.3"),
    ("P7-c2", "1 lần không đến rồi chơi đủ 2 lần (STANDARD 50 %)", {"Completed": 2, "NoShow": 1}, "0.5"),
)


def sensitivity_markdown(appsettings: Path) -> str:
    """Bảng độ nhạy `HalfLifeDays` × tuổi thiệt hại (T26; plan Mục 3.4 ý "Đánh giá"): mức cọc cuối của từng chân dung khi MỌI lần thiệt hại cùng
    cách `requestedAt` một số ngày (lượt chơi đủ mới hơn, không ảnh hưởng `k`), đơn giờ cao điểm như vector P1. Hàng "∞" = không suy giảm (như request
    không có sự kiện). Tính bằng đúng `weighted_adverse` + `score` của vector nên trùng strategy C#; tham số / bảng đọc từ appsettings (đổi ở T11 ⇒
    chạy lại)."""
    from evidence import risk_vectors as rv

    params, tables, _ = rv.load_config(appsettings)
    table = tables["smashcourt-v1"]
    lines = [f"Tham số: `{appsettings.name}` hiện tại, bảng `smashcourt-v1`, đặt trước {rv.PEAK} phút (giờ cao điểm); ô = mức cọc cuối (%).", ""]
    for code, label, hist, base in SENSITIVITY_PERSONAS:
        n, _ = rt.customer_counts(table, hist)
        losses = [(kind, name) for kind, name in rt.EVENT_COUNTERS.items() if name in table.loss_counters]
        lines += [f"**{code}**: {label}", "", "| `HalfLifeDays` \\ tuổi (ngày) | " + " | ".join(str(age) for age in SENSITIVITY_AGES) + " |",
                  "| :--- |" + " ---: |" * len(SENSITIVITY_AGES)]
        for half_life in (*SENSITIVITY_HALF_LIVES, None):
            cells = []
            for age in SENSITIVITY_AGES:
                pairs = [(kind, age * rt.TICKS_PER_DAY) for kind, name in losses for _ in range(hist.get(name, 0))]
                k = rt.weighted_adverse(table, hist, pairs, half_life) if half_life else rt.customer_counts(table, hist)[1]
                rate = rt.score(table, params, base, n, k, rv.PEAK / DAY).rate
                cells.append(f"{Decimal(rate) * 100:.2f}".replace(".", ","))
            lines.append(f"| {half_life or '∞'} | " + " | ".join(cells) + " |")
        lines.append("")
    return "\n".join(lines)


def main(argv: list[str] | None = None) -> int:
    import argparse
    import sys

    from evidence import risk_vectors as rv

    parser = argparse.ArgumentParser(description="Bảng độ nhạy HalfLifeDays của RiskAdjusted (Markdown ra stdout).")
    parser.add_argument("--appsettings", type=Path, default=rv.APPSETTINGS)
    args = parser.parse_args(argv)
    getattr(sys.stdout, "reconfigure", lambda **_: None)(encoding="utf-8")
    print(sensitivity_markdown(args.appsettings))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
