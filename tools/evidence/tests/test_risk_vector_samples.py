"""Vector đối chiếu Python ↔ C# của `RiskAdjusted` (T10): 500 mẫu có seed phủ đủ các kiểu biên, mọi ô đặt trước, và tái sinh được."""
from decimal import Decimal

from evidence import risk_table as rt
from evidence import risk_vector_samples as samples
from evidence import risk_vectors as rv

SAMPLED = samples.build_sampled()
PARAMS, TABLES, _ = rv.load_config()


def test_sampled_has_seed_count_and_is_reproducible():
    assert (SAMPLED["seed"], SAMPLED["eventSeed"], len(SAMPLED["cases"])) == (samples.SAMPLE_SEED, samples.EVENT_SEED, samples.SAMPLE_COUNT + samples.EVENT_COUNT)
    assert [item["id"] for item in SAMPLED["cases"][:samples.SAMPLE_COUNT]] == [f"sample-{index:03d}" for index in range(samples.SAMPLE_COUNT)]
    assert rv.render(samples.build_sampled()) == rv.render(SAMPLED)
    assert samples.sampled_inputs(seed=1, count=20) != samples.sampled_inputs(count=20)


def test_sampled_covers_every_edge_kind():
    cases = SAMPLED["cases"]
    groups = {item["group"] for item in cases}
    assert groups == {f"sample-{kind}" for kind in samples.KINDS} | {"sample-events"}
    assert {item["table"] for item in cases} == {"smashcourt-v1", "hotel-v1"}
    assert {item["base"]["status"] for item in cases} == {"APPROVED", "REJECTED", "NEED_APPROVAL"}
    assert {item["expected"]["path"] for item in cases} == {"base", "currency-skip", "scored"}
    assert any(item["customer"]["guest"] for item in cases) and any(item["customer"]["history"] is None for item in cases)
    leads = [item["reservation"]["leadMinutes"] for item in cases]
    assert min(leads) < 0 and max(leads) > 180 * rv.DAY
    rates = {item["base"]["rate"] for item in cases if item["base"]["rate"] is not None}
    assert {"0", "1"} <= rates and any(len(rate) == 6 for rate in rates)  # mức lẻ 4 chữ số
    scored = [item for item in cases if item["expected"]["path"] == "scored"]
    assert any(item["expected"]["raised"] for item in scored) and any(not item["expected"]["raised"] for item in scored)
    assert any(item["expected"]["settledCount"] >= 1_000_000_000 for item in scored)
    assert any(item["expected"]["adverseCount"] == item["expected"]["settledCount"] for item in scored)


def test_sampled_near_boundary_cases_sit_close_to_plo_and_phi():
    for kind, target in (("near-plo", PARAMS.p_lo), ("near-phi", PARAMS.p_hi)):
        scored = [item for item in SAMPLED["cases"] if item["group"] == f"sample-{kind}" and item["expected"]["path"] == "scored"]
        assert scored
        # k nguyên nên p̂ chỉ chạm được mục tiêu trong khoảng bước 1/(n + MCustomer); lệch thêm −1…1 và làm tròn 4 chữ số ⇒ cận 2,5 bước
        far = [item["id"] for item in scored
               if abs(Decimal(item["expected"]["customerP"]) - target) > Decimal("2.5") / (item["expected"]["settledCount"] + PARAMS.m_customer)]
        assert not far, (kind, far)
        assert sum(abs(Decimal(item["expected"]["customerP"]) - target) < Decimal("0.01") for item in scored) >= len(scored) // 2, kind


def test_sampled_counters_fit_int32_and_match_table_counts():
    for item in SAMPLED["cases"]:
        hist = item["customer"]["history"]
        if hist is None:
            continue
        assert all(0 <= value <= rv.INT_MAX for value in hist.values())
        n, k = rt.customer_counts(TABLES[item["table"]], hist)
        if item["expected"]["path"] == "scored":
            assert (item["expected"]["settledCount"], item["expected"]["adverseCount"]) == (min(int(n), rv.INT_MAX), min(int(k), rv.INT_MAX))


def test_sampled_scored_cases_spread_over_every_lead_cell():
    scored = [item for item in SAMPLED["cases"] if item["expected"]["path"] == "scored"]
    cells = {name: sum(item["expected"]["leadCell"] == name for item in scored) for name, _ in rt.LEAD_CELLS}

    assert min(cells.values()) >= 40, cells
    assert {item["expected"]["leadCell"] for item in scored if item["expected"]["raised"]} == set(cells)


def test_sampled_scored_cases_carry_risk_rate_and_uncapped_totals():
    for item in SAMPLED["cases"]:
        expected = item["expected"]
        assert tuple(expected) == rv.EXPECTED_KEYS + (("decay",) if item["customer"].get("events") and expected["path"] == "scored" else ())
        if expected["path"] != "scored":
            assert (expected["riskRate"], expected["leadCell"], expected["adverseTotal"]) == (None, None, None)
            continue
        assert Decimal(expected["riskRate"]) == Decimal(expected["riskRate"]).quantize(Decimal("0.0001"))
        assert PARAMS.r_lo <= Decimal(expected["riskRate"]) <= PARAMS.r_hi
        assert (expected["adverseTotal"], expected["settledTotal"]) == (expected["adverseCount"], expected["settledCount"])  # n ≤ int.MaxValue ở mẫu
        assert (Decimal(expected["rate"]) > Decimal(item["base"]["rate"])) == expected["raised"]


def test_event_samples_cover_time_edges_and_stay_valid():
    timed = [item for item in SAMPLED["cases"] if item["group"] == "sample-events"]
    scored = [item for item in timed if item["expected"]["path"] == "scored"]

    assert len(timed) == samples.EVENT_COUNT and len(scored) > 150
    for item in timed:
        events, hist = item["customer"]["events"], item["customer"]["history"]
        ages = [event["ageMinutes"] for event in events]
        assert 1 <= len(events) <= 20 and ages == sorted(ages) and min(ages) >= 1
        assert max(ages) <= 36_500 * 24 * 60  # tối đa 100 năm: C# dựng lại ngày sự kiện bằng DateTimeOffset
        assert all(sum(event["type"] == kind for event in events) <= hist[name] for kind, name in rt.EVENT_COUNTERS.items())
    decays = [item["expected"]["decay"] for item in scored]
    assert any(decay["lastAdverse"] is None for decay in decays) and any(decay["lastAdverse"] for decay in decays)
    assert any(item["expected"]["raised"] for item in scored) and any(not item["expected"]["raised"] for item in scored)
    assert {item.get("halfLifeDays") for item in timed} >= {None, 1, 2_147_483_647}
    assert {decay["weightedAdverse"] for decay in decays} >= {"0.0000"}  # sự kiện 100 năm ⇒ trọng số 0
