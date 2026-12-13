"""Vector kỳ vọng của strategy `RiskAdjusted` cho test C# (Epic 6D-C, task T09; T10 mở rộng cùng file): UT-18 đọc file này thay vì viết số tay.

Tham số ánh xạ, bảng `smashcourt-v1` / `hotel-v1` và hai ngưỡng của Default đọc từ `src/TADSS.Runtime.Api/appsettings.json` (cấu hình thật của
runtime); hai bảng tổng hợp `boundary-v1` (p̂_gốc = 0,2 cho p̂ khách đúng bằng PLo / PHi) và `rounding-v1` (p̂_gốc = 0,125 cho r_risk rơi đúng điểm
giữa ở chữ số thứ 5) chỉ có trong file vector. Mỗi ca: khách (bộ đếm, hạng), đơn (phút đặt trước tính từ `requestedAt`, tổng tiền, tiền tệ), quyết định
nền (nguồn `default` = Default theo appsettings, `default-deploy` = Default bật giảm cọc giờ thấp điểm như bản deploy, `stub` = nền giả trả đúng
trạng thái / mức này) và kỳ vọng do `risk_table.score` tính, đi đúng các bước của strategy: nền không `APPROVED` ⇒ giữ nguyên; vãng lai / không lịch
sử / k = 0 ⇒ giữ nguyên (`path = base`); tiền tệ đơn khác bảng ⇒ giữ nguyên kèm dòng bỏ qua (`currency-skip`); còn lại chấm (`scored`) kèm số
"còn bao nhiêu lần" X = ngưỡng không đến − số lần không đến, Y = max(ngưỡng hết hạn, hoàn tất + 1) − số lần hết hạn (chỉ khi > 0) và cờ
`completionsUnreachable` (bị nâng, nền < RLo: đến chơi thêm bao nhiêu lần cũng không về nền, Z = null; strategy viết câu riêng thay "hơn 50 lần").

**Ca chỉnh tay theo tham số, sinh lại KHÔNG tự sửa được** (pytest khóa tính chất nên sẽ đỏ đúng chỗ khi tham số đổi; khi đó chỉnh bộ đếm trong
`case_inputs()`): `p-at-plo` / `p-at-phi` (bộ đếm chọn để p̂ khách đúng bằng PLo = 0,1 / PHi = 0,4 với `MCustomer` = 5 trên `boundary-v1`; các ca
`p-below-*` / `p-above-*` cạnh đó), `rounding-midpoint` (r_risk = 0,40625 nhờ RLo/RHi/PLo/PHi/`MCustomer` hiện tại và p̂_gốc 0,125 của `rounding-v1`).
Ca `z-*` tìm bằng vòng lặp trên bảng `smashcourt-v1` hiện tại nên tự đi theo khi bảng hay tham số đổi.

File vector: `RiskAdjustedVectors.json` (ca có tên ở trên, T26 thêm ca thời gian của `risk_vector_time.py`), `RiskAdjustedSampledVectors.json` (mẫu
có seed; `risk_vector_samples.py`), `RiskEventWeightVectors.json` (trọng số suy giảm, T26) và `RiskAdjustedReplayVectors.json` (đơn thật đã ẩn danh,
làm thô; `risk_vector_replay.py`). Chạy (từ `tools/`): `python -m evidence.risk_vectors` ghi lại ba file đầu; `--refresh-replay` tính lại kỳ vọng file
đơn thật từ đầu vào đã có (không cần CSV); `--replay-csv ../data/private/smashcourt_bookings.csv` dựng lại nó từ CSV (chỉ ghi khi `replay_problems`
sạch); `--check` chỉ so, lệch hay thiếu thì thoát 1. Không sửa file JSON bằng tay.
"""
from __future__ import annotations

import argparse
import json
import sys
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path
from typing import Any

from evidence import risk_table as rt
from evidence import risk_vector_time as rtime

REPO = Path(__file__).resolve().parents[2]
APPSETTINGS = REPO / "src" / "TADSS.Runtime.Api" / "appsettings.json"
TEST_DATA = REPO / "tests" / "TADSS.UnitTests" / "TestData"
OUTPUT = TEST_DATA / "RiskAdjustedVectors.json"
SAMPLED_OUTPUT = TEST_DATA / "RiskAdjustedSampledVectors.json"
REPLAY_OUTPUT = TEST_DATA / "RiskAdjustedReplayVectors.json"
WEIGHT_OUTPUT = TEST_DATA / "RiskEventWeightVectors.json"  # T26: trọng số suy giảm Python ↔ C#
REQUESTED_AT = "2026-11-18T09:15:00+07:00"  # = DomainTestData.CreateReservation
PEAK = 3405  # thứ Sáu 20/11/2026 18:00 (+07), giờ cao điểm của lịch chuẩn
OFF_PEAK = 2925  # thứ Sáu 20/11/2026 10:00 (+07), giờ thấp điểm
DAY = 1440
SMASH_COUNTERS = (("NoShow", "LateCancelled"), ("Completed", "NoShow", "Cancelled", "LateCancelled"))
SYNTHETIC = {
    "boundary-v1": rt.RiskTable("VND", *SMASH_COUNTERS, rt.Cell(5, 1), tuple(rt.Cell(0, 0) for _ in rt.LEAD_CELLS)),
    "rounding-v1": rt.RiskTable("VND", *SMASH_COUNTERS, rt.Cell(8, 1), tuple(rt.Cell(0, 0) for _ in rt.LEAD_CELLS)),
}
INT_MAX = 2_147_483_647
EXPECTED_KEYS = ("status", "rate", "path", "raised", "customerP", "riskRate", "leadCell", "adverseTotal", "settledTotal", "completionsToBase",
                 "completionsUnreachable", "adverseCount", "settledCount", "depositAmount", "noShowRemaining", "paymentExpiryRemaining")


def load_config(path: Path = APPSETTINGS) -> tuple[rt.MappingParams, dict[str, rt.RiskTable], dict[str, int]]:
    strategies = json.loads(path.read_text(encoding="utf-8"))["Tadss"]["Strategies"]
    section = strategies["RiskAdjusted"]
    params = rt.MappingParams(*(Decimal(str(section[key])) for key in ("PLo", "PHi", "RLo", "RHi", "M", "MCustomer")))
    tables = {
        table_id: rt.RiskTable(
            doc["Currency"], tuple(doc["LossCounters"]), tuple(doc["ExposureCounters"]), rt.Cell(doc["Root"]["N"], doc["Root"]["K"]),
            tuple(rt.Cell(doc["LeadTimeCells"][name]["N"], doc["LeadTimeCells"][name]["K"]) for name, _ in rt.LEAD_CELLS))
        for table_id, doc in section["Tables"].items()
    }
    default = strategies["Default"]
    thresholds = {"NoShowReviewThreshold": int(default.get("NoShowReviewThreshold", 2)),
                  "PaymentExpiryRejectThreshold": int(default.get("PaymentExpiryRejectThreshold", 5))}
    return params, tables, thresholds


def history(completed: int = 0, no_show: int = 0, cancelled: int = 0, late: int = 0, expired: int = 0) -> dict[str, int]:
    return {"Completed": completed, "NoShow": no_show, "Cancelled": cancelled, "LateCancelled": late, "PaymentExpired": expired}


def case(case_id: str, group: str, hist: dict[str, int] | None, *, persona: str | None = None, table: str = "smashcourt-v1", tier: str = "STANDARD",
         guest: bool = False, lead: int = PEAK, total: str = "228000", currency: str = "VND", base: tuple[str, str, str | None] = ("default", "APPROVED", "0.5")) -> dict[str, Any]:
    source, status, rate = base
    return {"id": case_id, "persona": persona, "group": group, "table": table,
            "customer": {"guest": guest, "tier": tier, "history": hist},
            "reservation": {"leadMinutes": lead, "totalPrice": total, "currency": currency},
            "base": {"source": source, "status": status, "rate": rate}}


def case_inputs() -> list[dict[str, Any]]:
    """Đầu vào các ca (không có số kỳ vọng). Mức nền ghi ở đây là đầu vào; test C# kiểm Default thật cho đúng mức đó (nguồn `default*`)."""
    gold, rejected = ("default", "APPROVED", "0.3"), ("default", "REJECTED", None)
    need_approval = ("default", "NEED_APPROVAL", None)
    cases = [
        case("P0", "persona", history(), persona="P0"),
        case("P1", "persona", history(no_show=1), persona="P1"),
        case("P2", "persona", history(completed=30, no_show=1), persona="P2"),
        case("P3-peak", "persona", history(completed=6, late=4), persona="P3"),
        case("P3-off-peak", "persona", history(completed=6, late=4), persona="P3", lead=OFF_PEAK, base=("default-deploy", "APPROVED", "0.3")),
        case("P4", "persona", history(completed=3, expired=4), persona="P4"),
        case("P4-fifth-expiry", "persona", history(completed=3, expired=5), persona="P4", base=rejected),
        case("P5", "persona", history(completed=5, no_show=1), persona="P5", tier="GOLD", base=gold),
        case("P6", "persona", history(completed=2, cancelled=3), persona="P6"),
        *(case(f"P7-c{c}", "persona", history(completed=c, no_show=1), persona="P7") for c in range(6)),
        case("P8", "persona", history(no_show=2), persona="P8", base=need_approval),
        # P9 / P9b: lần không đến là sự kiện có ngày (T26) cách 400 / 1.000 ngày (= CustomerPersonas.P9NoShowAgeDays / P9bNoShowAgeDays)
        rtime.with_events(case("P9", "persona", history(no_show=1), persona="P9"), rtime.events(("NO_SHOW", 400 * DAY))),
        rtime.with_events(case("P9b", "persona", history(no_show=1), persona="P9"), rtime.events(("NO_SHOW", 1000 * DAY))),
        case("P10", "persona", history(no_show=1), persona="P10", total="2000000", base=("default", "NEED_APPROVAL", None)),
        case("P10-below-high-value", "persona", history(no_show=1), persona="P10", total="1999999"),
        # Ma trận nền (nền giả) và khách
        case("stub-rejected", "matrix", history(no_show=1), base=("stub", "REJECTED", None)),
        case("stub-need-approval", "matrix", history(no_show=1), base=("stub", "NEED_APPROVAL", None)),
        case("stub-base-0", "matrix", history(no_show=1), base=("stub", "APPROVED", "0")),
        case("stub-base-1", "matrix", history(no_show=1), base=("stub", "APPROVED", "1")),
        case("guest-no-show", "matrix", history(no_show=1), guest=True),
        case("member-no-history", "matrix", None),
        case("late-cancel-1", "matrix", history(late=1)),
        case("huge-counters", "matrix", history(completed=INT_MAX, late=INT_MAX)),
        case("rhi-1001", "matrix", history(late=1001)),
        case("currency-mismatch", "matrix", history(no_show=1), total="228", currency="EUR"),
        # Dòng "còn bao nhiêu lần": ngưỡng − 1 và ngưỡng (nền giả vì Default đã chặn ở ngưỡng)
        case("remaining-expiry-1", "remaining", history(no_show=1, expired=4)),
        case("remaining-expiry-completed", "remaining", history(completed=5, no_show=1, expired=5)),
        case("remaining-no-show-0", "remaining", history(no_show=2), base=("stub", "APPROVED", "0.5")),
        case("remaining-expiry-0", "remaining", history(no_show=1, expired=5), base=("stub", "APPROVED", "0.5")),
        case("remaining-over-threshold", "remaining", history(no_show=3, expired=7), base=("stub", "APPROVED", "0.5")),
        # p̂ đúng bằng / dưới / trên PLo và PHi (bảng boundary-v1, nền giả 0 %)
        *(case(f"p-{name}", "boundary", history(**counters), table="boundary-v1", base=("stub", "APPROVED", "0")) for name, counters in (
            ("at-plo", {"completed": 14, "no_show": 1}), ("below-plo", {"completed": 15, "no_show": 1}), ("above-plo", {"completed": 13, "no_show": 1}),
            ("at-phi", {"completed": 2, "no_show": 1, "late": 2}), ("below-phi", {"completed": 3, "no_show": 1, "late": 2}),
            ("above-phi", {"completed": 1, "no_show": 1, "late": 3}))),
        # Làm tròn nửa lên ở chữ số thứ 5: r_risk = 0,40625 ⇒ 0,4063 (làm tròn kiểu ngân hàng sẽ ra 0,4062)
        case("rounding-midpoint", "rounding", history(completed=2, no_show=1), table="rounding-v1", tier="GOLD", base=gold),
    ]
    # Ranh giới ngày đặt trước (bảng hotel-v1 có bốn ô khác nhau; EUR, 2 chữ số thập phân), cả đơn gửi sau giờ chơi
    for minutes in (-60, 7 * DAY, 8 * DAY - 1, 8 * DAY, 31 * DAY - 1, 31 * DAY, 91 * DAY - 1, 91 * DAY, 181 * DAY - 1, 181 * DAY, 400 * DAY):
        cases.append(case(f"lead-{minutes}", "lead", history(completed=2, cancelled=1), table="hotel-v1", tier="GOLD", lead=minutes,
                          total="1234.57", currency="EUR", base=gold))
    return cases


def z_search_cases(params: rt.MappingParams, table: rt.RiskTable) -> list[dict[str, Any]]:
    """Hai ca Z tìm bằng vòng lặp tất định trên `smashcourt-v1` (khách chỉ có hủy muộn, đặt giờ cao điểm): Z đúng bằng mức chặn 50 (nền 50 %), và Z
    ở biên làm tròn (nền GOLD 30 %): sau Z lần chơi đủ r_risk vẫn > nền nhưng làm tròn 4 chữ số ra đúng nền, nên Z nhỏ hơn Z tính không làm tròn."""
    cell_p = rt.cell_probability(table, params, PEAK / DAY)
    cases = []
    cap = next((k, c) for k in range(1, 100) for c in range(200) if rt.completions_to_base(cell_p, params, Decimal("0.5"), k + c, k) == rt.Z_CAP)
    cases.append(case("z-cap-50", "z", history(completed=cap[1], late=cap[0])))
    # `-settled`: cùng khách sau đủ Z = 3 lần chơi: r_risk chưa làm tròn vẫn > nền nhưng làm tròn ra đúng nền ⇒ KHÔNG nâng (mã lý do của nền)
    gold = Decimal("0.3")
    for k in range(1, 5000):
        n = next(n for n in range(k, 100 * k + 1000) if rt.final_rate(gold, rt.risk_rate(rt.customer_probability(cell_p, params, n, k), params)) <= gold)
        if rt.risk_rate(rt.customer_probability(cell_p, params, n, k), params) > gold:
            for case_id, completed in (("z-rounding-edge", n - 3 - k), ("z-rounding-edge-settled", n - k)):
                cases.append(case(case_id, "z", history(completed=completed, late=k), tier="GOLD", base=("default", "APPROVED", "0.3")))
            break
    return cases


def round_to(value: Decimal, decimals: int) -> Decimal:
    return value.quantize(Decimal(1).scaleb(-decimals), rounding=ROUND_HALF_UP)


def expected(item: dict[str, Any], params: rt.MappingParams, tables: dict[str, rt.RiskTable], thresholds: dict[str, int], half_life: int = 180) -> dict[str, Any]:
    base, customer, reservation = item["base"], item["customer"], item["reservation"]
    result: dict[str, Any] = dict.fromkeys(EXPECTED_KEYS)
    result.update(status=base["status"], rate=base["rate"], path="base", raised=False, completionsUnreachable=False)
    if base["status"] != "APPROVED":
        return result
    table, hist = tables[item["table"]], customer["history"]
    n, k = rt.customer_counts(table, hist) if hist is not None else (Decimal(0), Decimal(0))
    if not customer["guest"] and hist is not None and k > 0:
        if reservation["currency"] != table.currency:
            result["path"] = "currency-skip"
        else:
            weighted, decay = rtime.decay_expectation(table, hist, customer.get("events"), item.get("halfLifeDays", half_life))  # T26
            scored = rt.score(table, params, base["rate"], n, weighted, reservation["leadMinutes"] / DAY)
            no_show_left = thresholds["NoShowReviewThreshold"] - hist["NoShow"]
            reject_at = max(thresholds["PaymentExpiryRejectThreshold"], hist["Completed"] + 1)
            expiry_left = reject_at - hist["PaymentExpired"]
            result.update(path="scored", rate=str(scored.rate), raised=scored.raised, customerP=str(round_to(scored.customer_p, 4)),
                          riskRate=str(rt.round_rate(scored.r_risk)), leadCell=rt.LEAD_CELLS[rt.lead_cell_index(reservation["leadMinutes"] / DAY)][0],
                          adverseTotal=int(k), settledTotal=int(n),  # số trong dòng lý do đầu (không chặn)
                          completionsToBase=scored.completions_to_base if scored.raised else 0,
                          completionsUnreachable=scored.raised and scored.completions_to_base is None and Decimal(base["rate"]) < params.r_lo,
                          adverseCount=min(int(k), INT_MAX), settledCount=min(int(n), INT_MAX),  # riskAssessment chặn ở int.MaxValue
                          noShowRemaining=no_show_left if no_show_left > 0 else None,
                          paymentExpiryRemaining=expiry_left if thresholds["PaymentExpiryRejectThreshold"] > 0 and expiry_left > 0 else None)
            result.update({"decay": decay} if decay is not None else {})  # T26: chỉ ca có sự kiện có ngày
    rate = Decimal(result["rate"])
    result["depositAmount"] = str(round_to(Decimal(reservation["totalPrice"]) * rate, 0 if reservation["currency"] == "VND" else 2))
    return result


def build(path: Path = APPSETTINGS) -> dict[str, Any]:
    params, tables, thresholds = load_config(path)
    cases = with_expectations(case_inputs() + z_search_cases(params, tables["smashcourt-v1"]) + rtime.time_case_inputs(), path)
    return {
        "_comment": "Sinh bằng tools/evidence/risk_vectors.py từ src/TADSS.Runtime.Api/appsettings.json; không sửa tay. Chạy lại (từ tools/): python -m evidence.risk_vectors",
        "requestedAt": REQUESTED_AT,
        "thresholds": thresholds,
        "syntheticTables": {table_id: rt.table_document(table) for table_id, table in SYNTHETIC.items()},
        "cases": cases,
    }


def render(document: dict[str, Any]) -> str:
    """JSON thụt lề, mỗi ca một dòng (diff theo ca dễ đọc)."""
    head = {key: value for key, value in document.items() if key != "cases"}
    text = json.dumps(head, ensure_ascii=False, indent=2)[:-2]
    rows = ",\n".join("    " + json.dumps(item, ensure_ascii=False) for item in document["cases"])
    return f'{text},\n  "cases": [\n{rows}\n  ]\n}}\n'


def with_expectations(inputs: list[dict[str, Any]], path: Path = APPSETTINGS) -> list[dict[str, Any]]:
    """Gắn `expected` cho từng đầu vào (bảng thật của appsettings + bảng tổng hợp)."""
    params, tables, thresholds = load_config(path)
    tables = {**tables, **SYNTHETIC}
    half_life = rtime.half_life_days(path)
    return [{**item, "expected": expected(item, params, tables, thresholds, half_life)} for item in inputs]


def _write_or_check(path: Path, text: str, check: bool) -> bool:
    if not check:
        path.write_text(text, encoding="utf-8", newline="\n")
        print(f"Đã ghi {path} ({len(json.loads(text)['cases'])} ca)")
        return True
    ok = path.exists() and path.read_text(encoding="utf-8") == text
    print(f"{path}: khớp" if ok else f"{path} lệch với vector sinh lại; chạy: python -m evidence.risk_vectors", file=sys.stdout if ok else sys.stderr)
    return ok


def main(argv: list[str] | None = None) -> int:
    from evidence import risk_vector_replay as real, risk_vector_samples as samples  # hai module này dùng `case` / `expected` ở đây

    parser = argparse.ArgumentParser(description="Sinh vector kỳ vọng của RiskAdjusted cho test C#.")
    parser.add_argument("--check", action="store_true", help="chỉ so với file đang có; lệch hoặc thiếu thì thoát 1")
    parser.add_argument("--out", type=Path, default=OUTPUT)
    parser.add_argument("--sampled-out", type=Path, default=SAMPLED_OUTPUT)
    parser.add_argument("--replay-out", type=Path, default=REPLAY_OUTPUT)
    source = parser.add_mutually_exclusive_group()
    source.add_argument("--replay-csv", type=Path, help="CSV xuất từ DB (export_smashcourt_bookings.sql): dựng lại file vector đơn thật")
    source.add_argument("--refresh-replay", action="store_true", help="tính lại kỳ vọng của file đơn thật từ đầu vào đã có trong file (không cần CSV)")
    args = parser.parse_args(argv)
    for stream in (sys.stdout, sys.stderr):  # console Windows mặc định cp1252 không in được tiếng Việt
        getattr(stream, "reconfigure", lambda **_: None)(encoding="utf-8")
    ok = _write_or_check(args.out, render(build()), args.check)
    ok = _write_or_check(args.sampled_out, render(samples.build_sampled()), args.check) and ok
    ok = _write_or_check(WEIGHT_OUTPUT, render(rtime.weight_vectors()), args.check) and ok
    if args.check or args.replay_csv is not None or args.refresh_replay:
        ok = real.sync(args.replay_out, csv_path=args.replay_csv, refresh=args.refresh_replay, check=args.check) and ok
    return 0 if ok else 1


if __name__ == "__main__":
    raise SystemExit(main())
