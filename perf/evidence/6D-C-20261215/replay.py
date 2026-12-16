"""G-F của Epic 6D-C (T17, plan `spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md` Mục 4.1): phát lại ≥ 300 yêu cầu v3 trên bản deploy ở giai đoạn shadow
(Default là chính, `RiskAdjustedDecisionStrategy` chạy shadow mọi request) rồi kiểm từng cặp PRIMARY / SHADOW trong database `tadss` (chỉ SELECT).

Hai bộ yêu cầu:
- **A (`stored`)**: 255 quyết định thật của `DefaultDecisionStrategy` 2.2.0 tạo trước đợt A (cùng tập OPS-11 / R1: PRIMARY không fallback, `created_at <
  2026-12-08`, `correlation_id NOT LIKE '6d-%'`), dời giờ chơi và `requestedAt` cùng một bội số 7 ngày như `6D-R1-20261211/replay.py`. Yêu cầu cũ không
  có sự kiện có ngày (chỉ bộ đếm). PRIMARY phải khớp quyết định Default đã lưu.
- **B (`vector-ev`)**: 340 ca `replay-ev-*` của `tests/TADSS.UnitTests/TestData/RiskAdjustedReplayVectors.json` (đơn thật đã ẩn danh, làm thô, **có sự kiện
  có ngày**), dựng thành request v3: `requestedAt` = lúc chạy, một item bắt đầu sau `leadMinutes`, dài 1 giờ, giá = tổng tiền, sự kiện `occurredAt` =
  `requestedAt` − tuổi, chi nhánh giả cố định (không đụng chi nhánh thật).

Mỗi lời gọi gửi từ BÊN TRONG container `smashcourt-be` bằng BaseUrl và khóa API của BE (khóa không ra khỏi container, không in), `correlation_id`
`6dc-g-f-<lượt>-<bộ>-<số>`, khóa idempotency mới, theo nhịp ≤ `RATE` yêu cầu/giây (hàng đợi shadow `QueueCapacity` 256 trong bộ nhớ).
Kỳ vọng SHADOW tính offline bằng `tools/evidence` (`risk_vectors.expected`, cùng `appsettings.json` của image) với **nền = quyết định PRIMARY thật của cùng
request** (`strategy_status`, mức cọc): RiskAdjusted chỉ chỉnh quyết định Default nền nên đây là phép tính lại đúng của strategy trên cùng đầu vào.
So sánh song song theo P6-88 (`higher` / `equal` / `lower` / `status_changed` / `not_comparable`); vi phạm = `lower` hoặc `status_changed`.

`--phase primary` (review cuối 6D-C, I3; dùng cho T20, plan Mục 3.4 / 3.7): luật `HasAdverseHistory` đưa khách có thiệt hại (tổng `LossCounters` của
bảng > 0, G-A khóa bộ đếm định tuyến trùng bộ đếm này) sang PRIMARY `RiskAdjusted`, SHADOW luôn là Default; khách sạch đi Default và **không có bản
SHADOW** (runtime bỏ shadow khi trùng strategy chính). Kỳ vọng `RiskAdjusted` tính với nền = bản Default (SHADOW) của cùng request; bộ `stored` so bản
Default (PRIMARY hoặc SHADOW tùy khách) với quyết định đã lưu. Vi phạm theo vai như luật cảnh báo của P6-88: Default là chính mà `lower`, Default là
shadow mà `higher`, hoặc `status_changed`; ở giai đoạn PRIMARY `lower` (Default thấp hơn mức đã nâng) là bình thường. Khách sạch đi RiskAdjusted là lỗi.

Trước khi gửi, so SHA-256 của `/app/appsettings.json` trong container `tadss-runtime` với file của checkout (khác thì dừng, kỳ vọng offline sẽ sai).
Body gửi qua file tạm `mktemp` trong container BE, xóa khi lệnh kết thúc (kể cả khi lỗi); phản hồi không phải JSON là lỗi của riêng request đó.

Dùng (trên máy deploy, cần `docker`, container `smashcourt-postgres`, `smashcourt-be`, `tadss-runtime`):
python replay.py <thư mục kết quả> [--phase shadow|primary]
Kết quả không chứa payload, id khách, chi nhánh hay sân; chỉ id quyết định của TADSS, trạng thái, mức cọc, mã lý do. Test: `python -m pytest -q perf/evidence/6D-C-20261215`.
"""
import argparse
import datetime as dt
import hashlib
import json
import pathlib
import subprocess
import sys
import time
import uuid
from decimal import Decimal

REPO = pathlib.Path(__file__).resolve().parents[3]
sys.path.insert(0, str(REPO / "tools"))
from evidence import risk_vector_time as rtime  # noqa: E402
from evidence import risk_vectors as rv  # noqa: E402

RATE = 5  # yêu cầu/giây tối đa
SETTLE_SECONDS = 120
REPLAY_BRANCH = "6dc00000-0000-4000-8000-00000000f17f"  # chi nhánh giả của bộ B
VECTORS = REPO / "tests" / "TADSS.UnitTests" / "TestData" / "RiskAdjustedReplayVectors.json"
RISK = "RiskAdjustedDecisionStrategy"
DEFAULT = "DefaultDecisionStrategy"
PSQL = ["docker", "exec", "-i", "smashcourt-postgres", "sh", "-c", 'psql -U "$POSTGRES_USER" -d tadss -At -v ON_ERROR_STOP=1']
STORED = """
SELECT json_build_object('decisionId', decision_id, 'strategyStatus', strategy_status, 'status', status,
  'rate', deposit_rate, 'reasonCode', reason_code, 'request', request_payload)
FROM tadss.decision_executions
WHERE role = 'PRIMARY' AND strategy_name = 'DefaultDecisionStrategy' AND strategy_version = '2.2.0' AND NOT fallback_used
  AND created_at < '2026-12-08' AND correlation_id NOT LIKE '6d-%'
ORDER BY created_at;
"""
PAIRS = """
SELECT json_build_object('correlationId', correlation_id, 'role', role, 'decisionId', decision_id, 'strategyName', strategy_name,
  'strategyVersion', strategy_version, 'strategyStatus', strategy_status, 'status', status, 'rate', deposit_rate, 'reasonCode', reason_code,
  'executionType', execution_type, 'fallbackUsed', fallback_used, 'executionTimeMs', execution_time_ms, 'requestHash', request_hash,
  'createdAt', created_at)
FROM tadss.decision_executions WHERE correlation_id LIKE '{prefix}%' ORDER BY created_at, role;
"""
# Body (bộ `stored` chứa customerId thật) ghi vào file tạm riêng của lệnh và luôn bị xóa khi `sh` thoát (review cuối 6D-C, M4)
POST = r'''body=$(mktemp) && trap 'rm -f "$body"' EXIT && cat > "$body" && wget -q -O - --header="X-Api-Key: $TadssConfig__ApiKey" \
  --header="Content-Type: application/json" --header="X-Idempotency-Key: $1" --header="X-Correlation-ID: $2" --post-file="$body" \
  "${TadssConfig__BaseUrl%/}/api/v3/decisions"'''
IMAGE_APPSETTINGS = ["docker", "exec", "tadss-runtime", "sha256sum", "/app/appsettings.json"]
PHASES = ("shadow", "primary")
# Vi phạm theo vai của Default (luật cảnh báo P6-88): Default chính mà strategy khác thấp hơn, Default shadow mà nó cao hơn, hoặc đổi trạng thái
VIOLATION_WHEN_DEFAULT_PRIMARY = ("lower", "status_changed")
VIOLATION_WHEN_DEFAULT_SHADOW = ("higher", "status_changed")
COUNTERS = (("Completed", "completedCount"), ("NoShow", "noShowCount"), ("Cancelled", "cancelledCount"),
            ("LateCancelled", "lateCancelledCount"), ("PaymentExpired", "paymentExpiredCount"))


def sql(query):
    out = subprocess.run(PSQL, input=query, capture_output=True, text=True, encoding="utf-8", check=True).stdout
    return [json.loads(line) for line in out.splitlines() if line.strip()]


def parse(value):
    return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))


def iso(value):
    return value.isoformat(timespec="seconds")


def post(body, correlation):
    result = subprocess.run(["docker", "exec", "-i", "smashcourt-be", "sh", "-c", POST, "sh", f"6dc-g-f-{uuid.uuid4().hex}", correlation],
                            input=json.dumps(body), capture_output=True, text=True, encoding="utf-8")
    if result.returncode != 0:
        return None, (result.stderr or "").strip()[:300]
    try:
        return json.loads(result.stdout), None
    except ValueError:  # 2xx không phải JSON: lỗi của request này, lượt chạy tiếp (review cuối 6D-C, M10)
        return None, "phản hồi không phải JSON"


def file_sha256(path):
    """SHA-256 của file văn bản theo LF (checkout Windows có thể là CRLF; image build trên Linux)."""
    return hashlib.sha256(path.read_bytes().replace(b"\r\n", b"\n")).hexdigest()


def image_config_problem():
    """Thông báo khi `appsettings.json` của image đang chạy khác checkout (kỳ vọng offline đọc checkout), hoặc None (review cuối 6D-C, M5)."""
    result = subprocess.run(IMAGE_APPSETTINGS, capture_output=True, text=True, encoding="utf-8")
    image = (result.stdout or "").split()[:1]
    local = file_sha256(rv.APPSETTINGS)
    if result.returncode != 0 or not image:
        return f"không đọc được SHA-256 của /app/appsettings.json trong tadss-runtime: {(result.stderr or '').strip()[:200]}"
    if image[0] != local:
        return f"appsettings.json của image ({image[0][:12]}) khác checkout ({local[:12]}): checkout đúng commit của image rồi chạy lại"
    return None


# ── Bộ A: quyết định Default đã lưu ─────────────────────────────────────────

def shifted(request, now):
    earliest = min(parse(item["startTime"]) for item in request["items"])
    weeks = max(1, -(-((now + dt.timedelta(days=3)) - earliest).days // 7))
    delta = dt.timedelta(weeks=weeks)
    body = json.loads(json.dumps(request))
    body["reservationId"] = str(uuid.uuid4())
    body["requestedAt"] = (parse(body["requestedAt"]) + delta).isoformat()
    for item in body["items"]:
        item["startTime"] = (parse(item["startTime"]) + delta).isoformat()
        item["endTime"] = (parse(item["endTime"]) + delta).isoformat()
    for event in ((body.get("customer") or {}).get("history") or {}).get("events") or []:
        event["occurredAt"] = (parse(event["occurredAt"]) + delta).isoformat()
    return body


def stored_expected(row):
    # Như R1: runtime hạ NEED_APPROVAL thành APPROVED 100 % khi không kịp duyệt; phát lại ở tương lai xa nên so với kết quả của strategy
    if row["status"] != row["strategyStatus"]:
        return {"status": row["strategyStatus"], "rate": None, "reasonCode": None}
    rate = None if row["rate"] is None or row["status"] != "APPROVED" else str(Decimal(str(row["rate"])).normalize())
    return {"status": row["status"], "rate": rate, "reasonCode": row["reasonCode"]}


# ── Bộ B: vector đơn thật có sự kiện ────────────────────────────────────────

def vector_body(case, now):
    customer, reservation = case["customer"], case["reservation"]
    start = now + dt.timedelta(minutes=reservation["leadMinutes"])
    history = {json_name: customer["history"][name] for name, json_name in COUNTERS}
    history["events"] = [{"type": event["type"], "occurredAt": iso(now - dt.timedelta(minutes=event["ageMinutes"]))}
                         for event in customer["events"]]
    return {
        "reservationId": str(uuid.uuid4()),
        "branchId": REPLAY_BRANCH,
        "branchTimeZone": "Asia/Ho_Chi_Minh",
        "items": [{"resourceId": str(uuid.uuid4()), "resourceTypeId": str(uuid.uuid4()), "startTime": iso(start),
                   "endTime": iso(start + dt.timedelta(hours=1)), "price": float(reservation["totalPrice"])}],
        "customer": {"customerId": None if customer["guest"] else str(uuid.uuid4()), "isGuest": customer["guest"], "tier": customer["tier"],
                     "memberSince": None, "history": history},
        "totalPrice": float(reservation["totalPrice"]),
        "currency": reservation["currency"],
        "channel": "ONLINE",
        "requestedAt": iso(now),
    }


# ── Kỳ vọng SHADOW tính offline ─────────────────────────────────────────────

def minutes(delta):
    seconds = delta.total_seconds()
    return int(seconds // 60) if seconds % 60 == 0 else seconds / 60


def offline_input(body):
    """Đầu vào của `risk_vectors.expected` từ request v3 (bộ đếm, sự kiện theo tuổi phút, phút đặt trước, tổng tiền)."""
    customer = body["customer"]
    requested = parse(body["requestedAt"])
    raw = customer.get("history")
    history = None if raw is None else {name: int(raw.get(json_name) or 0) for name, json_name in COUNTERS}
    # Tuổi tính theo tick như C# (RequestedAt − OccurredAt); sự kiện dựng ở bộ B luôn tròn phút
    events = [{"type": event["type"], "ageMinutes": minutes(requested - parse(event["occurredAt"]))}
              for event in (raw or {}).get("events") or []]
    lead = (min(parse(item["startTime"]) for item in body["items"]) - requested).total_seconds() / 60
    return {"table": "smashcourt-v1",
            "customer": {"guest": customer["isGuest"], "tier": customer["tier"], "history": history, **({"events": events} if events else {})},
            "reservation": {"leadMinutes": lead, "totalPrice": str(body["totalPrice"]), "currency": body["currency"]}}


def shadow_expected(item, primary, config):
    params, tables, thresholds, half_life = config
    base_rate = None if primary["rate"] is None else str(Decimal(str(primary["rate"])))
    case = dict(item, base={"source": "primary", "status": primary["strategyStatus"], "rate": base_rate})
    result = rv.expected(case, params, tables, thresholds, half_life)
    return {"status": result["status"], "rate": result["rate"], "raised": result["raised"], "path": result["path"]}


def comparison(primary, shadow):
    """Như `ShadowComparison` của runtime (P6-88)."""
    if primary["fallbackUsed"] or shadow["fallbackUsed"]:
        return "not_comparable"
    if primary["strategyStatus"] != shadow["strategyStatus"] or primary["status"] != shadow["status"]:
        return "status_changed"
    if shadow["status"] != "APPROVED" or primary["rate"] is None or shadow["rate"] is None:
        return "equal"
    diff = Decimal(str(shadow["rate"])) - Decimal(str(primary["rate"]))
    return "higher" if diff > 0 else "lower" if diff < 0 else "equal"


def same_rate(a, b):
    if a is None or b is None:
        return a is None and b is None
    return abs(Decimal(str(a)) - Decimal(str(b))) <= Decimal("0.00005")


def percentile(values, q):
    ordered = sorted(values)
    if not ordered:
        return None
    rank = q * (len(ordered) - 1)
    low = int(rank)
    high = min(low + 1, len(ordered) - 1)
    return ordered[low] + (ordered[high] - ordered[low]) * (rank - low)


# ── Vai của từng strategy theo giai đoạn ───────────────────────────────────

def has_adverse_history(body, loss_counters):
    """Như điều kiện định tuyến `HasAdverseHistory`: khách thành viên có tổng các bộ đếm thiệt hại > 0 (vãng lai / không lịch sử là sạch)."""
    customer = body["customer"]
    history = customer.get("history")
    if customer.get("isGuest") or history is None:
        return False
    return sum(int(history.get(json_name) or 0) for name, json_name in COUNTERS if name in loss_counters) > 0


def roles(body, phase, loss_counters):
    """(strategy PRIMARY, strategy SHADOW hoặc None khi không có bản SHADOW) mong đợi cho một request."""
    if phase == "shadow":
        return DEFAULT, RISK
    return (RISK, DEFAULT) if has_adverse_history(body, loss_counters) else (DEFAULT, None)


def is_violation(primary, shadow, result):
    if primary["strategyName"] == DEFAULT and result in VIOLATION_WHEN_DEFAULT_PRIMARY:
        return True
    return shadow["strategyName"] == DEFAULT and result in VIOLATION_WHEN_DEFAULT_SHADOW


def check(job, rows, phase, config, loss_counters):
    """Kiểm một request: ghép cặp, strategy đúng vai, bản Default khớp quyết định đã lưu (bộ `stored`), bản RiskAdjusted khớp tính lại offline
    với nền = bản Default của cùng request, so song song không vi phạm theo vai."""
    want_primary, want_shadow = roles(job["body"], phase, loss_counters)
    primaries = [row for row in rows if row["role"] == "PRIMARY"]
    shadows = [row for row in rows if row["role"] == "SHADOW"]
    result = {"set": job["set"], "id": job["id"], "original": job["original"], "error": job["error"],
              "adverse": has_adverse_history(job["body"], loss_counters),
              "primaryCount": len(primaries), "shadowCount": len(shadows), "issues": []}
    if job["error"] is not None:
        result["issues"].append("http-error")
    if len(primaries) != 1 or len(shadows) != (0 if want_shadow is None else 1):
        result["issues"].append("pairing")
        return result
    primary = primaries[0]
    shadow = shadows[0] if shadows else None
    result["primary"] = {key: primary[key] for key in ("decisionId", "strategyName", "strategyStatus", "status", "rate", "reasonCode",
                                                       "executionType", "fallbackUsed", "executionTimeMs")}
    if shadow is not None:
        result["shadow"] = {key: shadow[key] for key in ("decisionId", "strategyName", "strategyVersion", "strategyStatus", "status", "rate",
                                                         "reasonCode", "executionType", "fallbackUsed")}
        if primary["requestHash"] != shadow["requestHash"] or primary["createdAt"] != shadow["createdAt"]:
            result["issues"].append("pair-mismatch")
    if primary["strategyName"] != want_primary or primary["fallbackUsed"]:
        result["issues"].append("primary-not-default" if want_primary == DEFAULT else "primary-not-risk-adjusted")
    if shadow is not None and (shadow["strategyName"] != want_shadow or shadow["fallbackUsed"] or shadow["executionType"] == "FALLBACK"):
        result["issues"].append("shadow-failed")

    default_row, risk_row = (primary, shadow) if want_primary == DEFAULT else (shadow, primary)
    want = job["primaryExpected"]
    if want is not None and not (default_row["strategyStatus"] == want["status"] and (
            want["reasonCode"] is None or (same_rate(default_row["rate"], want["rate"]) and default_row["reasonCode"] == want["reasonCode"]))):
        result["issues"].append("primary-changed" if default_row is primary else "shadow-default-changed")
    if risk_row is not None:
        expected = shadow_expected(offline_input(job["body"]), default_row, config)
        result["riskExpected"] = expected
        expected_reason = "RISK_ADJUSTED_DEPOSIT" if expected["raised"] else default_row["reasonCode"]
        rate_ok = same_rate(risk_row["rate"], expected["rate"]) if expected["status"] == "APPROVED" else True
        if risk_row["strategyStatus"] != expected["status"] or not rate_ok or risk_row["reasonCode"] != expected_reason:
            result["issues"].append(("shadow" if risk_row is shadow else "primary") + "-offline-mismatch")
        result["raised"] = expected["raised"]
    if shadow is not None:
        result["comparison"] = comparison(primary, shadow)
        if is_violation(primary, shadow, result["comparison"]):
            result["issues"].append(f"violation-{result['comparison']}")
    return result


def summarize(jobs, results, phase, prefix, elapsed):
    paired = [r for r in results if "primary" in r]
    with_risk = [r for r in paired if "riskExpected" in r]
    primary_ms = [r["primary"]["executionTimeMs"] for r in paired]
    summary = {
        "phase": phase,
        "runPrefix": prefix,
        "requests": len(jobs),
        "bySet": {name: sum(job["set"] == name for job in jobs) for name in ("stored", "vector-ev")},
        "adverse": sum(bool(r["adverse"]) for r in results),
        "httpErrors": sum(r["error"] is not None for r in results),
        "paired": len(paired),
        "pairedPercent": round(100 * len(paired) / len(jobs), 2) if jobs else None,
        "defaultUnchanged": sum("primary-changed" not in r["issues"] and "shadow-default-changed" not in r["issues"]
                                for r in paired if r["set"] == "stored"),
        "strategyFailed": sum(any(issue in r["issues"] for issue in ("shadow-failed", "primary-not-default", "primary-not-risk-adjusted"))
                              for r in results),
        "riskExpected": len(with_risk),
        "riskOfflineMatch": sum(not any(issue.endswith("-offline-mismatch") for issue in r["issues"]) for r in with_risk),
        "raised": sum(bool(r.get("raised")) for r in results),
        "comparisons": {},
        "violations": sum(any(issue.startswith("violation-") for issue in r["issues"]) for r in results),
        "primaryExecutionMs": {"p50": percentile(primary_ms, 0.5), "p95": percentile(primary_ms, 0.95), "max": max(primary_ms) if primary_ms else None},
        "sendSeconds": round(elapsed, 1),
        "sendRatePerSecond": round(len(jobs) / elapsed, 2) if elapsed else None,
        "exceptions": [{"id": r["id"], "issues": r["issues"]} for r in results if r["issues"]],
    }
    for r in results:
        if "comparison" in r:
            summary["comparisons"][r["comparison"]] = summary["comparisons"].get(r["comparison"], 0) + 1
    if phase == "shadow":  # tên khóa của lượt 15/12 (replay-summary.json đã lưu)
        summary["primaryUnchanged"] = summary["defaultUnchanged"]
        summary["shadowFailed"] = sum("shadow-failed" in r["issues"] for r in results)
        summary["shadowOfflineMatch"] = summary["riskOfflineMatch"]
    # Giai đoạn shadow: mọi request có RiskAdjusted; giai đoạn PRIMARY: đúng các khách có thiệt hại, ít nhất một khách
    expected_risk = len(jobs) if phase == "shadow" else summary["adverse"]
    summary["pass"] = (summary["httpErrors"] == 0 and summary["paired"] == len(jobs) and summary["strategyFailed"] == 0
                       and summary["riskExpected"] == expected_risk > 0 and summary["riskOfflineMatch"] == summary["riskExpected"]
                       and summary["violations"] == 0 and summary["raised"] > 0 and summary["defaultUnchanged"] == summary["bySet"]["stored"]
                       and not summary["exceptions"])
    return summary


def parse_args(argv):
    parser = argparse.ArgumentParser(description="G-F 6D-C: phát lại yêu cầu v3 trên bản deploy và kiểm cặp PRIMARY / SHADOW (chỉ SELECT).")
    parser.add_argument("out", type=pathlib.Path, help="thư mục kết quả")
    parser.add_argument("--phase", choices=PHASES, default="shadow",
                        help="shadow: Default chính, RiskAdjusted shadow; primary: RiskAdjusted chính cho khách có thiệt hại, Default shadow")
    return parser.parse_args(argv)


def main(argv=None):
    args = parse_args(argv)
    if problem := image_config_problem():
        print(f"Dừng: {problem}", file=sys.stderr)
        return 2
    args.out.mkdir(parents=True, exist_ok=True)
    prefix = f"6dc-g-f-{dt.datetime.now(dt.timezone.utc).strftime('%Y%m%d%H%M')}-"
    params, tables, thresholds = rv.load_config()
    config = (params, tables, thresholds, rtime.half_life_days(rv.APPSETTINGS))
    loss_counters = tables["smashcourt-v1"].loss_counters
    now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0)
    jobs = []
    for index, row in enumerate(sql(STORED), start=1):
        jobs.append({"set": "stored", "id": f"a-{index:03d}", "original": row["decisionId"], "body": shifted(row["request"], now),
                     "primaryExpected": stored_expected(row)})
    cases = [case for case in json.loads(VECTORS.read_text(encoding="utf-8"))["cases"] if case["customer"].get("events")]
    for case in cases:
        jobs.append({"set": "vector-ev", "id": f"b-{case['id']}", "original": case["id"], "body": vector_body(case, now), "primaryExpected": None})

    started = time.monotonic()
    for number, job in enumerate(jobs, start=1):
        tick = time.monotonic()
        job["correlationId"] = prefix + job["id"]
        job["response"], job["error"] = post(job["body"], job["correlationId"])
        state = "OK " if job["error"] is None else "LỖI"
        print(f"{number}/{len(jobs)} {state} {job['correlationId']}", flush=True)
        time.sleep(max(0.0, 1.0 / RATE - (time.monotonic() - tick)))
    elapsed = time.monotonic() - started

    # Chờ worker shadow ghi đủ số bản SHADOW mong đợi (giai đoạn PRIMARY: khách sạch không có bản SHADOW)
    expected_shadows = sum(roles(job["body"], args.phase, loss_counters)[1] is not None for job in jobs)
    deadline = time.monotonic() + SETTLE_SECONDS
    query = PAIRS.format(prefix=prefix)
    while True:
        rows = sql(query)
        if sum(row["role"] == "SHADOW" for row in rows) >= expected_shadows or time.monotonic() > deadline:
            break
        time.sleep(2)

    by_correlation = {}
    for row in rows:
        by_correlation.setdefault(row["correlationId"], []).append(row)
    results = [check(job, by_correlation.get(job["correlationId"], []), args.phase, config, loss_counters) for job in jobs]
    summary = summarize(jobs, results, args.phase, prefix, elapsed)
    (args.out / "replay-results.json").write_text(json.dumps(results, ensure_ascii=False, indent=1), encoding="utf-8")
    (args.out / "replay-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps({key: value for key, value in summary.items() if key != "exceptions"}, ensure_ascii=False, indent=1))
    print(f"Ngoại lệ: {len(summary['exceptions'])}")
    return 0 if summary["pass"] else 1


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    sys.exit(main())
