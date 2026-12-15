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

Dùng (trên máy deploy, cần `docker`, container `smashcourt-postgres`, `smashcourt-be`): python replay.py <thư mục kết quả>
Kết quả không chứa payload, id khách, chi nhánh hay sân; chỉ id quyết định của TADSS, trạng thái, mức cọc, mã lý do.
"""
import datetime as dt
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

OUT = pathlib.Path(sys.argv[1])
OUT.mkdir(parents=True, exist_ok=True)
RUN = dt.datetime.now(dt.timezone.utc).strftime("%Y%m%d%H%M")
PREFIX = f"6dc-g-f-{RUN}-"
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
POST = r'''cat > /tmp/6dc-g-f.json && wget -q -O - --header="X-Api-Key: $TadssConfig__ApiKey" --header="Content-Type: application/json" \
  --header="X-Idempotency-Key: $1" --header="X-Correlation-ID: $2" --post-file=/tmp/6dc-g-f.json "${TadssConfig__BaseUrl%/}/api/v3/decisions"'''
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
    return json.loads(result.stdout), None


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


def main():
    params, tables, thresholds = rv.load_config()
    config = (params, tables, thresholds, rtime.half_life_days(rv.APPSETTINGS))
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
        job["correlationId"] = PREFIX + job["id"]
        job["response"], job["error"] = post(job["body"], job["correlationId"])
        state = "OK " if job["error"] is None else "LỖI"
        print(f"{number}/{len(jobs)} {state} {job['correlationId']}", flush=True)
        time.sleep(max(0.0, 1.0 / RATE - (time.monotonic() - tick)))
    elapsed = time.monotonic() - started

    # Chờ worker shadow ghi đủ bản SHADOW (mỗi request đã nhận một bản PRIMARY)
    deadline = time.monotonic() + SETTLE_SECONDS
    query = PAIRS.format(prefix=PREFIX)
    while True:
        rows = sql(query)
        shadows = sum(row["role"] == "SHADOW" for row in rows)
        primaries = sum(row["role"] == "PRIMARY" for row in rows)
        if shadows >= primaries or time.monotonic() > deadline:
            break
        time.sleep(2)

    by_correlation = {}
    for row in rows:
        by_correlation.setdefault(row["correlationId"], []).append(row)

    results = []
    for job in jobs:
        group = by_correlation.get(job["correlationId"], [])
        primaries = [row for row in group if row["role"] == "PRIMARY"]
        shadows = [row for row in group if row["role"] == "SHADOW"]
        result = {"set": job["set"], "id": job["id"], "original": job["original"], "error": job["error"],
                  "primaryCount": len(primaries), "shadowCount": len(shadows), "issues": []}
        if job["error"] is not None:
            result["issues"].append("http-error")
        if len(primaries) != 1 or len(shadows) != 1:
            result["issues"].append("pairing")
            results.append(result)
            continue
        primary, shadow = primaries[0], shadows[0]
        result["primary"] = {key: primary[key] for key in ("decisionId", "strategyName", "strategyStatus", "status", "rate", "reasonCode",
                                                           "executionType", "fallbackUsed", "executionTimeMs")}
        result["shadow"] = {key: shadow[key] for key in ("decisionId", "strategyName", "strategyVersion", "strategyStatus", "status", "rate",
                                                         "reasonCode", "executionType", "fallbackUsed")}
        if primary["requestHash"] != shadow["requestHash"] or primary["createdAt"] != shadow["createdAt"]:
            result["issues"].append("pair-mismatch")
        if primary["strategyName"] != DEFAULT or primary["fallbackUsed"]:
            result["issues"].append("primary-not-default")
        want = job["primaryExpected"]
        if want is not None and not (primary["strategyStatus"] == want["status"] and (
                want["reasonCode"] is None or (same_rate(primary["rate"], want["rate"]) and primary["reasonCode"] == want["reasonCode"]))):
            result["issues"].append("primary-changed")
        if shadow["strategyName"] != RISK or shadow["fallbackUsed"] or shadow["executionType"] == "FALLBACK":
            result["issues"].append("shadow-failed")
        expected = shadow_expected(offline_input(job["body"]), primary, config)
        result["shadowExpected"] = expected
        expected_reason = "RISK_ADJUSTED_DEPOSIT" if expected["raised"] else primary["reasonCode"]
        rate_ok = same_rate(shadow["rate"], expected["rate"]) if expected["status"] == "APPROVED" else True
        if shadow["strategyStatus"] != expected["status"] or not rate_ok or shadow["reasonCode"] != expected_reason:
            result["issues"].append("shadow-offline-mismatch")
        result["comparison"] = comparison(primary, shadow)
        if result["comparison"] in ("lower", "status_changed"):
            result["issues"].append(f"violation-{result['comparison']}")
        result["raised"] = expected["raised"]
        results.append(result)

    primary_ms = [r["primary"]["executionTimeMs"] for r in results if "primary" in r]
    summary = {
        "runPrefix": PREFIX,
        "requests": len(jobs),
        "bySet": {name: sum(job["set"] == name for job in jobs) for name in ("stored", "vector-ev")},
        "httpErrors": sum(r["error"] is not None for r in results),
        "paired": sum("primary" in r for r in results),
        "pairedPercent": round(100 * sum("primary" in r for r in results) / len(jobs), 2) if jobs else None,
        "primaryUnchanged": sum("primary-changed" not in r["issues"] for r in results if r["set"] == "stored" and "primary" in r),
        "shadowFailed": sum("shadow-failed" in r["issues"] for r in results),
        "shadowOfflineMatch": sum("primary" in r and "shadow-offline-mismatch" not in r["issues"] for r in results),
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
    summary["pass"] = (summary["httpErrors"] == 0 and summary["paired"] == len(jobs) and summary["shadowFailed"] == 0
                       and summary["shadowOfflineMatch"] == len(jobs) and summary["violations"] == 0 and summary["raised"] > 0
                       and summary["primaryUnchanged"] == summary["bySet"]["stored"])
    (OUT / "replay-results.json").write_text(json.dumps(results, ensure_ascii=False, indent=1), encoding="utf-8")
    (OUT / "replay-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps({key: value for key, value in summary.items() if key != "exceptions"}, ensure_ascii=False, indent=1))
    print(f"Ngoại lệ: {len(summary['exceptions'])}")


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    main()
