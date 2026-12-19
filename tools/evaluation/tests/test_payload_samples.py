"""Bộ sinh payload của k6 (lib/payload.js): mẫu hợp lệ theo JSON schema v3 và phủ mọi ô của bảng trộn. Cần k6 (binary hoặc image grafana/k6); không có thì bỏ qua."""
import json
import shutil
import subprocess
import tempfile
from datetime import datetime, timedelta, timezone
from pathlib import Path

import pytest
from jsonschema import Draft202012Validator, FormatChecker

from evaluator import d2

LOAD_DIR = Path(__file__).resolve().parents[3] / "tests" / "load"
SCHEMA = json.loads((Path(__file__).resolve().parents[3] / "docs" / "contracts" / "schemas" / "v3" / "decision-request.schema.json").read_text(encoding="utf-8"))
SAMPLES = 500
K6_IMAGE = "grafana/k6:2.3.0"
REQUIRED_CELLS = {
    "PEAK_WEEKDAY", "OFFPEAK_WEEKDAY", "PEAK_WEEKEND", "OFFPEAK_WEEKEND",
    "GUEST", "STANDARD", "SILVER", "GOLD", "PLATINUM", "DIAMOND",
    "NORMAL", "HIGH_VALUE", "ONE", "TWO", "THREE",
}


def _generate_samples(count: int, script: str = "lt01.js", env: dict[str, str] | None = None) -> list[dict]:
    """Sinh `count` payload bằng kịch bản `script` (SAMPLE_ONLY: chỉ in, không gửi); `env` là biến môi trường thêm cho k6 (ví dụ VARIANT của sp11.js)."""
    flags = [arg for key, value in {"SAMPLE_ONLY": str(count), **(env or {})}.items() for arg in ("-e", f"{key}={value}")]
    with tempfile.TemporaryDirectory() as tmp:
        out = Path(tmp) / "samples.log"
        if shutil.which("k6"):
            command = ["k6", "run", *flags, "--console-output", str(out), "--quiet", str(LOAD_DIR / "scenarios" / script)]
        elif shutil.which("docker"):
            command = [
                "docker", "run", "--rm", "-v", f"{LOAD_DIR}:/load:ro", "-v", f"{tmp}:/out", "-w", "/load", K6_IMAGE,
                "run", *flags, "--console-output", "/out/samples.log", "--quiet", f"scenarios/{script}",
            ]
        else:
            pytest.skip("cần k6 (binary hoặc docker) để sinh mẫu payload")
        completed = subprocess.run(command, capture_output=True, text=True, check=False, timeout=300)
        if completed.returncode != 0:
            pytest.skip(f"không chạy được k6 ({completed.returncode}): {completed.stderr[:200]}")
        return [entry for entry in d2.read_entries(out) if "body" in entry]


@pytest.fixture(scope="module")
def samples() -> list[dict]:
    return _generate_samples(SAMPLES)


def test_payload_samples_valid_schema(samples: list[dict]) -> None:
    assert len(samples) == SAMPLES
    validator = Draft202012Validator(SCHEMA, format_checker=FormatChecker())
    invalid = [(index, [error.message for error in validator.iter_errors(sample["body"])][:2]) for index, sample in enumerate(samples)]
    assert [item for item in invalid if item[1]] == [], "mọi mẫu phải hợp lệ schema v3"


def test_payload_play_times_are_in_the_future_and_items_valid(samples: list[dict]) -> None:
    now = datetime.now(timezone.utc)
    for sample in samples:
        body = sample["body"]
        requested = datetime.fromisoformat(body["requestedAt"])
        assert abs(requested - now) < timedelta(minutes=5), "requestedAt là thời điểm sinh"
        for item in body["items"]:
            start, end = datetime.fromisoformat(item["startTime"]), datetime.fromisoformat(item["endTime"])
            assert start - requested >= timedelta(days=6), "thời gian chơi đủ xa để cửa sổ duyệt tồn tại"
            assert timedelta(minutes=30) <= end - start <= timedelta(minutes=720), "thời lượng item trong giới hạn P-01"
        assert len({item["resourceId"] for item in body["items"]}) == len(body["items"]), "mỗi item một sân khác nhau"
        assert body["totalPrice"] == sum(item["price"] for item in body["items"])
    assert len({sample["body"]["reservationId"] for sample in samples}) == SAMPLES, "mỗi payload một đơn mới"


def test_payload_mix_covers_every_cell(samples: list[dict]) -> None:
    seen = {cell for sample in samples for cell in sample["cells"]}
    assert REQUIRED_CELLS <= seen, f"thiếu ô: {sorted(REQUIRED_CELLS - seen)}"
    for sample in samples:
        body = sample["body"]
        if "HIGH_VALUE" in sample["cells"]:
            assert body["totalPrice"] > 2_000_000
        else:
            assert body["totalPrice"] <= 2_000_000
        if "GUEST" in sample["cells"]:
            assert body["customer"]["isGuest"] is True and "customerId" not in body["customer"]
        local_start = datetime.fromisoformat(body["items"][0]["startTime"])
        weekend = local_start.weekday() >= 5
        assert ("PEAK_WEEKEND" in sample["cells"] or "OFFPEAK_WEEKEND" in sample["cells"]) == weekend, "nhãn ô khớp thứ trong tuần theo giờ chi nhánh"


# ── SP-11 (tests/load/scenarios/sp11.js): ba biến thể lịch sử khách trên cùng bộ sinh ─────────────────
SP11_SAMPLES = 400
ADVERSE_COUNTERS = ("noShowCount", "lateCancelledCount")
EVENT_COUNTERS = {
    "COMPLETED": "completedCount", "NO_SHOW": "noShowCount", "LATE_CANCELLED": "lateCancelledCount",
    "CANCELLED": "cancelledCount", "PAYMENT_EXPIRED": "paymentExpiredCount",
}


@pytest.fixture(scope="module", params=["real", "all-adverse", "events20"])
def sp11_samples(request: pytest.FixtureRequest) -> tuple[str, list[dict]]:
    return request.param, _generate_samples(SP11_SAMPLES, "sp11.js", {"VARIANT": request.param})


def _adverse(customer: dict) -> bool:
    return not customer["isGuest"] and sum(customer["history"].get(counter) or 0 for counter in ADVERSE_COUNTERS) > 0


def test_sp11_samples_valid_schema_and_fresh(sp11_samples: tuple[str, list[dict]]) -> None:
    variant, samples = sp11_samples
    assert len(samples) == SP11_SAMPLES
    validator = Draft202012Validator(SCHEMA, format_checker=FormatChecker())
    invalid = [(index, [error.message for error in validator.iter_errors(sample["body"])][:2]) for index, sample in enumerate(samples)]
    assert [item for item in invalid if item[1]] == [], f"mọi mẫu {variant} phải hợp lệ schema v3"
    assert len({sample["body"]["reservationId"] for sample in samples}) == SP11_SAMPLES, "mỗi payload một đơn mới"
    for sample in samples:
        body = sample["body"]
        assert body["channel"] == ("WALK_IN" if body["customer"]["isGuest"] else "ONLINE")


def test_sp11_adverse_label_matches_history(sp11_samples: tuple[str, list[dict]]) -> None:
    variant, samples = sp11_samples
    for sample in samples:
        customer = sample["body"]["customer"]
        label = sample["cells"][-1]
        expected = "GUEST" if customer["isGuest"] else ("ADVERSE" if _adverse(customer) else "CLEAN")
        assert label == expected, f"{variant}: nhãn {label} lệch lịch sử"
    labels = [sample["cells"][-1] for sample in samples]
    if variant == "real":
        members = [label for label in labels if label != "GUEST"]
        share = members.count("ADVERSE") / len(members)
        assert 0.19 <= share <= 0.35, f"tỷ lệ khách có thiệt hại {share:.2f} lệch xa 0,27"
        assert "GUEST" in labels, "hỗn hợp thật giữ khách vãng lai của bảng trộn LT-01"
    else:
        assert set(labels) == {"ADVERSE"}, f"{variant}: mọi khách phải có thiệt hại"


def test_sp11_events20_respects_runtime_rules(sp11_samples: tuple[str, list[dict]]) -> None:
    variant, samples = sp11_samples
    for sample in samples:
        body = sample["body"]
        events = body["customer"].get("history", {}).get("events")
        if variant != "events20":
            assert events is None, f"{variant} không gửi sự kiện"
            continue
        assert len(events) == 20, "đủ 20 sự kiện (tối đa của contract)"
        requested = datetime.fromisoformat(body["requestedAt"])
        times = [datetime.fromisoformat(event["occurredAt"]) for event in events]
        assert times == sorted(times, reverse=True), "mới nhất trước"
        assert all(time < requested for time in times), "mọi sự kiện trước lúc gửi"
        assert datetime.fromisoformat(body["customer"]["memberSince"]) < times[-1]
        history = body["customer"]["history"]
        for kind, counter in EVENT_COUNTERS.items():
            assert sum(event["type"] == kind for event in events) <= history[counter], f"số sự kiện {kind} vượt {counter}"
