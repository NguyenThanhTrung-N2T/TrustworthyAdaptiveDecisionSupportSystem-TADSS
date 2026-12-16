"""Test của `replay.py` (G-F 6D-C) bằng dữ liệu giả, không cần deploy: vai PRIMARY / SHADOW theo `--phase`, kỳ vọng offline, vi phạm theo vai
(khớp luật cảnh báo P6-88), khách sạch ở giai đoạn PRIMARY, file tạm trong container bị xóa (M4), phản hồi không phải JSON (M10), so cấu hình image (M5).
Chạy: python -m pytest -q perf/evidence/6D-C-20261215
"""
import datetime as dt
import hashlib
import importlib.util
import json
import os
import pathlib
import shutil
import subprocess

import pytest

HERE = pathlib.Path(__file__).resolve().parent
_spec = importlib.util.spec_from_file_location("gf_replay", HERE / "replay.py")
gf = importlib.util.module_from_spec(_spec)
_spec.loader.exec_module(gf)

NOW = dt.datetime(2026, 12, 15, 8, 0, tzinfo=dt.timezone.utc)
DAY = 1440
BASE_RATE = "0.5"


def body(**history):
    counts = {"Completed": 0, "NoShow": 0, "Cancelled": 0, "LateCancelled": 0, "PaymentExpired": 0, **history}
    events = [{"type": "NO_SHOW", "ageMinutes": 3 * DAY}] if counts["NoShow"] else []
    case = {"customer": {"guest": False, "tier": "STANDARD", "history": counts, "events": events},
            "reservation": {"leadMinutes": 3000, "totalPrice": "200000", "currency": "VND"}}
    return gf.vector_body(case, NOW)


def row(role, strategy, rate, reason, status="APPROVED", fallback=False):
    return {"role": role, "decisionId": f"{role}-id", "strategyName": strategy, "strategyVersion": "x", "strategyStatus": status, "status": status,
            "rate": rate, "reasonCode": reason, "executionType": "FALLBACK" if fallback else "AUTOMATED", "fallbackUsed": fallback,
            "executionTimeMs": 1, "requestHash": "hash", "createdAt": "2026-12-15T08:00:00Z"}


def job(request, expected=None, job_set="vector-ev"):
    return {"set": job_set, "id": "b-1", "original": "case", "body": request, "primaryExpected": expected, "error": None}


@pytest.fixture(scope="module")
def config():
    params, tables, thresholds = gf.rv.load_config()
    return (params, tables, thresholds, gf.rtime.half_life_days(gf.rv.APPSETTINGS)), tables["smashcourt-v1"].loss_counters


@pytest.fixture(scope="module")
def raised_rate(config):
    """Mức RiskAdjusted tính offline cho khách 1 lần không đến với nền Default APPROVED 50 % (điều kiện tiên quyết: bị nâng)."""
    expected = gf.shadow_expected(gf.offline_input(body(Completed=1, NoShow=1)), row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER"), config[0])
    assert expected["raised"] and expected["status"] == "APPROVED"
    return expected["rate"]


def test_roles_shadow_phase_alwaysDefaultPrimaryRiskShadow(config):
    _, loss = config
    for request in (body(), body(NoShow=1), body(Cancelled=2)):
        assert gf.roles(request, "shadow", loss) == (gf.DEFAULT, gf.RISK)


def test_roles_primary_phase_onlyLossCountersRouteToRiskAdjusted(config):
    _, loss = config
    assert gf.roles(body(NoShow=1), "primary", loss) == (gf.RISK, gf.DEFAULT)
    assert gf.roles(body(LateCancelled=1), "primary", loss) == (gf.RISK, gf.DEFAULT)
    # Hủy sớm, hết hạn thanh toán không là thiệt hại; vãng lai và không lịch sử là sạch: không có bản SHADOW
    assert gf.roles(body(Cancelled=3, PaymentExpired=2, Completed=4), "primary", loss) == (gf.DEFAULT, None)
    guest = body(NoShow=1)
    guest["customer"]["isGuest"] = True
    assert gf.roles(guest, "primary", loss) == (gf.DEFAULT, None)
    no_history = body()
    no_history["customer"]["history"] = None
    assert gf.roles(no_history, "primary", loss) == (gf.DEFAULT, None)


@pytest.mark.parametrize("primary, shadow, result, violation", [
    (gf.DEFAULT, gf.RISK, "lower", True),
    (gf.DEFAULT, gf.RISK, "higher", False),
    (gf.RISK, gf.DEFAULT, "higher", True),
    (gf.RISK, gf.DEFAULT, "lower", False),
    (gf.RISK, gf.DEFAULT, "status_changed", True),
    (gf.DEFAULT, gf.RISK, "status_changed", True),
    (gf.RISK, gf.DEFAULT, "not_comparable", False),
    (gf.DEFAULT, gf.RISK, "equal", False),
])
def test_is_violation_followsDefaultRole(primary, shadow, result, violation):
    assert gf.is_violation({"strategyName": primary}, {"strategyName": shadow}, result) is violation


def test_check_primaryPhaseRaisedAdverse_passesWithLowerComparison(config, raised_rate):
    rows = [row("PRIMARY", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT"), row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")]

    result = gf.check(job(body(Completed=1, NoShow=1)), rows, "primary", *config)

    assert result["issues"] == []
    assert result["comparison"] == "lower"  # Default (shadow) thấp hơn mức đã nâng: bình thường ở giai đoạn PRIMARY
    assert result["raised"] is True and result["adverse"] is True


def test_check_primaryPhaseRiskBelowDefault_isHigherViolation(config):
    rows = [row("PRIMARY", gf.RISK, "0.4", "RISK_ADJUSTED_DEPOSIT"), row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")]

    result = gf.check(job(body(Completed=1, NoShow=1)), rows, "primary", *config)

    assert result["comparison"] == "higher"
    assert "violation-higher" in result["issues"] and "primary-offline-mismatch" in result["issues"]


def test_check_shadowPhaseSameDecisions_passesWithHigherComparison(config, raised_rate):
    rows = [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER"), row("SHADOW", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT")]

    result = gf.check(job(body(Completed=1, NoShow=1)), rows, "shadow", *config)

    assert result["issues"] == []
    assert result["comparison"] == "higher"


def test_check_shadowPhaseRiskLowered_isLowerViolation(config):
    rows = [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER"), row("SHADOW", gf.RISK, "0.4", "RISK_ADJUSTED_DEPOSIT")]

    result = gf.check(job(body(Completed=1, NoShow=1)), rows, "shadow", *config)

    assert "violation-lower" in result["issues"] and "shadow-offline-mismatch" in result["issues"]


def test_check_primaryPhaseCleanCustomer_defaultWithoutShadow(config):
    clean = job(body(Completed=3, Cancelled=1))

    ok = gf.check(clean, [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER")], "primary", *config)
    routed = gf.check(clean, [row("PRIMARY", gf.RISK, BASE_RATE, "TIER")], "primary", *config)
    extra_shadow = gf.check(clean, [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER"), row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")], "primary", *config)

    assert ok["issues"] == [] and "comparison" not in ok and ok["adverse"] is False
    assert routed["issues"] == ["primary-not-default"]  # khách sạch không được đi RiskAdjusted
    assert extra_shadow["issues"] == ["pairing"]


def test_check_primaryPhaseAdverseWithoutShadow_isPairingAndFallbackFlagged(config, raised_rate):
    adverse = job(body(Completed=1, NoShow=1))

    missing = gf.check(adverse, [row("PRIMARY", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT")], "primary", *config)
    fallback = gf.check(adverse, [row("PRIMARY", gf.RISK, "1", "FALLBACK_STRATEGY_EXCEPTION", fallback=True),
                                  row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")], "primary", *config)

    assert missing["issues"] == ["pairing"]
    assert "primary-not-risk-adjusted" in fallback["issues"]
    assert fallback["comparison"] == "not_comparable" and not any(issue.startswith("violation-") for issue in fallback["issues"])


def test_check_storedSet_comparesTheDefaultRowOfEachPhase(config, raised_rate):
    expected = {"status": "APPROVED", "rate": "0.3", "reasonCode": "TIER"}  # quyết định Default đã lưu khác bản Default nhận được
    adverse = job(body(Completed=1, NoShow=1), expected=expected, job_set="stored")

    primary_phase = gf.check(adverse, [row("PRIMARY", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT"),
                                       row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")], "primary", *config)
    shadow_phase = gf.check(adverse, [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER"),
                                      row("SHADOW", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT")], "shadow", *config)

    assert primary_phase["issues"] == ["shadow-default-changed"]
    assert shadow_phase["issues"] == ["primary-changed"]


def test_summarize_primaryPhase_passOnlyWhenEveryCheckHolds(config, raised_rate):
    adverse, clean = job(body(Completed=1, NoShow=1)), job(body(Completed=3))
    good = [gf.check(adverse, [row("PRIMARY", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT"), row("SHADOW", gf.DEFAULT, BASE_RATE, "TIER")],
                     "primary", *config),
            gf.check(clean, [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER")], "primary", *config)]
    bad = [good[0], gf.check(clean, [row("PRIMARY", gf.RISK, BASE_RATE, "TIER")], "primary", *config)]

    summary = gf.summarize([adverse, clean], good, "primary", "p-", 1.0)
    failed = gf.summarize([adverse, clean], bad, "primary", "p-", 1.0)

    assert summary["pass"] is True
    assert (summary["adverse"], summary["riskExpected"], summary["riskOfflineMatch"], summary["comparisons"]) == (1, 1, 1, {"lower": 1})
    assert "shadowOfflineMatch" not in summary
    assert failed["pass"] is False and failed["strategyFailed"] == 1


def test_summarize_shadowPhase_keepsKeysOfTheStoredRun(config, raised_rate):
    adverse = job(body(Completed=1, NoShow=1))
    results = [gf.check(adverse, [row("PRIMARY", gf.DEFAULT, BASE_RATE, "TIER"), row("SHADOW", gf.RISK, raised_rate, "RISK_ADJUSTED_DEPOSIT")],
                        "shadow", *config)]

    summary = gf.summarize([adverse], results, "shadow", "s-", 1.0)

    assert summary["pass"] is True
    assert (summary["shadowOfflineMatch"], summary["shadowFailed"], summary["primaryUnchanged"]) == (1, 0, 0)


def test_parseArgs_defaultsToShadowAndRejectsUnknownPhase(tmp_path):
    assert gf.parse_args([str(tmp_path)]).phase == "shadow"
    assert gf.parse_args([str(tmp_path), "--phase", "primary"]).phase == "primary"
    with pytest.raises(SystemExit):
        gf.parse_args([str(tmp_path), "--phase", "both"])


def test_post_nonJsonResponse_isErrorOfThatRequest(monkeypatch):
    monkeypatch.setattr(gf.subprocess, "run", lambda *a, **k: subprocess.CompletedProcess(a, 0, stdout="<html>", stderr=""))

    assert gf.post({"x": 1}, "c") == (None, "phản hồi không phải JSON")


def test_imageConfigProblem_comparesImageHashWithCheckout(monkeypatch):
    local = gf.file_sha256(gf.rv.APPSETTINGS)
    answers = {"same": subprocess.CompletedProcess([], 0, stdout=f"{local}  /app/appsettings.json\n", stderr=""),
               "other": subprocess.CompletedProcess([], 0, stdout=f"{'0' * 64}  /app/appsettings.json\n", stderr=""),
               "missing": subprocess.CompletedProcess([], 1, stdout="", stderr="No such container")}
    for name, answer in answers.items():
        monkeypatch.setattr(gf.subprocess, "run", lambda *a, answer=answer, **k: answer)
        problem = gf.image_config_problem()
        assert (problem is None) is (name == "same"), name


def test_fileSha256_ignoresCrlf(tmp_path):
    lf, crlf = tmp_path / "lf.json", tmp_path / "crlf.json"
    lf.write_bytes(b'{\n "a": 1\n}\n')
    crlf.write_bytes(b'{\r\n "a": 1\r\n}\r\n')
    assert gf.file_sha256(lf) == gf.file_sha256(crlf) == hashlib.sha256(b'{\n "a": 1\n}\n').hexdigest()


def test_postScript_neverLeavesTheBodyOnDisk():
    assert "/tmp/6dc-g-f.json" not in gf.POST
    assert "mktemp" in gf.POST and "trap 'rm -f \"$body\"' EXIT" in gf.POST


@pytest.mark.skipif(shutil.which("sh") is None, reason="cần sh (POSIX) để chạy lệnh gửi")
@pytest.mark.parametrize("wget_status", [0, 1])
def test_postScript_removesTempFileAfterSuccessOrFailure(tmp_path, wget_status):
    """Chạy đúng lệnh `sh -c POST` với `wget` giả: body tới được `--post-file`, sau lệnh (thành công hay lỗi) thư mục tạm trống."""
    bin_dir, tmp_dir = tmp_path / "bin", tmp_path / "tmp"
    bin_dir.mkdir()
    tmp_dir.mkdir()
    fake = bin_dir / "wget"
    fake.write_text('#!/bin/sh\nfor arg in "$@"; do case "$arg" in --post-file=*) cat "${arg#--post-file=}";; esac; done\n'
                    f"exit {wget_status}\n", encoding="utf-8", newline="\n")
    fake.chmod(0o755)
    env = dict(os.environ, PATH=f"{bin_dir}{os.pathsep}{os.environ.get('PATH', '')}", TMPDIR=str(tmp_dir),
               TadssConfig__ApiKey="k", TadssConfig__BaseUrl="http://tadss/")
    payload = json.dumps({"reservationId": "r"})

    result = subprocess.run([shutil.which("sh"), "-c", gf.POST, "sh", "idem", "corr"], input=payload, capture_output=True, text=True, env=env)

    assert result.returncode == wget_status
    assert result.stdout == payload
    assert list(tmp_dir.iterdir()) == []
