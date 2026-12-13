"""Vector đối chiếu Python ↔ C# của `RiskAdjusted` từ đơn thật (T10): dựng qua `replay.build_requests` trên CSV giả nhỏ (không đọc `data/private/`),
không mang định danh / ngày, đầu vào đã làm thô (mốc ô, bội số tiền, bộ đếm chặn); `replay_problems` bắt vi phạm ở mọi cấp; `refresh_document` / `sync`
tính lại kỳ vọng không cần CSV; file đã commit sạch và khớp tính lại."""
import copy
import csv
import json
from decimal import Decimal

from evidence import risk_vector_replay as real
from evidence import risk_vectors as rv

from conftest import FIXTURES

SAMPLE_CSV = FIXTURES / "smashcourt_bookings_sample.csv"
DOCUMENT = real.build_replay(SAMPLE_CSV)


def _fixture_identifiers():
    with SAMPLE_CSV.open(encoding="utf-8-sig", newline="") as handle:
        rows = list(csv.DictReader(handle))
    values = {row[column] for row in rows for column in ("booking_id", "branch_id", "customer_id") if row[column]}
    return values | {row["created_at"][:10] for row in rows}


def test_build_replay_keeps_only_coarse_anonymous_numbers():
    text = rv.render(DOCUMENT)

    plain = [item for item in DOCUMENT["cases"] if not item["id"].startswith("replay-ev-")]
    assert plain and DOCUMENT["replayableBookings"] == len(plain)
    assert real.replay_problems(DOCUMENT) == []
    assert not [value for value in _fixture_identifiers() if value in text]
    for item in DOCUMENT["cases"]:
        assert item["reservation"]["leadMinutes"] in real.LEAD_MARKS
        assert int(item["reservation"]["totalPrice"]) % real.PRICE_STEP == 0
        assert max(item["customer"]["history"].values()) <= real.COUNTER_CAP
        assert item["base"] == {"source": "stub", "status": "APPROVED", "rate": real.TIER_BASE_RATES[item["customer"]["tier"]]}


def test_coarsening_maps_to_cell_start_price_step_and_counter_cap():
    day = rv.DAY
    assert real.LEAD_MARKS == (0, 8 * day, 31 * day, 91 * day)
    assert [real.coarse_lead(m) for m in (-5, 0, 8 * day - 1, 8 * day, 31 * day - 1, 31 * day, 91 * day - 1, 91 * day, 400 * day)] == \
        [0, 0, 0, 8 * day, 8 * day, 31 * day, 31 * day, 91 * day, 91 * day]
    assert [real.coarse_price(Decimal(v)) for v in ("0", "4999", "5000", "69000", "234999", "235000")] == [0, 0, 10_000, 70_000, 230_000, 240_000]
    assert real.COUNTER_CAP == 10


def _planted():
    item = DOCUMENT["cases"][0]

    def with_case(**changes):
        bad = copy.deepcopy(item)
        for path, value in changes.items():
            node = bad
            *parents, leaf = path.split("__")
            for key in parents:
                node = node[key]
            node[leaf] = value
        return {**DOCUMENT, "cases": [bad]}

    return {
        "khóa lạ ở gốc": {**DOCUMENT, "branch": "x"},
        "thiếu khóa gốc": {key: value for key, value in DOCUMENT.items() if key != "thresholds"},
        "khóa lạ trong thresholds": {**DOCUMENT, "thresholds": {**DOCUMENT["thresholds"], "courtId": 3}},
        "khóa lạ ở ca": with_case(note="x"),
        "khóa lạ trong customer": with_case(customer__courtId=12),
        "khóa lạ trong history": with_case(customer__history__Visits=1),
        "khóa lạ trong reservation": with_case(reservation__createdAtEpoch=1_766_000_000),
        "khóa lạ trong base": with_case(base__branch=3),
        "khóa lạ trong expected": with_case(expected__bookingId="x"),
        "thiếu customer": {**DOCUMENT, "cases": [{key: value for key, value in item.items() if key != "customer"}]},
        "UUID": with_case(customer__tier="a1b2c3d4-0000-4000-8000-000000000001"),
        "email": with_case(persona="khach@example.com"),
        "ngày ISO": with_case(group="2026-03-01"),
        "ngày dd/MM/yyyy": with_case(group="01/03/2026"),
        "ngày YYYYMMDD": with_case(group="20260301"),
        "số điện thoại": with_case(group="0912345678"),
        "chuỗi số giống epoch": with_case(reservation__totalPrice="1766000000"),
        "số giống epoch": with_case(reservation__leadMinutes=1_766_000_000),
        "bộ đếm vượt mức chặn": with_case(customer__history__Completed=11),
        "bộ đếm kiểu bool": with_case(customer__history__NoShow=True),
        "lead không phải mốc ô": with_case(reservation__leadMinutes=1440),
        "tiền không bội số": with_case(reservation__totalPrice="69000"),
        "nền không theo hạng": with_case(base__rate="0.3"),
        "kỳ vọng lệch": with_case(expected__rate="0.9999"),
        "replayableBookings khác số ca": {**DOCUMENT, "replayableBookings": len(DOCUMENT["cases"]) + 1},
        "không phải object": [],
    }


def test_coarse_events_use_relative_whole_days_and_stop_at_capped_counter():
    requested = "2026-11-18T09:15:00+07:00"
    events = [{"type": "NO_SHOW", "occurredAt": "2026-11-18T09:14:00+07:00"}, {"type": "COMPLETED", "occurredAt": "2026-11-16T02:15:00Z"},
              {"type": "NO_SHOW", "occurredAt": "2026-10-01T09:15:00+07:00"}, {"type": "COMPLETED", "occurredAt": "2026-09-01T09:15:00+07:00"}]

    assert real.coarse_events(requested, events, rv.history(completed=5, no_show=2)) == (("NO_SHOW", 1), ("COMPLETED", 2), ("NO_SHOW", 48), ("COMPLETED", 78))
    assert real.coarse_events(requested, events, rv.history(completed=5, no_show=1)) == (("NO_SHOW", 1), ("COMPLETED", 2))
    assert real.coarse_events(requested, [], rv.history(no_show=1)) == ()


def test_build_replay_adds_event_twins_with_relative_ages_only():
    timed = [item for item in DOCUMENT["cases"] if item["id"].startswith("replay-ev-")]

    assert timed
    for item in timed:
        assert item["customer"]["events"] and all(set(event) == {"type", "ageMinutes"} and event["ageMinutes"] % rv.DAY == 0
                                                  for event in item["customer"]["events"])
        assert item["expected"]["path"] != "scored" or "decay" in item["expected"]


def _timed_planted():
    item = next(case for case in DOCUMENT["cases"] if case["id"].startswith("replay-ev-"))
    plain = next(case for case in DOCUMENT["cases"] if not case["id"].startswith("replay-ev-"))

    def with_events(events, target=item):
        bad = copy.deepcopy(target)
        bad["customer"]["events"] = events
        cases = [bad] if target is plain else [plain, bad]
        return {**DOCUMENT, "replayableBookings": 1, "cases": cases}  # một ca thường ⇒ chỉ lỗi cài vào mới làm hỏng file

    first = item["customer"]["events"][0]
    return {
        "tuổi không bội số ngày": with_events([{**first, "ageMinutes": first["ageMinutes"] + 1}]),
        "tuổi 0": with_events([{**first, "ageMinutes": 0}]),
        "tuổi quá 10 năm": with_events([{**first, "ageMinutes": 3651 * rv.DAY}]),
        "loại lạ": with_events([{**first, "type": "VISIT"}]),
        "khóa lạ trong sự kiện": with_events([{**first, "occurredAt": "x"}]),
        "sai thứ tự": with_events([{**first, "type": "COMPLETED", "ageMinutes": 9 * rv.DAY}, {**first, "type": "COMPLETED", "ageMinutes": 2 * rv.DAY}]),
        "vượt bộ đếm": with_events([{"type": "NO_SHOW", "ageMinutes": (index + 1) * rv.DAY} for index in range(real.COUNTER_CAP + 1)]),
        "quá 20 sự kiện": with_events([{"type": "COMPLETED", "ageMinutes": rv.DAY}] * 21),
        "danh sách rỗng": with_events([]),
        "ca thường có sự kiện": with_events([first], target=plain),
    }


def test_replay_problems_detects_bad_events():
    item = next(case for case in DOCUMENT["cases"] if case["id"].startswith("replay-ev-"))
    plain = next(case for case in DOCUMENT["cases"] if not case["id"].startswith("replay-ev-"))
    assert real.replay_problems({**DOCUMENT, "replayableBookings": 1, "cases": [plain, item]}) == []  # khung sạch, chỉ lỗi cài vào làm đỏ
    for label, bad in _timed_planted().items():
        assert real.replay_problems(bad), label


def test_replay_problems_detects_every_planted_violation_without_raising():
    assert real.replay_problems(DOCUMENT) == []
    for label, bad in _planted().items():
        assert real.replay_problems(bad), label


def test_replay_problems_flags_identifier_like_strings_by_pattern_even_in_comment():
    planted = (("UUID", "a1b2c3d4-0000-4000-8000-000000000001"), ("email", "khach@example.com"), ("ngày", "2026-03-01"), ("ngày", "01/03/2026"),
               ("ngày", "20260301"), ("số điện thoại", "0912345678"), ("số điện thoại", "+84912345678"), ("epoch / id số", "1766000000"))
    for label, text in planted:
        problems = real.replay_problems({**DOCUMENT, "_comment": f"ghi chú {text} cuối"})
        assert any(problem.startswith(f"chuỗi giống {label}:") for problem in problems), (label, text)
    assert any(problem.startswith("số giống epoch / id") for problem in real.replay_problems(_planted()["số giống epoch"]))


def test_refresh_document_recomputes_expectations_from_file_inputs(tmp_path):
    stale = copy.deepcopy(DOCUMENT)
    for item in stale["cases"]:
        item["expected"] = {**item["expected"], "rate": "0.9999"}
    stale["cases"][0]["expected"].pop("riskRate")  # lược đồ cũ
    path = tmp_path / "replay.json"
    path.write_text(rv.render(stale), encoding="utf-8")

    assert real.replay_problems(stale) and any(real.REFRESH_COMMAND in problem for problem in real.replay_problems(stale))
    assert not real.sync(path, check=True)
    assert real.sync(path, refresh=True)
    assert json.loads(path.read_text(encoding="utf-8")) == DOCUMENT
    assert real.sync(path, check=True)


def test_sync_refuses_bad_inputs_and_reports_missing_file(tmp_path, capsys):
    path = tmp_path / "replay.json"
    assert not real.sync(path, check=True)
    assert "THIẾU" in capsys.readouterr().err

    bad = _planted()["khóa lạ trong customer"]
    path.write_text(rv.render(bad), encoding="utf-8")
    assert not real.sync(path, refresh=True)
    assert json.loads(path.read_text(encoding="utf-8")) == bad  # không ghi đè khi đầu vào sai


def test_sync_from_csv_writes_clean_file(tmp_path):
    path = tmp_path / "replay.json"
    assert real.sync(path, csv_path=SAMPLE_CSV)
    assert json.loads(path.read_text(encoding="utf-8")) == DOCUMENT


def test_replay_base_rates_follow_default_tier_rates_in_appsettings():
    default = json.loads(rv.APPSETTINGS.read_text(encoding="utf-8"))["Tadss"]["Strategies"]["Default"]
    keys = {"STANDARD": "Standard", "SILVER": "Silver", "GOLD": "Gold", "PLATINUM": "Premium", "DIAMOND": "Premium"}

    assert {tier: Decimal(rate) for tier, rate in real.TIER_BASE_RATES.items()} == \
        {tier: Decimal(str(default[f"{key}DepositRate"])) for tier, key in keys.items()}


def test_committed_replay_file_is_anonymous_coarse_and_matches_recomputation():
    document = json.loads(rv.REPLAY_OUTPUT.read_text(encoding="utf-8"))

    assert real.replay_problems(document) == []
    plain = [item for item in document["cases"] if not item["id"].startswith("replay-ev-")]
    timed = [item for item in document["cases"] if item["id"].startswith("replay-ev-")]
    assert len(plain) == document["replayableBookings"] > 500
    assert len(timed) > 200 and all(item["customer"]["events"] for item in timed)
