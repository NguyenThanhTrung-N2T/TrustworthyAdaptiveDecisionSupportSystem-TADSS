"""Vector kỳ vọng của `RiskAdjusted` (T09): file JSON đã commit khớp bản sinh lại từ appsettings, các ca đặc biệt đúng tính chất mà chúng được dựng để
thử (biên PLo / PHi, điểm giữa làm tròn, biên ô đặt trước, Z ở mức chặn và ở biên làm tròn), số chân dung khớp số đã nêu ở brief T09."""
import json
from decimal import Decimal

import pytest

from evidence import risk_table as rt
from evidence import risk_vectors as rv

DOCUMENT = rv.build()
CASES = {item["id"]: item for item in DOCUMENT["cases"]}
PARAMS, TABLES, THRESHOLDS = rv.load_config()
ALL_TABLES = {**TABLES, **rv.SYNTHETIC}


def counts(item):
    return rt.customer_counts(ALL_TABLES[item["table"]], item["customer"]["history"])


def test_committed_file_matches_regenerated(capsys):
    assert rv.main(["--check"]) == 0, "chạy lại: (từ tools/) python -m evidence.risk_vectors"


def test_check_reports_drift(tmp_path):
    stale = tmp_path / "vectors.json"
    stale.write_text("{}", encoding="utf-8")
    assert rv.main(["--check", "--out", str(stale)]) == 1


def test_config_comes_from_appsettings():
    strategies = json.loads(rv.APPSETTINGS.read_text(encoding="utf-8"))["Tadss"]["Strategies"]
    section = strategies["RiskAdjusted"]
    assert set(TABLES) == set(section["Tables"])
    assert [PARAMS.p_lo, PARAMS.p_hi, PARAMS.r_lo, PARAMS.r_hi, PARAMS.m, PARAMS.m_customer] == [
        Decimal(str(section[key])) for key in ("PLo", "PHi", "RLo", "RHi", "M", "MCustomer")]
    assert THRESHOLDS["NoShowReviewThreshold"] == strategies["Default"]["NoShowReviewThreshold"]
    assert set(THRESHOLDS) == {"NoShowReviewThreshold", "PaymentExpiryRejectThreshold"}


def test_ids_are_unique_and_every_case_has_expectation():
    ids = [item["id"] for item in DOCUMENT["cases"]]
    assert len(ids) == len(set(ids))
    for item in DOCUMENT["cases"]:
        expected, base = item["expected"], item["base"]
        if base["status"] != "APPROVED":
            assert expected["rate"] is None and expected["depositAmount"] is None
        else:
            assert Decimal(expected["rate"]) >= Decimal(base["rate"])
            assert expected["raised"] == (Decimal(expected["rate"]) > Decimal(base["rate"]))


@pytest.mark.parametrize(("case_id", "rate", "z"), [
    ("P1", "0.7986", 4), ("P2", "0.5000", 0), ("P3-peak", "0.7195", 7), ("P3-off-peak", "0.7195", 21), ("P5", "0.4356", 5),
    ("P7-c0", "0.7986", 4), ("P7-c1", "0.6846", 3), ("P7-c2", "0.5990", 2), ("P7-c3", "0.5324", 1), ("P7-c4", "0.5000", 0), ("P7-c5", "0.5000", 0),
])
def test_persona_numbers_match_brief(case_id, rate, z):
    # Mốc vàng của brief T09 với tham số khởi điểm và bảng smashcourt-v1 hiện tại: T11/T12 đổi tham số hay bảng thì cập nhật bảng này
    expected = CASES[case_id]["expected"]
    assert (expected["rate"], expected["completionsToBase"]) == (rate, z)


@pytest.mark.parametrize("case_id", ["P0", "P4", "P6", "guest-no-show", "member-no-history"])
def test_no_own_adverse_history_keeps_base(case_id):
    assert CASES[case_id]["expected"]["path"] == "base"


@pytest.mark.parametrize(("case_id", "p"), [("p-at-plo", "0.1"), ("p-at-phi", "0.4")])
def test_boundary_cases_hit_plo_and_phi_exactly(case_id, p):
    item = CASES[case_id]
    n, k = counts(item)
    cell_p = rt.cell_probability(ALL_TABLES[item["table"]], PARAMS, 0)
    assert rt.customer_probability(cell_p, PARAMS, n, k) == Decimal(p)


def test_rounding_case_sits_on_midpoint():
    item = CASES["rounding-midpoint"]
    n, k = counts(item)
    r = rt.risk_rate(rt.customer_probability(rt.cell_probability(ALL_TABLES[item["table"]], PARAMS, 0), PARAMS, n, k), PARAMS)
    assert r == Decimal("0.40625")
    assert item["expected"]["rate"] == "0.4063"  # nửa lên; làm tròn kiểu ngân hàng ra 0.4062


@pytest.mark.parametrize("upper", [7, 30, 90, 180])
def test_lead_cases_straddle_each_cell_boundary(upper):
    last_minute, next_day = CASES[f"lead-{(upper + 1) * rv.DAY - 1}"], CASES[f"lead-{(upper + 1) * rv.DAY}"]
    cells = [rt.lead_cell_index(item["reservation"]["leadMinutes"] / rv.DAY) for item in (last_minute, next_day)]
    assert cells == ([0, 1] if upper == 7 else [1, 2] if upper == 30 else [2, 3] if upper == 90 else [3, 3])
    if upper < 180:
        assert last_minute["expected"]["rate"] != next_day["expected"]["rate"]


def test_z_cap_and_rounding_edge():
    assert CASES["z-cap-50"]["expected"]["completionsToBase"] == rt.Z_CAP
    item = CASES["z-rounding-edge"]
    n, k = counts(item)
    base, z = Decimal(item["base"]["rate"]), item["expected"]["completionsToBase"]
    cell_p = rt.cell_probability(ALL_TABLES[item["table"]], PARAMS, item["reservation"]["leadMinutes"] / rv.DAY)

    def r(extra):
        return rt.risk_rate(rt.customer_probability(cell_p, PARAMS, n + extra, k), PARAMS)

    assert z == 3
    assert r(z) > base and rt.final_rate(base, r(z)) == base  # chỉ nhờ làm tròn 4 chữ số mới về nền
    assert rt.final_rate(base, r(z - 1)) > base


def test_rounding_edge_settled_is_not_raised_although_unrounded_rate_is_above_base():
    item = CASES["z-rounding-edge-settled"]
    n, k = counts(item)
    base = Decimal(item["base"]["rate"])
    cell_p = rt.cell_probability(ALL_TABLES[item["table"]], PARAMS, item["reservation"]["leadMinutes"] / rv.DAY)
    assert rt.risk_rate(rt.customer_probability(cell_p, PARAMS, n, k), PARAMS) > base
    assert (item["expected"]["raised"], item["expected"]["rate"], item["expected"]["completionsToBase"]) == (False, "0.3000", 0)
    assert item["customer"]["history"]["Completed"] == CASES["z-rounding-edge"]["customer"]["history"]["Completed"] + 3


def test_completions_unreachable_only_when_base_below_rlo():
    for item in DOCUMENT["cases"]:
        expected = item["expected"]
        below = item["base"]["rate"] is not None and Decimal(item["base"]["rate"]) < PARAMS.r_lo
        assert expected["completionsUnreachable"] == (expected["raised"] and below), item["id"]
        if expected["completionsUnreachable"]:
            assert expected["completionsToBase"] is None
    assert CASES["stub-base-0"]["expected"]["completionsUnreachable"]
    assert CASES["rhi-1001"]["expected"]["completionsToBase"] is None and not CASES["rhi-1001"]["expected"]["completionsUnreachable"]


def test_remaining_counts_follow_default_thresholds():
    assert CASES["remaining-expiry-1"]["expected"]["paymentExpiryRemaining"] == 1
    assert CASES["remaining-expiry-completed"]["expected"]["paymentExpiryRemaining"] == 1  # max(5, 5 + 1) − 5
    assert CASES["remaining-no-show-0"]["expected"]["noShowRemaining"] is None
    assert CASES["remaining-expiry-0"]["expected"]["paymentExpiryRemaining"] is None
    over = CASES["remaining-over-threshold"]["expected"]  # vượt ngưỡng (số còn lại âm): không hiện dòng nào
    assert (over["noShowRemaining"], over["paymentExpiryRemaining"]) == (None, None)
    assert CASES["P1"]["expected"]["noShowRemaining"] == 1


def test_deposit_amount_uses_currency_minor_units():
    assert CASES["P10-below-high-value"]["expected"]["depositAmount"] == "1597199"  # 1 999 999 × 0,7986 = 1 597 199,2014
    assert CASES["lead-11520"]["expected"]["depositAmount"].count(".") == 1
    assert len(CASES["lead-11520"]["expected"]["depositAmount"].split(".")[1]) == 2


def test_generation_is_deterministic():
    assert rv.render(rv.build()) == rv.render(DOCUMENT)
