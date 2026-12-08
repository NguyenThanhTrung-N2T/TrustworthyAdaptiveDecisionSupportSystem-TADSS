"""Phát lại các quyết định thật của DefaultDecisionStrategy 2.2.0 trên bản deploy qua TADSS đang bật bộ máy chính sách (Epic 6D, Q4 bước 2).

Mỗi request đã lưu được dời giờ chơi và requestedAt cùng một bội số 7 ngày (giữ thứ trong tuần, giờ chơi, thời gian đặt trước),
mang reservationId mới và khóa idempotency mới, gửi từ BÊN TRONG container smashcourt-be bằng chính BaseUrl và khóa API của BE
(khóa không ra khỏi container). So trạng thái, tỷ lệ cọc, reasonCode với quyết định C# đã lưu (strategy_status khi runtime đã hạ cấp).

Dùng: python deploy_replay.py <thư mục kết quả> [cases]
"""
import datetime as dt
import json
import pathlib
import subprocess
import sys
import uuid

OUT = pathlib.Path(sys.argv[1])
OUT.mkdir(parents=True, exist_ok=True)
PSQL = ["docker", "exec", "smashcourt-postgres", "sh", "-c"]
QUERY = """
SELECT json_build_object('decisionId', decision_id, 'strategyStatus', strategy_status, 'status', status,
  'rate', deposit_rate, 'reasonCode', reason_code, 'createdAt', created_at, 'request', request_payload)
FROM tadss.decision_executions
WHERE role = 'PRIMARY' AND strategy_name = 'DefaultDecisionStrategy' AND strategy_version = '2.2.0' AND NOT fallback_used
ORDER BY created_at
"""
POST = r'''cat > /tmp/6d-replay.json && wget -q -O - --header="X-Api-Key: $TadssConfig__ApiKey" --header="Content-Type: application/json" \
  --header="X-Idempotency-Key: $1" --header="X-Correlation-ID: $2" --post-file=/tmp/6d-replay.json "${TadssConfig__BaseUrl%/}/api/v2/decisions"'''


def rows():
    sql = QUERY.replace("\n", " ")
    out = subprocess.run(PSQL + [f'psql -U "$POSTGRES_USER" -d tadss -At -c "{sql}"'], capture_output=True, text=True, encoding="utf-8", check=True).stdout
    return [json.loads(line) for line in out.splitlines() if line.strip()]


def parse(value):
    return dt.datetime.fromisoformat(value.replace("Z", "+00:00"))


def shifted(request, weeks):
    delta = dt.timedelta(weeks=weeks)
    body = json.loads(json.dumps(request))
    body["reservationId"] = str(uuid.uuid4())
    body["requestedAt"] = (parse(body["requestedAt"]) + delta).isoformat()
    for item in body["items"]:
        item["startTime"] = (parse(item["startTime"]) + delta).isoformat()
        item["endTime"] = (parse(item["endTime"]) + delta).isoformat()
    return body


def post(body, key, correlation):
    result = subprocess.run(["docker", "exec", "-i", "smashcourt-be", "sh", "-c", POST, "sh", key, correlation],
                            input=json.dumps(body), capture_output=True, text=True, encoding="utf-8")
    if result.returncode != 0:
        return None, (result.stderr or "").strip()[:300]
    return json.loads(result.stdout), None


def expected(row):
    # Runtime hạ NEED_APPROVAL thành APPROVED 100 % khi không kịp duyệt; phát lại ở tương lai xa nên so với kết quả của strategy
    if row["status"] != row["strategyStatus"]:
        return {"status": row["strategyStatus"], "rate": None, "reasonCode": None}
    rate = None if row["rate"] is None or row["status"] != "APPROVED" else float(row["rate"])
    return {"status": row["status"], "rate": rate, "reasonCode": row["reasonCode"]}


SAMPLE = {
    "reservationId": "", "branchId": "1f2e3d4c-0000-4000-8000-000000000001", "branchTimeZone": "Asia/Ho_Chi_Minh",
    "items": [{"resourceId": "c0a8012e-0000-4000-8000-0000000000aa", "resourceTypeId": "c0a8012e-0000-4000-8000-0000000000bb",
               "startTime": "", "endTime": "", "price": 240000}],
    "customer": {"customerId": "9d3f1c2a-0000-4000-8000-000000000123", "isGuest": False, "tier": "GOLD",
                 "memberSince": "2025-03-14T08:00:00+07:00",
                 "history": {"completedCount": 12, "noShowCount": 0, "cancelledCount": 2, "lateCancelledCount": 1,
                             "paymentExpiredCount": 0, "lastCompletedAt": "2026-11-02T20:00:00+07:00"}},
    "totalPrice": 228000, "currency": "VND", "channel": "ONLINE", "demand": {"occupancyRate": 0.75, "waitlistCount": 2},
    "requestedAt": "", "metadata": {"promotionCode": "WINTER"}}

# Như PolicyApiParityTests: tên, trạng thái, tỷ lệ, reasonCode, strategy mong đợi
CASES = [
    ("gold-peak", "APPROVED", 0.3, "TIER_DEPOSIT"), ("platinum-peak", "APPROVED", 0.2, "TIER_DEPOSIT"),
    ("silver-peak", "APPROVED", 0.4, "TIER_DEPOSIT"), ("silver-offpeak-clean", "APPROVED", 0.3, "OFF_PEAK_DEPOSIT"),
    ("standard-offpeak-clean", "APPROVED", 0.3, "OFF_PEAK_DEPOSIT"), ("standard-offpeak-noshow", "APPROVED", 0.5, "TIER_DEPOSIT"),
    ("guest-offpeak", "APPROVED", 0.5, "TIER_DEPOSIT"), ("high-value", "NEED_APPROVAL", None, "HIGH_VALUE_REVIEW"),
    ("no-show-history", "NEED_APPROVAL", None, "NO_SHOW_HISTORY_REVIEW"),
    ("repeated-payment-expiry", "REJECTED", None, "REPEATED_PAYMENT_EXPIRY"), ("eur-routed-to-csharp", "APPROVED", 0.3, "TIER_DEPOSIT")]


def case_body(name, now):
    vn = dt.timezone(dt.timedelta(hours=7))
    local = now.astimezone(vn)
    friday = (local + dt.timedelta(days=7 + (4 - local.weekday()) % 7)).date()
    hour = 9 if "offpeak" in name else 18
    start = dt.datetime(friday.year, friday.month, friday.day, hour, tzinfo=vn)
    body = json.loads(json.dumps(SAMPLE))
    body["reservationId"] = str(uuid.uuid4())
    body["requestedAt"] = local.replace(microsecond=0).isoformat()
    body["items"][0]["startTime"] = start.isoformat()
    body["items"][0]["endTime"] = (start + dt.timedelta(hours=2)).isoformat()
    customer, history = body["customer"], body["customer"]["history"]
    if name == "platinum-peak": customer["tier"] = "PLATINUM"
    if name.startswith("silver"): customer["tier"] = "SILVER"
    if name.startswith("standard"): customer["tier"] = "STANDARD"
    if name == "standard-offpeak-noshow": history["noShowCount"] = 1
    if name == "guest-offpeak":
        customer.update({"isGuest": True, "tier": "STANDARD", "customerId": None, "memberSince": None})
    if name == "high-value":
        body["items"][0]["price"] = 2_500_000
        body["totalPrice"] = 2_400_000
    if name == "no-show-history": history["noShowCount"] = 2
    if name == "repeated-payment-expiry": history.update({"paymentExpiredCount": 5, "completedCount": 0})
    if name == "eur-routed-to-csharp": body["currency"] = "EUR"
    return body


def run_cases():
    now = dt.datetime.now(dt.timezone.utc)
    results = []
    for name, status, rate, reason in CASES:
        response, error = post(case_body(name, now), f"6d-case-{uuid.uuid4().hex}", f"6d-case-{name}")
        strategy = "DefaultDecisionStrategy" if name.startswith("eur") else "smashcourt-default"
        got = None
        if response:
            deposit = response.get("deposit")
            got = {"status": response["status"], "rate": float(deposit["rate"]) if deposit and response["status"] == "APPROVED" else None,
                   "reasonCode": response["reasonCode"], "strategyName": response["strategyName"], "decisionId": response["decisionId"]}
        match = got is not None and (got["status"], got["rate"], got["reasonCode"], got["strategyName"]) == (status, rate, reason, strategy)
        results.append({"case": name, "expected": {"status": status, "rate": rate, "reasonCode": reason, "strategyName": strategy},
                        "got": got, "error": error, "match": match})
        print(f"{'OK ' if match else 'LỆCH'} {name}: {got if got else error}", flush=True)
    (OUT / "cases-results.json").write_text(json.dumps(results, ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"cases: {sum(r['match'] for r in results)}/{len(results)} khớp")


def main():
    if len(sys.argv) > 2 and sys.argv[2] == "cases":
        run_cases()
        return
    now = dt.datetime.now(dt.timezone.utc)
    data = rows()
    results = []
    for index, row in enumerate(data, start=1):
        earliest = min(parse(item["startTime"]) for item in row["request"]["items"])
        weeks = max(1, -(-((now + dt.timedelta(days=3)) - earliest).days // 7))
        body = shifted(row["request"], weeks)
        response, error = post(body, f"6d-replay-{uuid.uuid4().hex}", f"6d-replay-{row['decisionId']}")
        want = expected(row)
        got = None
        if response:
            deposit = response.get("deposit")
            got = {"status": response["status"], "rate": float(deposit["rate"]) if deposit and response["status"] == "APPROVED" else None,
                   "reasonCode": response["reasonCode"], "strategyName": response["strategyName"], "decisionId": response["decisionId"]}
        match = got is not None and got["status"] == want["status"] and (want["reasonCode"] is None or (
            got["rate"] == want["rate"] and got["reasonCode"] == want["reasonCode"]))
        results.append({"original": row["decisionId"], "weeks": weeks, "expected": want, "got": got, "error": error, "match": match})
        print(f"{index}/{len(data)} {'OK ' if match else 'LỆCH'} {want} -> {got if got else error}", flush=True)
    (OUT / "replay-results.json").write_text(json.dumps(results, ensure_ascii=False, indent=1), encoding="utf-8")
    summary = {"total": len(results), "match": sum(r["match"] for r in results), "errors": sum(r["error"] is not None for r in results),
               "byExpected": {}}
    for r in results:
        key = f"{r['expected']['status']}/{r['expected']['reasonCode']}"
        bucket = summary["byExpected"].setdefault(key, {"total": 0, "match": 0})
        bucket["total"] += 1
        bucket["match"] += r["match"]
    (OUT / "replay-summary.json").write_text(json.dumps(summary, ensure_ascii=False, indent=1), encoding="utf-8")
    print(json.dumps(summary, ensure_ascii=False, indent=1))


if __name__ == "__main__":
    main()
