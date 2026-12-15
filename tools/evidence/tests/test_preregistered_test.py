"""Script mở tập kiểm tra một lần (T11 viết, T12 chạy; plan Mục 4.2, Mục 5 ý 6): chỉ script này truyền `open_test_set=True`, cấu hình phải đúng bộ đăng ký,
chạy khô không đọc dataset, khóa chống chạy lần hai, chạy lại phải có lý do và nhật ký, bảng học lại phải trùng bảng deploy. Dữ liệu giả, không
đọc `hotels.csv` và không đọc dải kiểm tra thật."""
import hashlib
import json
import re
from pathlib import Path

import pytest

from evidence import preregistered_test as pt
from evidence import risk_selection as rs
from evidence import risk_table as rt
from evidence.tests.test_risk_selection import synthetic

TOOLS = Path(__file__).resolve().parents[2]


def test_only_this_script_opens_the_test_set():
    call = re.compile(r"[,(]\s*open_test_set\s*=\s*True")  # lời gọi thật, không tính câu trong docstring
    offenders = [path.relative_to(TOOLS).as_posix() for path in TOOLS.rglob("*.py") if "tests" not in path.parts and call.search(path.read_text(encoding="utf-8"))]
    assert offenders == ["evidence/preregistered_test.py"]


def test_registered_set_is_in_grid_and_matches_committed_appsettings():
    assert pt.PREREGISTERED_SET in dict(rs.GRID)
    assert pt.configuration_problems(pt.APPSETTINGS) == []


def _appsettings(tmp_path, rows, **override):
    """appsettings tạm: tham số đã đăng ký (đè được) và `hotel-v1` = bảng học lại từ dữ liệu giả."""
    table = rt.table_document(rt.learn_table(rt.training_rows(rows, rt.TEST_START - rt.GRACE, rt.RULE_NEW), "hotel-v1"))
    section = {key: float(value) for key, value in rs.params_document(pt.PARAMS).items()} | override | {"Tables": {"hotel-v1": table}}
    path = tmp_path / "appsettings.json"
    path.write_text(json.dumps({"Tadss": {"Strategies": {"RiskAdjusted": section}}}), encoding="utf-8")
    return path


@pytest.fixture
def fake_data(monkeypatch):
    rows = synthetic()
    calls = []

    def load(path):
        calls.append(path)
        return "sha-gia", rows, {"kept": len(rows)}

    monkeypatch.setattr(pt, "load_bookings", load)
    monkeypatch.setattr(pt, "ITERATIONS", 20)
    monkeypatch.setattr(pt, "evaluate_test_set", lambda bookings, iterations=20: rs.evaluate(bookings, *pt.TEST_RANGE, pt.PARAMS, iterations=iterations, open_test_set=True))
    return rows, calls


def _run(tmp_path, settings, *extra):
    return pt.main(["--hotel-csv", str(tmp_path / "khong-co.csv"), "--out", str(tmp_path / "out"), "--appsettings", str(settings), *extra])


def test_configuration_mismatch_stops_before_reading_data(tmp_path, fake_data):
    rows, calls = fake_data
    assert _run(tmp_path, _appsettings(tmp_path, rows, PLo=0.11)) == 2
    assert calls == [] and not (tmp_path / "out").exists()


def test_dry_run_never_reads_dataset(tmp_path, fake_data, capsys):
    rows, calls = fake_data
    assert _run(tmp_path, _appsettings(tmp_path, rows), "--dry-run") == 0
    assert calls == [] and "CHẠY KHÔ" in capsys.readouterr().out and not (tmp_path / "out").exists()


def test_real_run_writes_result_once_and_refuses_second_run(tmp_path, fake_data, capsys):
    rows, calls = fake_data
    settings = _appsettings(tmp_path, rows)
    assert _run(tmp_path, settings) == 0
    result_path = tmp_path / "out" / pt.RESULT
    document = json.loads(result_path.read_text(encoding="utf-8"))
    assert document["result"]["range"] == [rt.TEST_START.isoformat(), rt.TEST_END.isoformat()]
    assert document["preregistration"]["set"] == pt.PREREGISTERED_SET and document["preregistration"]["script_sha256"] == pt.script_sha256()
    assert document["result"]["verdict"]["code"] in {"INSUFFICIENT_SAMPLE", "WORSE", "BETTER", "NOT_PROVEN"}
    digest = (tmp_path / "out" / (pt.RESULT + ".sha256")).read_text(encoding="utf-8").split()[0]
    assert digest == hashlib.sha256(result_path.read_bytes()).hexdigest()
    assert "Kết luận" in capsys.readouterr().out

    assert _run(tmp_path, settings) == 3 and len(calls) == 1  # khóa: không đọc lại dữ liệu
    assert _run(tmp_path, settings, "--force-rerun") == 2  # thiếu lý do
    assert _run(tmp_path, settings, "--force-rerun", "--reason", "thử lại sau sự cố máy") == 0
    log = [json.loads(line) for line in (tmp_path / "out" / pt.LOG).read_text(encoding="utf-8").splitlines()]
    assert len(log) == 1 and log[0]["reason"] == "thử lại sau sự cố máy" and log[0]["previous_sha256"] == digest
    assert len(list((tmp_path / "out").glob("result.*.json"))) == 1


def test_table_mismatch_stops_before_metrics(tmp_path, fake_data, monkeypatch):
    rows, _ = fake_data
    settings = _appsettings(tmp_path, rows)
    document = json.loads(settings.read_text(encoding="utf-8"))
    document["Tadss"]["Strategies"]["RiskAdjusted"]["Tables"]["hotel-v1"]["Root"]["K"] += 1
    settings.write_text(json.dumps(document), encoding="utf-8")
    monkeypatch.setattr(pt, "evaluate_test_set", lambda *_args, **_kwargs: pytest.fail("không được tính chỉ số khi bảng lệch"))
    assert _run(tmp_path, settings) == 2 and not (tmp_path / "out" / pt.RESULT).exists()
