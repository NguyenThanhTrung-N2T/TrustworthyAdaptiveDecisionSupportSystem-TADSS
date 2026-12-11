"""Bảng rủi ro `RiskAdjusted` (T05, plan 6D-C Mục 3.2, 5, 6.1): chân dung khách P1…P9 với tham số khởi điểm, ranh giới ô đặt trước, làm tròn, Z,
bộ đếm theo miền, tập học luật cũ / mới, chặn tập kiểm tra, dạng bảng xuất, tính tất định. Chỉ dữ liệu tổng hợp (CI không có file dữ liệu)."""
import json
import random
from datetime import date, timedelta
from decimal import Decimal

import pytest

from evidence import hotel_adapter
from evidence import risk_table as rt

PARAMS = rt.STARTING_PARAMS  # PLo 0,10 / PHi 0,40 / RLo 0,2 / RHi 0,8, M 20, MCustomer 5
EMPTY_CELLS = tuple(rt.Cell(0, 0) for _ in rt.LEAD_CELLS)
TABLE_028 = rt.RiskTable("VND", ("NoShow", "LateCancelled"), ("Completed", "NoShow", "Cancelled", "LateCancelled"), rt.Cell(25, 7), EMPTY_CELLS)  # p̂_gốc = 0,28
STANDARD, GOLD = Decimal("0.50"), Decimal("0.30")


def rate(n, k, base=STANDARD, lead=1):
    return rt.score(TABLE_028, PARAMS, base, n, k, lead).rate


# ---------------------------------------------------------------- chân dung khách Mục 6.1


@pytest.mark.parametrize(
    ("persona", "n", "k", "base", "expected"),
    [
        ("P1 lần đầu đã không đến", 1, 1, STANDARD, "0.8000"),
        ("P2 khách quen 30 lần, lỡ 1 lần", 31, 1, STANDARD, "0.5000"),
        ("P3 hay hủy muộn, giờ cao điểm", 10, 4, STANDARD, "0.7200"),
        ("P3 hay hủy muộn, nền 30 %", 10, 4, GOLD, "0.7200"),
        ("P5 GOLD 1 lần không đến", 6, 1, GOLD, "0.4364"),
        ("ví dụ 3.2: 1 hủy muộn, 3 hoàn tất", 4, 1, STANDARD, "0.5333"),
        ("ví dụ 3.2: 1 không đến, 10 hoàn tất", 11, 1, STANDARD, "0.5000"),
    ],
)
def test_score_personas_match_plan(persona: str, n: int, k: int, base: Decimal, expected: str) -> None:
    assert rate(n, k, base) == Decimal(expected), persona


def test_score_p1_intermediate_values() -> None:
    result = rt.score(TABLE_028, PARAMS, STANDARD, 1, 1, 0)
    assert result.cell_p == Decimal("0.28")  # ô đặt trước n = 0 ⇒ kéo hẳn về gốc
    assert result.customer_p == Decimal("0.4")
    assert result.r_risk == Decimal("0.8")
    assert result.raised is True


@pytest.mark.parametrize(("c", "expected_rate", "expected_z"), [(0, "0.8000", 4), (1, "0.6857", 3), (2, "0.6000", 2), (3, "0.5333", 1), (4, "0.5000", 0)])
def test_score_p7_reforming_customer_rate_and_z(c: int, expected_rate: str, expected_z: int) -> None:
    result = rt.score(TABLE_028, PARAMS, STANDARD, 1 + c, 1, 3)
    assert result.rate == Decimal(expected_rate)
    assert result.completions_to_base == expected_z
    assert result.raised is (expected_z > 0)
    # Z kiểm bằng cách chạy lại thật Z lần (không tin công thức)
    assert rate(1 + c + expected_z, 1) <= STANDARD
    if expected_z > 0:
        assert rate(1 + c + expected_z - 1, 1) > STANDARD


# P8 (2 lần không đến): NEED_APPROVAL do nền (Default) quyết định trước; RiskAdjusted không chấm nên không có ca trong hàm thuần.


def test_score_p9_decayed_no_show_400_days() -> None:
    weight = rt.decay_weight(400, 180)
    assert weight == pytest.approx(0.214, abs=5e-4)
    result = rt.score(TABLE_028, PARAMS, STANDARD, 1, weight, 3)
    assert result.customer_p == pytest.approx(Decimal("0.269"), abs=Decimal("0.0005"))
    assert result.rate == Decimal("0.5381")


def test_score_p9_decayed_no_show_1000_days_returns_to_base() -> None:
    assert rate(1, rt.decay_weight(1000, 180)) == Decimal("0.5000")


def test_decay_weight_halves_each_half_life_and_rejects_bad_input() -> None:
    assert rt.decay_weight(0, 180) == 1.0
    assert rt.decay_weight(180, 180) == pytest.approx(0.5)
    assert rt.decay_weight(360, 180) == pytest.approx(0.25)
    with pytest.raises(ValueError):
        rt.decay_weight(-1, 180)
    with pytest.raises(ValueError):
        rt.decay_weight(10, 0)


# ---------------------------------------------------------------- ô đặt trước, làm tròn, Z


@pytest.mark.parametrize(
    ("lead", "index"),
    [(-3, 0), (0, 0), (7, 0), (7.9, 0), (8, 1), (30, 1), (30.99, 1), (31, 2), (90, 2), (91, 3), (180, 3), (181, 3), (400, 3)],
)
def test_lead_cell_index_boundaries(lead: float, index: int) -> None:
    assert rt.lead_cell_index(lead) == index


def test_cell_probability_shrinks_cell_towards_root() -> None:
    cells = (rt.Cell(0, 0), rt.Cell(10, 5), rt.Cell(0, 0), rt.Cell(0, 0))
    table = rt.RiskTable("EUR", ("Cancelled",), ("Completed", "Cancelled"), rt.Cell(25, 7), cells)
    assert rt.cell_probability(table, PARAMS, 8) == (Decimal(5) + Decimal(20) * Decimal("0.28")) / Decimal(30)
    assert rt.cell_probability(table, PARAMS, 7) == Decimal("0.28")


def test_round_rate_half_up_to_four_decimals() -> None:
    assert rt.round_rate(Decimal("0.53335")) == Decimal("0.5334")
    assert rt.round_rate(Decimal("0.533349999")) == Decimal("0.5333")
    assert rt.round_rate(Decimal("0.8")).as_tuple().exponent == -4


def test_score_rounds_exact_midpoint_up() -> None:
    # r = 2·(k + 1,4)/(n + 5) với tham số khởi điểm; n = 3, k = 0,7334 ⇒ r = 0,53335 đúng
    assert rt.score(TABLE_028, PARAMS, STANDARD, 3, Decimal("0.7334"), 1).r_risk == Decimal("0.53335")
    assert rate(3, Decimal("0.7334")) == Decimal("0.5334")
    assert rate(3, Decimal("0.73339")) == Decimal("0.5333")


def test_completions_to_base_exact_value_below_cap() -> None:
    result = rt.score(TABLE_028, PARAMS, STANDARD, 10, 10, 1)  # p̂ = 11,4/(15 + Z) ≤ 0,25 ⇔ Z ≥ 30,6
    assert result.completions_to_base == 31
    assert rate(10 + 31, 10) <= STANDARD < rate(10 + 30, 10)


def test_completions_to_base_capped_at_fifty() -> None:
    assert rt.score(TABLE_028, PARAMS, STANDARD, 30, 30, 1).completions_to_base is None  # cần 91 lần
    assert rate(30 + rt.Z_CAP, 30) > STANDARD
    high_floor = rt.MappingParams(Decimal("0.10"), Decimal("0.40"), Decimal("0.6"), Decimal("0.8"), Decimal(20), Decimal(5))
    assert rt.score(TABLE_028, high_floor, STANDARD, 1, 0, 1).completions_to_base is None  # RLo > nền: không bao giờ về nền


def test_score_rejects_invalid_customer_and_base() -> None:
    with pytest.raises(ValueError):
        rt.score(TABLE_028, PARAMS, STANDARD, 1, 2, 1)  # k > n
    with pytest.raises(ValueError):
        rt.score(TABLE_028, PARAMS, STANDARD, -1, 0, 1)
    with pytest.raises(ValueError):
        rt.score(TABLE_028, PARAMS, Decimal("1.5"), 1, 1, 1)
    with pytest.raises(ValueError):
        rt.score(TABLE_028, PARAMS, STANDARD, 1, float("nan"), 1)


# ---------------------------------------------------------------- bảng và bộ đếm theo miền


def test_customer_counts_per_domain() -> None:
    history = {"Completed": 3, "NoShow": 1, "Cancelled": 2, "LateCancelled": 1, "PaymentExpired": 4}
    assert rt.customer_counts(TABLE_028, history) == (Decimal(7), Decimal(2))  # hết hạn thanh toán không tính
    hotel = rt.RiskTable("EUR", ("Cancelled",), ("Completed", "Cancelled"), rt.Cell(1, 0), EMPTY_CELLS)
    assert rt.customer_counts(hotel, history) == (Decimal(5), Decimal(2))
    assert rt.customer_counts(hotel, {"Cancelled": 1}) == (Decimal(1), Decimal(1))
    with pytest.raises(ValueError):
        rt.customer_counts(hotel, {"Unknown": 1})


@pytest.mark.parametrize(
    "build",
    [
        lambda: rt.RiskTable("EUR", ("Cancelled",), ("Completed",), rt.Cell(5, 6), EMPTY_CELLS),  # k > n
        lambda: rt.RiskTable("EUR", ("Cancelled",), ("Completed",), rt.Cell(5, 1), (rt.Cell(-1, 0), *EMPTY_CELLS[1:])),  # âm
        lambda: rt.RiskTable("EUR", ("Cancelled",), ("Completed",), rt.Cell(0, 0), EMPTY_CELLS),  # gốc rỗng
        lambda: rt.RiskTable("EUR", ("Cancelled",), ("Completed",), rt.Cell(5, 1), EMPTY_CELLS[:3]),  # thiếu ô
        lambda: rt.RiskTable("EUR", ("Refunded",), ("Completed",), rt.Cell(5, 1), EMPTY_CELLS),  # bộ đếm lạ
        lambda: rt.RiskTable("EUR", (), ("Completed",), rt.Cell(5, 1), EMPTY_CELLS),  # LossCounters rỗng
        lambda: rt.MappingParams(Decimal("0.4"), Decimal("0.4"), Decimal("0.2"), Decimal("0.8"), Decimal(20), Decimal(5)),  # PLo ≥ PHi
        lambda: rt.MappingParams(Decimal("0.1"), Decimal("0.4"), Decimal("0.9"), Decimal("0.8"), Decimal(20), Decimal(5)),  # RLo > RHi
        lambda: rt.MappingParams(Decimal("0.1"), Decimal("0.4"), Decimal("0.2"), Decimal("1.1"), Decimal(20), Decimal(5)),  # RHi > 1
        lambda: rt.MappingParams(Decimal("0.1"), Decimal("0.4"), Decimal("0.2"), Decimal("0.8"), Decimal(0), Decimal(5)),  # M = 0
    ],
)
def test_table_and_params_validation(build) -> None:
    with pytest.raises(ValueError):
        build()


# ---------------------------------------------------------------- dữ liệu tổng hợp


def booking(requested: date, lead: int = 10, nights: int = 2, status: str = "Check-Out", known: date | None = None, prev_c: int = 0, prev_ok: int = 0) -> rt.Booking:
    arrival = requested + timedelta(days=lead)
    end = arrival + timedelta(days=nights)
    return rt.Booking(requested, arrival, end, lead, status, known or end + timedelta(days=1), prev_c, prev_ok, "Online TA")


def synthetic_bookings(seed: int = 7) -> list[rt.Booking]:
    rnd = random.Random(seed)
    rows = []
    day = rt.POP_START
    while day < rt.TEST_START:
        for _ in range(3):
            lead = rnd.choice((2, 5, 12, 25, 45, 80, 120, 170))
            prev_c = 1 if rnd.random() < 0.15 else 0
            cancel_chance = 0.15 + lead / 600 + 0.3 * prev_c
            status = "Canceled" if rnd.random() < cancel_chance else ("No-Show" if rnd.random() < 0.03 else "Check-Out")
            item = booking(day, lead, rnd.choice((1, 2, 3)), status, prev_c=prev_c, prev_ok=rnd.choice((0, 0, 1, 2)))
            if status == "Canceled":
                item = rt.Booking(item.requested, item.arrival, item.end, item.lead, status, day + timedelta(days=lead // 2 + 1), prev_c, item.prev_ok, item.segment)
            rows.append(item)
        day += timedelta(days=1)
    return rows


def test_training_rows_legacy_requires_known_outcome_new_rule_does_not() -> None:
    cutoff = date(2016, 1, 1)
    inside = booking(date(2015, 12, 1), lead=5, nights=2)  # kết thúc 08/12, biết 09/12
    known_late = booking(date(2015, 12, 1), lead=5, nights=2, known=date(2016, 1, 5))  # kết thúc trước mốc, kết quả biết sau mốc
    ends_at_cutoff = booking(date(2015, 12, 20), lead=10, nights=2)  # 30/12 + 2 = 01/01: không trước mốc
    ends_before = booking(date(2015, 12, 20), lead=9, nights=2, known=date(2016, 1, 1))  # 31/12; biết đúng mốc
    too_old = booking(cutoff - rt.WINDOW - timedelta(days=1), lead=1)
    window_edge = booking(cutoff - rt.WINDOW, lead=1)
    after = booking(cutoff, lead=0, nights=0)
    rows = [inside, known_late, ends_at_cutoff, ends_before, too_old, window_edge, after]
    assert rt.training_rows(rows, cutoff, rt.RULE_NEW) == [inside, known_late, ends_before, window_edge]
    assert rt.training_rows(rows, cutoff, rt.RULE_LEGACY) == [inside, ends_before, window_edge]
    with pytest.raises(ValueError):
        rt.training_rows(rows, cutoff, "other")


def test_learn_table_counts_l2_in_root_and_lead_cells() -> None:
    day = date(2016, 1, 1)
    rows = [booking(day, 3, status="Canceled"), booking(day, 3), booking(day, 8, status="No-Show"), booking(day, 31), booking(day, 91, status="Canceled")]
    table = rt.learn_table(rows, "hotel-v1")
    assert table.root == rt.Cell(5, 3)
    assert table.lead_cells == (rt.Cell(2, 1), rt.Cell(1, 1), rt.Cell(1, 0), rt.Cell(1, 1))
    assert (table.currency, table.loss_counters, table.exposure_counters) == ("EUR", ("Cancelled",), ("Completed", "Cancelled"))


def hotel_row(line: int, arrival: date | None, lead: int, deposit: str = "No Deposit") -> hotel_adapter.HotelRow:
    return hotel_adapter.HotelRow(
        source_row=line, hotel="City Hotel", is_canceled=0, lead_time=lead, arrival=arrival, weekend_nights=0, week_nights=0, adr=Decimal(80),
        is_repeated_guest=0, previous_cancellations=0, previous_bookings_not_canceled=0, room_type="A", deposit_type=deposit, market_segment="Direct",
        distribution_channel="Direct", customer_type="Transient", reservation_status="Check-Out", reservation_status_date=arrival or date(2016, 1, 1),
    )


def test_population_filters_in_spike_order_and_drops_test_range_first() -> None:
    rows = [
        hotel_row(2, date(2016, 1, 10), 5),  # giữ (0 đêm vẫn giữ như bản thăm dò)
        hotel_row(3, None, 5),  # ngày đến sai
        hotel_row(4, date(2016, 9, 5), 4, deposit="Non Refund"),  # đặt 01/09/2016: tập kiểm tra, bỏ trước cả lọc cọc
        hotel_row(5, date(2016, 1, 10), 5, deposit="Non Refund"),
        hotel_row(6, date(2016, 8, 10), 181),
        hotel_row(7, date(2015, 7, 5), 5),  # đặt 30/06/2015
        hotel_row(8, date(2016, 9, 5), 5),  # đặt 31/08/2016: giữ
        hotel_row(9, date(2017, 3, 2), 1),  # đặt 01/03/2017
    ]
    kept, stats = rt.population(rows)
    assert [b.requested for b in kept] == [date(2016, 1, 5), date(2016, 8, 31)]
    assert stats == {"raw": 8, "kept": 2, "bad_date": 1, "dropped_test_or_later": 2, "not_no_deposit": 1, "lead_over_180": 1, "requested_before_2015_07": 1}
    opened, opened_stats = rt.population(rows, open_test_set=True)
    assert len(opened) == 2 and opened_stats["not_no_deposit"] == 2 and opened_stats["dropped_test_or_later"] == 1


@pytest.mark.parametrize(
    ("start", "end"),
    [(date(2016, 8, 1), date(2016, 10, 1)), (date(2016, 9, 1), date(2016, 10, 1)), (date(2016, 12, 1), date(2017, 3, 1)), (date(2016, 1, 1), date(2018, 1, 1))],
)
def test_evaluate_new_refuses_test_range(start: date, end: date) -> None:
    with pytest.raises(rt.TestRangeError):
        rt.evaluate_new(synthetic_bookings(), start, end, iterations=1)


def test_test_range_guard_boundaries() -> None:
    rt.ensure_outside_test_range(date(2016, 5, 1), date(2016, 9, 1))  # dải xác nhận: chạm mép, không chồng
    rt.ensure_outside_test_range(date(2017, 3, 1), date(2017, 4, 1))
    rt.ensure_outside_test_range(date(2016, 9, 1), date(2017, 3, 1), open_test_set=True)  # chỉ T12
    with pytest.raises(rt.TestRangeError):
        rt.ensure_outside_test_range(date(2016, 8, 31), date(2016, 9, 2))
    with pytest.raises(ValueError):
        rt.ensure_outside_test_range(date(2016, 5, 1), date(2016, 5, 1))


def test_evaluate_new_reports_routed_and_all_groups_deterministically() -> None:
    rows = synthetic_bookings()
    first = rt.evaluate_new(rows, *rt.DEV_RANGE, rt.MODE_FROZEN, iterations=40)
    second = rt.evaluate_new(rows, *rt.DEV_RANGE, rt.MODE_FROZEN, iterations=40)
    assert first == second
    scored = [b for b in rows if rt.DEV_RANGE[0] <= b.requested < rt.DEV_RANGE[1]]
    assert first["all"]["n"] == len(scored)
    assert first["routed"]["n"] == sum(1 for b in scored if b.prev_c > 0)
    assert first["tables"][0]["cutoff"] == "2015-12-31"
    for group in ("routed", "all"):
        assert first[group]["bss_ci95"]["samples"] == 40
        assert first[group]["auc"] is not None
    other_seed = rt.evaluate_new(rows, *rt.DEV_RANGE, rt.MODE_FROZEN, seed=1, iterations=40)
    assert other_seed["all"]["bss"] == first["all"]["bss"]  # điểm không phụ thuộc seed, chỉ KTC
    monthly = rt.evaluate_new(rows, *rt.CONFIRM_RANGE, rt.MODE_MONTHLY, iterations=5)
    assert [t["cutoff"] for t in monthly["tables"]] == ["2016-04-30", "2016-05-31", "2016-06-30", "2016-07-31"]


def test_legacy_reproduce_runs_and_is_deterministic_on_synthetic_data() -> None:
    rows = synthetic_bookings()[::4]
    first = rt.legacy_reproduce(rows)
    assert first == rt.legacy_reproduce(rows)
    assert [m["origin"] for m in first["monthly"]["L2"]] == [f"2016-0{month}-01" for month in range(1, 9)]
    assert first["pooled"]["L2"]["n"] == sum(1 for b in rows if date(2016, 1, 1) <= b.requested < rt.TEST_START)
    low, high = first["pooled"]["L2"]["bss_ci95"]
    assert low <= high


# ---------------------------------------------------------------- xuất bảng


def test_export_document_shape_matches_configuration_section() -> None:
    rows = synthetic_bookings()
    tables = {"hotel-v1": rt.hotel_table(rows), "smashcourt-v1": rt.smashcourt_table(rows)}
    document = json.loads(json.dumps(rt.export_document(tables)))
    exported = document["Tadss"]["Strategies"]["RiskAdjusted"]["Tables"]
    assert set(exported) == {"hotel-v1", "smashcourt-v1"}
    for table in exported.values():
        assert set(table) == {"Currency", "LossCounters", "ExposureCounters", "Root", "LeadTimeCells"}
        assert list(table["LeadTimeCells"]) == ["Days0To7", "Days8To30", "Days31To90", "Days91To180"]
        assert all(set(cell) == {"N", "K"} for cell in (table["Root"], *table["LeadTimeCells"].values()))
    hotel, court = exported["hotel-v1"], exported["smashcourt-v1"]
    assert (hotel["Currency"], hotel["LossCounters"], hotel["ExposureCounters"]) == ("EUR", ["Cancelled"], ["Completed", "Cancelled"])
    assert (court["Currency"], court["LossCounters"]) == ("VND", ["NoShow", "LateCancelled"])
    assert court["ExposureCounters"] == ["Completed", "NoShow", "Cancelled", "LateCancelled"]
    assert all(cell == {"N": 0, "K": 0} for cell in court["LeadTimeCells"].values())
    selection = [b for b in rows if rt.SELECTION_RANGE[0] <= b.requested < rt.SELECTION_RANGE[1]]
    assert court["Root"] == {"N": len(selection), "K": sum(b.loss for b in selection)}
    assert hotel["Root"]["N"] == sum(cell["N"] for cell in hotel["LeadTimeCells"].values())


def test_hotel_table_uses_only_stays_ended_before_frozen_cutoff() -> None:
    cutoff = rt.TEST_START - rt.GRACE  # 31/08/2016
    ended_before = booking(date(2016, 8, 20), lead=8, nights=2)  # 30/08
    ends_on_cutoff = booking(date(2016, 8, 20), lead=9, nights=2)  # 31/08
    table = rt.hotel_table([ended_before, ends_on_cutoff])
    assert table.root == rt.Cell(1, 0)
    assert cutoff == date(2016, 8, 31)


def test_verify_dataset_rejects_other_file(tmp_path) -> None:
    other = tmp_path / "hotels.csv"
    other.write_text("hotel\n", encoding="utf-8")
    with pytest.raises(ValueError):
        rt.verify_dataset(other)


def test_main_returns_2_when_dataset_hash_differs(tmp_path) -> None:
    other = tmp_path / "hotels.csv"
    other.write_text("hotel\n", encoding="utf-8")
    assert rt.main(["--hotel-csv", str(other), "--out", str(tmp_path / "out")]) == 2
    assert not (tmp_path / "out").exists()
