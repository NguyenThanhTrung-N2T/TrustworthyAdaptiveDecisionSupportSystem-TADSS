"""Phát lại 255 quyết định thật của DefaultDecisionStrategy 2.2.0 (trước đợt A) trên bản deploy sau khi gỡ bộ máy chính sách (Epic 6D-C, R1, OPS-12).

Lọc đúng tập OPS-11: quyết định PRIMARY không fallback, tạo trước 08/12 (trước đợt A) và không phải lời gọi phát lại / ca thử (correlation_id '6d-%').
Mọi lời gọi của script này mang correlation_id '6d-r1-…' nên lần phát lại sau vẫn lọc ra đúng 255. Ngoài trạng thái, tỷ lệ, reasonCode còn kiểm
strategyName = DefaultDecisionStrategy (mã R1 chỉ chọn strategy qua Tadss:Routing).

Mỗi request đã lưu được dời giờ chơi và requestedAt cùng một bội số 7 ngày (giữ thứ trong tuần, giờ chơi, thời gian đặt trước),
mang reservationId mới và khóa idempotency mới, gửi từ BÊN TRONG container smashcourt-be bằng chính BaseUrl và khóa API của BE
(khóa không ra khỏi container). So trạng thái, tỷ lệ cọc, reasonCode với quyết định C# đã lưu (strategy_status khi runtime đã hạ cấp).

Dùng: python replay.py <thư mục kết quả>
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
  AND created_at < '2026-12-08' AND correlation_id NOT LIKE '6d-%'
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


def main():
    now = dt.datetime.now(dt.timezone.utc)
    data = rows()
    results = []
    for index, row in enumerate(data, start=1):
        earliest = min(parse(item["startTime"]) for item in row["request"]["items"])
        weeks = max(1, -(-((now + dt.timedelta(days=3)) - earliest).days // 7))
        body = shifted(row["request"], weeks)
        response, error = post(body, f"6d-r1-replay-{uuid.uuid4().hex}", f"6d-r1-replay-{row['decisionId']}")
        want = expected(row)
        got = None
        if response:
            deposit = response.get("deposit")
            got = {"status": response["status"], "rate": float(deposit["rate"]) if deposit and response["status"] == "APPROVED" else None,
                   "reasonCode": response["reasonCode"], "strategyName": response["strategyName"], "decisionId": response["decisionId"]}
        match = got is not None and got["strategyName"] == "DefaultDecisionStrategy" and got["status"] == want["status"] and (want["reasonCode"] is None or (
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
