"""Chọn tham số `RiskAdjusted` (T11, plan Mục 4.2): mô phỏng Default / RiskAdjusted trên khách sạn, G-C (ΔCoverage, ΔBurden, NB), G-D, BSS so với
tỷ lệ chung tập học, luật kết luận và luật chọn, chặn tập kiểm tra. Chỉ dữ liệu tổng hợp (không đọc `hotels.csv`)."""
import random
from datetime import date, timedelta
from decimal import Decimal

import pytest

from evidence import risk_selection as rs
from evidence import risk_table as rt


def booking(requested, lead=10, status="Check-Out", prev_c=0, prev_ok=0, member=True, price="200"):
    arrival = requested + timedelta(days=lead)
    end = arrival + timedelta(days=2)
    return rt.Booking(requested, arrival, end, lead, status, end + timedelta(days=1), prev_c, prev_ok, "Online TA", Decimal(price), member)


def synthetic(seed=11, end=rt.TEST_END, per_day=4):
    """Quần thể giả từ 07/2015 tới `end` (mặc định cả dải kiểm tra): khách có hủy trước hủy nhiều hơn, một phần vãng lai, một phần đơn lớn."""
    rnd, rows, day = random.Random(seed), [], rt.POP_START
    while day < end:
        for _ in range(per_day):
            prev_c = rnd.choice((0, 0, 0, 1, 2))
            status = "Canceled" if rnd.random() < 0.15 + 0.2 * prev_c else "Check-Out"
            rows.append(booking(day, rnd.choice((3, 20, 60, 150)), status, prev_c, rnd.choice((0, 1, 3)), rnd.random() < 0.6, rnd.choice(("150", "800"))))
        day += timedelta(days=1)
    return rows


def decision(loss, default, ra, p=0.3, day=date(2016, 2, 1), routed=True):
    return rs.Decision(booking(day, status="Canceled" if loss else "Check-Out"), p, routed, None if default is None else Decimal(default), None if ra is None else Decimal(ra))


def group(n=400, positives=40, nb=0.02, low=0.01, high=0.03, delta_coverage=0.03, delta_burden=0.01):
    return {"n": n, "positives": positives, "g_c": {"nb": nb, "nb_ci95": {"low": low, "high": high}, "delta_coverage": delta_coverage, "delta_burden": delta_burden}}


def test_grid_has_twelve_distinct_sets_and_s01_is_the_starting_params():
    ids = [set_id for set_id, _ in rs.GRID]
    assert len(ids) == len(set(ids)) == 12 and ids[0] == "S01"
    assert dict(rs.GRID)["S01"] == rt.STARTING_PARAMS
    assert len({params for _, params in rs.GRID}) == 12
    assert all(params.m == 20 for _, params in rs.GRID)


def test_default_rate_follows_pt_configuration():
    assert rs.default_rate(booking(date(2016, 2, 1), price="749.99")) == Decimal("0.5")
    assert rs.default_rate(booking(date(2016, 2, 1), price="750")) is None  # đạt ngưỡng đơn lớn ⇒ NEED_APPROVAL


def test_decide_routes_only_members_with_cancellations_and_only_raises():
    table = rt.learn_table(synthetic(end=date(2016, 1, 1)), "hotel-v1")
    day = date(2016, 2, 1)
    rows = [booking(day, prev_c=2, member=True), booking(day, prev_c=2, member=False), booking(day, prev_c=0, member=True),
            booking(day, prev_c=2, member=True, price="900")]
    member, guest, clean, large = rs.decide(rows, day, day + timedelta(days=1), table, rt.STARTING_PARAMS)
    assert member.routed and member.ra_rate >= member.default_rate == Decimal("0.5")
    assert not guest.routed and guest.ra_rate == guest.default_rate  # vãng lai giữ nền dù có hủy trước
    assert not clean.routed and clean.ra_rate == Decimal("0.5")
    assert large.routed and large.default_rate is None and large.ra_rate is None  # NEED_APPROVAL giữ nguyên


def test_trade_off_counts_need_approval_as_zero_delta_and_one_in_absolute_terms():
    decisions = [decision(True, "0.5", "0.8"), decision(True, None, None), decision(False, "0.5", "0.6"), decision(False, "0.5", "0.5")]
    result = rs.trade_off(decisions, seed=1, iterations=50)
    assert result["delta_coverage"] == pytest.approx(0.15) and result["delta_burden"] == pytest.approx(0.05)
    assert result["nb"] == pytest.approx(0.10)
    assert result["coverage"]["default"] == pytest.approx(0.75) and result["coverage"]["risk_adjusted"] == pytest.approx(0.9)
    assert result["nb_ci95"]["low"] == pytest.approx(0.10) == result["nb_ci95"]["high"]  # một khối tuần ⇒ mọi mẫu bootstrap như nhau


def test_trade_off_without_both_outcomes_has_no_nb():
    assert rs.trade_off([decision(True, "0.5", "0.7")], seed=1, iterations=10)["nb"] is None


@pytest.mark.parametrize(("xs", "ys", "expected"), [([1, 2, 3], [10, 20, 30], 1.0), ([1, 2, 3], [3, 2, 1], -1.0), ([1, 1, 2], [5, 5, 9], 1.0)])
def test_spearman_uses_average_ranks(xs, ys, expected):
    assert rs.spearman(xs, ys) == pytest.approx(expected)


def test_spearman_is_undefined_for_constant_or_tiny_input():
    assert rs.spearman([1, 1, 1], [1, 2, 3]) is None and rs.spearman([1], [2]) is None


def test_flexibility_counts_levels_entropy_and_changed_share():
    decisions = [decision(False, "0.5", "0.5", p=0.1), decision(False, "0.5", "0.7", p=0.4), decision(False, None, None)]
    result = rs.flexibility(decisions)
    assert result["levels"] == 3 and result["entropy_bits"] == pytest.approx(1.5849625, rel=1e-6)
    assert result["changed_share"] == pytest.approx(1 / 3) and result["spearman_rate_p"] == pytest.approx(1.0)


@pytest.mark.parametrize(("item", "code", "primary"), [
    (group(n=299), "INSUFFICIENT_SAMPLE", True),
    (group(positives=29, nb=-0.05, low=-0.08, high=-0.01), "INSUFFICIENT_SAMPLE", True),  # thiếu mẫu đứng trước "tệ hơn"
    (group(nb=-0.05, low=-0.08, high=-0.01), "WORSE", False),
    (group(), "BETTER", True),
    (group(delta_coverage=0.004), "NOT_PROVEN", True),  # ΔCoverage < 0,5 điểm %
    (group(low=-0.01), "NOT_PROVEN", True),
    (group(nb=0.0, low=0.0, high=0.0), "NOT_PROVEN", True),
])
def test_verdict_follows_section_4_2_in_order(item, code, primary):
    result = rs.verdict(item)
    assert (result["code"], result["primary"]) == (code, primary)


def _results(better_dev=(), nb=None, better_confirm=(), confirm_n=400):
    nb = nb or {}
    dev = {s: {"routed": group(nb=nb.get(s, 0.02), low=0.01 if s in better_dev else -0.01)} for s, _ in rs.GRID}
    confirm = {s: {"routed": group(n=confirm_n, low=0.01 if s in better_confirm else -0.01)} for s, _ in rs.GRID}
    return dev, confirm


def test_choose_falls_back_to_starting_params_when_no_set_is_eligible():
    result = rs.choose(*_results())
    assert result["chosen"] == "S01" and result["fallback_to_start"] and not result["confirmation_passed"]


def test_choose_walks_development_ranking_until_confirmation_passes():
    dev, confirm = _results(better_dev=("S03", "S07", "S09"), nb={"S03": 0.05, "S07": 0.09, "S09": 0.07}, better_confirm=("S03", "S09"))
    result = rs.choose(dev, confirm)
    assert result["ranked"] == ["S07", "S09", "S03"] and result["chosen"] == "S09" and result["confirmation_passed"]


def test_choose_keeps_rank_one_when_confirmation_fails_everywhere_including_sample_floor():
    dev, confirm = _results(better_dev=("S04", "S05"), nb={"S04": 0.03, "S05": 0.04}, better_confirm=("S04", "S05"), confirm_n=70)
    result = rs.choose(dev, confirm)
    assert result["chosen"] == "S05" and not result["confirmation_passed"] and result["confirmed"] == []


def test_evaluate_refuses_test_range_without_flag():
    with pytest.raises(rt.TestRangeError):
        rs.evaluate(synthetic(end=rt.TEST_START), rt.TEST_START, rt.TEST_END, rt.STARTING_PARAMS, iterations=5)
    with pytest.raises(rt.TestRangeError):
        rs.evaluate(synthetic(end=rt.TEST_START), date(2016, 8, 1), date(2016, 9, 2), rt.STARTING_PARAMS, iterations=5)


def test_evaluate_uses_overall_training_rate_as_bss_reference_and_is_deterministic():
    rows = synthetic(end=rt.TEST_START)
    first = rs.evaluate(rows, *rt.DEV_RANGE, rt.STARTING_PARAMS, iterations=30)
    assert first == rs.evaluate(rows, *rt.DEV_RANGE, rt.STARTING_PARAMS, iterations=30)
    overall = first["table"]["overall_rate"]
    routed = [d for d in rs.decide(rows, *rt.DEV_RANGE, rt.learn_table(rt.training_rows(rows, rt.DEV_RANGE[0] - rt.GRACE, rt.RULE_NEW)), rt.STARTING_PARAMS) if d.routed]
    expected_base = sum((overall - d.booking.loss) ** 2 for d in routed) / len(routed)
    assert first["routed"]["n"] == len(routed) and first["routed"]["g_b"]["brier_base"] == pytest.approx(expected_base)
    assert "bss_vs_routed_training" in first["routed"]["g_b"] and "bss_vs_routed_training" not in first["all"]["g_b"]
    assert first["verdict"]["code"] in {"INSUFFICIENT_SAMPLE", "WORSE", "BETTER", "NOT_PROVEN"}
