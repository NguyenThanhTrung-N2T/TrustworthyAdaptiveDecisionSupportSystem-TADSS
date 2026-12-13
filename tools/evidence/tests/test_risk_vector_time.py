"""Phần thời gian của `RiskAdjusted` (T26): trọng số số nguyên `event_weight` đúng ở biên, `weighted_adverse` (ngoài danh sách lấy trọng số cũ
nhất, `n` không suy giảm), ca thời gian có tên đúng tính chất được dựng để thử, bảng độ nhạy `HalfLifeDays` đơn điệu và khớp vector P9."""
import json
import math
from decimal import Decimal

import pytest

from evidence import risk_table as rt
from evidence import risk_vector_time as rtime
from evidence import risk_vectors as rv

DAY_TICKS = rt.TICKS_PER_DAY
CASES = {item["id"]: item for item in rv.build()["cases"]}
_, TABLES, _ = rv.load_config()
SMASH = TABLES["smashcourt-v1"]


@pytest.mark.parametrize("half_life", [1, 30, 180, 365, 2_147_483_647])
def test_event_weight_is_exact_at_whole_half_lives(half_life):
    period = half_life * DAY_TICKS
    assert rt.event_weight(0, half_life) == Decimal(1)
    assert rt.event_weight(period, half_life) == Decimal("0.5")
    assert rt.event_weight(2 * period, half_life) == Decimal("0.25")
    if 64 * period <= rtime.INT64_MAX:
        assert rt.event_weight(64 * period, half_life) == Decimal(0)
    assert rt.event_weight(rtime.INT64_MAX, half_life) <= rt.event_weight(min(period, rtime.INT64_MAX), half_life)


def test_event_weight_rejects_negative_age_and_non_positive_half_life():
    for age, half_life in ((-1, 180), (0, 0), (0, -5), (True, 180)):
        with pytest.raises(ValueError):
            rt.event_weight(age, half_life)


def test_event_weight_never_increases_with_age_and_stays_close_to_float_pow():
    for half_life in (1, 7, 180, 730):
        ages = sorted({0, 1, *(int(DAY_TICKS * half_life * x / 37) for x in range(1, 400))})
        weights = [rt.event_weight(age, half_life) for age in ages]
        assert all(older <= newer for newer, older in zip(weights, weights[1:]))
        for age, weight in zip(ages, weights):
            assert abs(float(weight) - math.pow(0.5, age / (half_life * DAY_TICKS))) < 1e-12


def test_weighted_adverse_without_events_is_plain_counter_sum():
    hist = {"Completed": 3, "NoShow": 2, "LateCancelled": 1}
    assert rt.weighted_adverse(SMASH, hist, [], 180) == Decimal(3)


def test_weighted_adverse_outside_list_takes_oldest_event_weight_and_ignores_non_loss():
    hist = {"Completed": 2, "NoShow": 2, "Cancelled": 1}
    events = [("COMPLETED", 0), ("NO_SHOW", 180 * DAY_TICKS), ("CANCELLED", 270 * DAY_TICKS), ("COMPLETED", 360 * DAY_TICKS)]
    # NO_SHOW trong danh sách: 0,5; NO_SHOW thứ hai ngoài danh sách lấy trọng số sự kiện cũ nhất (360 ngày): 0,25; CANCELLED không là thiệt hại
    assert rt.weighted_adverse(SMASH, hist, events, 180) == Decimal("0.75")


def test_weighted_adverse_rejects_more_listed_losses_than_counter():
    with pytest.raises(ValueError):
        rt.weighted_adverse(SMASH, {"NoShow": 1}, [("NO_SHOW", 1), ("NO_SHOW", 2)], 180)


def test_time_cases_keep_their_intended_properties():
    rate = {case_id: Decimal(item["expected"]["rate"]) for case_id, item in CASES.items() if item["expected"]["rate"] is not None}
    assert rate["P9"] == Decimal("0.5367") and rate["P9b"] == Decimal("0.5000")
    assert rate["time-no-show-3d"] > rate["time-no-show-730d"] == Decimal("0.5000")
    assert rate["time-half-life-max"] == rate["P1"]  # nửa đời rất lớn ⇒ như không suy giảm
    assert rate["time-no-show-1-minute"] == rate["P1"]
    assert CASES["time-no-show-half-life"]["expected"]["decay"]["weightedAdverse"] == "0.5000"
    assert CASES["time-no-show-100-years"]["expected"]["decay"]["weightedAdverse"] == "0.0000"
    outside = CASES["time-20-completed-no-show-outside"]["expected"]["decay"]
    assert outside["lastAdverse"] is None and outside["completedSince"] == 20 and outside["oldestAgeMinutes"] == 140 * rtime.DAY
    only_other = CASES["time-only-non-loss-events"]["expected"]  # danh sách không có thiệt hại, lần không đến nằm ngoài ⇒ trọng số cũ nhất (15 ngày)
    assert only_other["path"] == "scored" and only_other["decay"]["lastAdverse"] is None
    assert Decimal(only_other["decay"]["weightedAdverse"]) == rt.event_weight(15 * DAY_TICKS, 180).quantize(Decimal("0.0001"))
    for case_id in (key for key in CASES if key.startswith(("time-", "P9"))):
        events = CASES[case_id]["customer"]["events"]
        assert [event["ageMinutes"] for event in events] == sorted(event["ageMinutes"] for event in events)
        assert set(events[0]) == {"type", "ageMinutes"}  # tuổi tương đối, không có ngày tuyệt đối


def test_cases_without_events_have_no_decay_part():
    plain = [item for item in CASES.values() if "events" not in item["customer"]]
    assert plain and all("decay" not in item["expected"] for item in plain)


def test_weight_vectors_are_deterministic_and_parseable():
    document = rtime.weight_vectors()
    assert document == rtime.weight_vectors() and len(document["cases"]) >= 1000
    assert all("E" not in item["weight"] for item in document["cases"])  # C# decimal.Parse không nhận dạng mũ
    assert json.loads(json.dumps(document)) == document


def _table(markdown, code):
    block = markdown.split(f"**{code}**")[1].split("\n\n")[1].splitlines()[2:]
    return {row.split(" | ")[0].strip("| "): [Decimal(cell.replace(",", ".")) for cell in row.strip("| ").split(" | ")[1:]] for row in block}


def test_sensitivity_table_is_monotonic_and_matches_p9_vector():
    markdown = rtime.sensitivity_markdown(rv.APPSETTINGS)
    for code, *_ in rtime.SENSITIVITY_PERSONAS:
        rows = _table(markdown, code)
        assert list(rows) == [*(str(h) for h in rtime.SENSITIVITY_HALF_LIVES), "∞"]
        assert len({row[0] for row in rows.values()}) == 1 and len(set(rows["∞"])) == 1  # tuổi 0 hay không suy giảm: như P1
        for values in rows.values():
            assert all(older <= newer for newer, older in zip(values, values[1:]))  # cũ hơn không tăng cọc (UT-20)
        for column in range(len(rtime.SENSITIVITY_AGES)):
            column_values = [rows[key][column] for key in rows]
            assert column_values == sorted(column_values)  # nửa đời dài hơn không giảm cọc
    p9 = _table(markdown, "P1/P9")["180"][rtime.SENSITIVITY_AGES.index(400)]
    assert p9 == Decimal(CASES["P9"]["expected"]["rate"]) * 100


def test_full_list_push_out_is_the_known_exception_of_one_more_completion():
    """Review T26 I1 (plan Mục 11.3): danh sách đầy 20, chơi thêm một lần đẩy lần hủy muộn cũ ra ngoài ⇒ cọc tăng 50 % ⇒ 61,09 %."""
    before, after = CASES["time-full-list-push-out-before"], CASES["time-full-list-push-out-after"]
    assert len(before["customer"]["events"]) == len(after["customer"]["events"]) == 20
    assert after["customer"]["history"]["Completed"] == before["customer"]["history"]["Completed"] + 1
    assert (before["expected"]["rate"], after["expected"]["rate"]) == ("0.5000", "0.6109")
