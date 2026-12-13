"""Vector đối chiếu Python ↔ C# của `RiskAdjusted` từ đơn thật SmashCourt (Epic 6D-C, task T10): `RiskAdjustedReplayVectors.json`.

Dựng request bằng `replay.build_requests` (như RP-01; CSV đọc từ đường dẫn tham số, khóa ẩn danh ngẫu nhiên và không giữ lại gì từ nó) rồi chỉ giữ số đã
ẩn danh và **làm thô** (fix round 1 của T10, giảm khả năng truy ngược; kỳ vọng vẫn do `risk_table.score` tính trên đầu vào đã làm thô):
- số ngày đặt trước thay bằng mốc đầu ô (0 / 8 / 31 / 91 ngày): bảng `smashcourt-v1` có mọi ô đặt trước (0, 0) nên ô không đổi điểm; lead chi tiết, kể cả
  âm và ranh giới ô, kiểm ở file ca có tên và file 500 mẫu;
- tổng tiền làm tròn nửa lên tới bội số `PRICE_STEP` (10.000 đ);
- mỗi bộ đếm lịch sử chặn ở `COUNTER_CAP` (10): khách có hơn 10 lần một loại được gộp vào mốc 10;
- (T26) đơn có sự kiện có ngày sinh thêm một ca `replay-ev-NNN` kèm sự kiện: chỉ loại + **số ngày trước `requestedAt`** (làm tròn lên ngày, chặn ở
  `MAX_EVENT_DAYS` = 10 năm, thứ tự giữ nguyên), danh sách cắt ở sự kiện đầu tiên vượt bộ đếm đã chặn; 536 ca `replay-NNN` không có sự kiện giữ nguyên.
Không id, tên, email, điện thoại, chi nhánh, sân, đơn hay ngày giờ tuyệt đối. Ca sắp theo giá trị số
(mất thứ tự thời gian của đơn) và đánh số lại. Nền giả `APPROVED` với mức theo hạng của Default appsettings (`TIER_BASE_RATES`; vãng lai = STANDARD).

`replay_problems` kiểm file mà không cần CSV: khóa đúng từng cấp, kiểu và miền giá trị (mốc ô, bội số tiền, bộ đếm ≤ mức chặn), không chuỗi nào giống
UUID / email / ngày / số điện thoại, không số nào giống epoch / id (> 10⁹), kỳ vọng trùng bản tính lại từ chính đầu vào của file.
`refresh_document` tính lại kỳ vọng từ đầu vào đã có trong file (khi bảng / tham số / lược đồ kỳ vọng đổi; không cần CSV).
"""
from __future__ import annotations

import json
import re
import sys
from datetime import datetime, timezone
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path
from typing import Any

from evidence import replay
from evidence import risk_table as rt
from evidence import risk_vectors as rv
from evidence.anonymize import Anonymizer

TABLE = "smashcourt-v1"
SOURCE = "export_smashcourt_bookings.sql"
TIER_BASE_RATES = {"STANDARD": "0.5", "SILVER": "0.4", "GOLD": "0.3", "PLATINUM": "0.2", "DIAMOND": "0.2"}  # Default appsettings, PLATINUM/DIAMOND = Premium
REPLAY_NOW = datetime(2026, 12, 14, tzinfo=timezone.utc)  # chỉ để replay.build_requests tính số tuần dời; không dùng mốc đã dời
LEAD_MARKS = tuple(0 if index == 0 else (rt.LEAD_CELLS[index - 1][1] + 1) * rv.DAY for index in range(len(rt.LEAD_CELLS)))  # 0, 8, 31, 91 ngày
PRICE_STEP = 10_000
MAX_PRICE = 100_000_000
COUNTER_CAP = 10
MAX_NUMBER = 1_000_000_000  # số nguyên lớn hơn ⇒ giống epoch / id
MAX_EVENT_DAYS = 3650  # tuổi sự kiện tối đa chấp nhận trong file (10 năm)
REFRESH_COMMAND = "python -m evidence.risk_vectors --refresh-replay"
DOCUMENT_KEYS = {"_comment", "source", "replayableBookings", "thresholds", "cases"}
THRESHOLD_KEYS = {"NoShowReviewThreshold", "PaymentExpiryRejectThreshold"}
CASE_KEYS = {"id", "persona", "group", "table", "customer", "reservation", "base", "expected"}
CUSTOMER_KEYS = {"guest", "tier", "history"}
RESERVATION_KEYS = {"leadMinutes", "totalPrice", "currency"}
BASE_KEYS = {"source", "status", "rate"}
FORBIDDEN = {
    "UUID": re.compile(r"[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}"),
    "email": re.compile(r"[^\s@\"]+@[^\s@\"]+\.[A-Za-z]{2,}"),
    "ngày": re.compile(r"\d{4}-\d{2}-\d{2}|\d{1,2}/\d{1,2}/\d{4}|(?<!\d)(19|20)\d{2}(0[1-9]|1[0-2])(0[1-9]|[12]\d|3[01])(?!\d)"),
    "số điện thoại": re.compile(r"(?<!\d)(\+?84|0)\d{9}(?!\d)"),
    "epoch / id số": re.compile(r"(?<![\d.])\d{10,}(?![\d.])"),
}


def coarse_lead(lead_minutes: int) -> int:
    """Mốc đầu ô đặt trước của `lead_minutes` (ô theo `risk_table.lead_cell_index`)."""
    return LEAD_MARKS[rt.lead_cell_index(lead_minutes // rv.DAY)]


def coarse_price(total: Decimal) -> int:
    return int((total / PRICE_STEP).quantize(Decimal(1), rounding=ROUND_HALF_UP)) * PRICE_STEP


def replay_inputs(csv_path: Path | str) -> tuple[list[dict[str, Any]], int]:
    """Ca từ đơn thật (đã ẩn danh, làm thô) và số đơn replay được."""
    requests = replay.build_requests(replay.load_bookings(csv_path), Anonymizer(), "risk-vectors", REPLAY_NOW)
    rows, timed = [], []
    for entry in requests:
        customer, meta = entry["body"]["customer"], entry["meta"]
        counts = customer["history"]
        hist = tuple(min(counts[name], COUNTER_CAP) for name in
                     ("completedCount", "noShowCount", "cancelledCount", "lateCancelledCount", "paymentExpiredCount"))
        row = (hist, coarse_lead(meta["lead_time_minutes"]), coarse_price(Decimal(meta["total_price"])), customer["tier"], bool(customer["isGuest"]))
        rows.append(row)
        if ages := coarse_events(entry["body"]["requestedAt"], counts.get("events") or [], rv.history(*hist)):
            timed.append((*row, ages))
    rows.sort()
    timed.sort()

    def build(case_id: str, hist, lead, total, tier, guest) -> dict[str, Any]:
        return rv.case(case_id, "replay", rv.history(*hist), tier=tier, guest=guest, lead=lead, total=str(total), base=("stub", "APPROVED", TIER_BASE_RATES[tier]))

    cases = [build(f"replay-{index:03d}", *row) for index, row in enumerate(rows, start=1)]
    for index, (*row, ages) in enumerate(timed, start=1):  # T26: cùng đơn kèm sự kiện có ngày, tuổi tương đối
        item = build(f"replay-ev-{index:03d}", *row)
        item["customer"]["events"] = [{"type": kind, "ageMinutes": days * rv.DAY} for kind, days in ages]
        cases.append(item)
    return cases, len(requests)


def coarse_events(requested_at: str, events: list[dict[str, str]], hist: dict[str, int]) -> tuple[tuple[str, int], ...]:
    """Sự kiện của request (mới nhất trước) thành (loại, số ngày trước `requestedAt`, làm tròn lên ngày nên luôn ≥ 1 và giữ thứ tự); dừng ở sự kiện đầu
    tiên làm số sự kiện một loại vượt bộ đếm đã chặn (danh sách còn lại vẫn là phần mới nhất). Không giữ ngày tuyệt đối."""
    requested = datetime.fromisoformat(requested_at)
    kept: list[tuple[str, int]] = []
    for item in events:
        kind = item["type"]
        if sum(1 for other, _ in kept if other == kind) + 1 > hist[rt.EVENT_COUNTERS[kind]]:
            break
        seconds = (requested - datetime.fromisoformat(item["occurredAt"])).total_seconds()
        kept.append((kind, min(max(1, -int(-seconds // 86_400)), MAX_EVENT_DAYS)))
    return tuple(kept)


def _document(inputs: list[dict[str, Any]], replayable: int) -> dict[str, Any]:
    _, _, thresholds = rv.load_config()
    return {
        "_comment": f"Sinh bằng tools/evidence/risk_vector_replay.py từ CSV đơn thật SmashCourt (ngoài git), đã ẩn danh và làm thô: bộ đếm (chặn ở "
                    f"{COUNTER_CAP}), hạng, mốc đầu ô đặt trước, tổng tiền (bội số {PRICE_STEP}). Không sửa tay; tính lại kỳ vọng: {REFRESH_COMMAND}",
        "source": SOURCE,
        "replayableBookings": replayable,  # số đơn; ca `replay-ev-*` là bản kèm sự kiện của một phần các đơn đó
        "thresholds": thresholds,
        "cases": rv.with_expectations(inputs),
    }


def build_replay(csv_path: Path | str) -> dict[str, Any]:
    inputs, replayable = replay_inputs(csv_path)
    return _document(inputs, replayable)


def refresh_document(document: dict[str, Any]) -> dict[str, Any]:
    """Tính lại kỳ vọng (và phần đầu file) từ đầu vào đã có trong `document`; không cần CSV."""
    return _document([{key: value for key, value in item.items() if key != "expected"} for item in document["cases"]], document["replayableBookings"])


def _keys(where: str, node: Any, expected: set[str]) -> list[str]:
    if not isinstance(node, dict):
        return [f"{where}: phải là object"]
    return [f"{where}: {label} {sorted(keys)}" for label, keys in (("thiếu khóa", expected - set(node)), ("khóa lạ", set(node) - expected)) if keys]


def _is_int(value: Any, low: int, high: int) -> bool:
    return isinstance(value, int) and not isinstance(value, bool) and low <= value <= high


def _case_problems(item: Any) -> list[str]:
    """Lỗi cấu trúc / miền giá trị của một ca (đầu vào); rỗng = ca dùng được để tính lại kỳ vọng."""
    where = item.get("id") if isinstance(item, dict) else "?"
    problems = _keys(f"{where}", item, CASE_KEYS)
    if problems:
        return problems
    customer, reservation, base = item["customer"], item["reservation"], item["base"]
    timed = isinstance(item["id"], str) and item["id"].startswith("replay-ev-")
    problems += _keys(f"{where}.customer", customer, CUSTOMER_KEYS | ({"events"} if timed else set()))
    problems += _keys(f"{where}.reservation", reservation, RESERVATION_KEYS)
    problems += _keys(f"{where}.base", base, BASE_KEYS)
    if problems:
        return problems
    hist = customer["history"]
    problems += _keys(f"{where}.customer.history", hist, set(rt.COUNTERS))
    checks = {
        "id dạng replay-NNN / replay-ev-NNN": isinstance(item["id"], str) and re.fullmatch(r"replay-(ev-)?\d{3}", item["id"]) is not None,
        "sự kiện: 1…20 phần tử {type, ageMinutes}, bội số ngày, 1 ngày…10 năm, mới nhất trước, mỗi loại ≤ bộ đếm":
            not timed or _events_ok(customer["events"], hist),
        "persona null, group replay, bảng thật": (item["persona"], item["group"], item["table"]) == (None, "replay", TABLE),
        "guest kiểu bool": isinstance(customer["guest"], bool),
        "tier hợp lệ": customer["tier"] in TIER_BASE_RATES,
        f"bộ đếm nguyên 0…{COUNTER_CAP}": isinstance(hist, dict) and all(_is_int(value, 0, COUNTER_CAP) for value in hist.values()),
        "leadMinutes là mốc đầu ô": reservation["leadMinutes"] in LEAD_MARKS and _is_int(reservation["leadMinutes"], 0, LEAD_MARKS[-1]),
        f"totalPrice bội số {PRICE_STEP}": isinstance(reservation["totalPrice"], str) and re.fullmatch(r"\d+", reservation["totalPrice"]) is not None
        and int(reservation["totalPrice"]) % PRICE_STEP == 0 and int(reservation["totalPrice"]) <= MAX_PRICE,
        "tiền tệ VND": reservation["currency"] == "VND",
        "nền giả APPROVED theo hạng": base == {"source": "stub", "status": "APPROVED", "rate": TIER_BASE_RATES.get(customer["tier"])},
    }
    return problems + [f"{where}: sai {label}" for label, ok in checks.items() if not ok]


def _events_ok(events: Any, hist: Any) -> bool:
    if not isinstance(events, list) or not 1 <= len(events) <= 20 or not isinstance(hist, dict):
        return False
    if any(not isinstance(item, dict) or set(item) != {"type", "ageMinutes"} or item["type"] not in rt.EVENT_COUNTERS
           or not _is_int(item["ageMinutes"], rv.DAY, MAX_EVENT_DAYS * rv.DAY) or item["ageMinutes"] % rv.DAY for item in events):
        return False
    ages = [item["ageMinutes"] for item in events]
    return ages == sorted(ages) and all(sum(1 for item in events if item["type"] == kind) <= hist.get(name, 0) for kind, name in rt.EVENT_COUNTERS.items())


def _leaves(node: Any) -> list[Any]:
    if isinstance(node, dict):
        return [leaf for key, value in node.items() for leaf in (key, *_leaves(value))]
    if isinstance(node, list):
        return [leaf for value in node for leaf in _leaves(value)]
    return [node]


def replay_problems(document: Any) -> list[str]:
    """Lỗi của file vector đơn thật: cấu trúc / miền giá trị, chuỗi hay số giống định danh / ngày, kỳ vọng lệch bản tính lại. Rỗng = đạt."""
    problems = _keys("gốc", document, DOCUMENT_KEYS)
    if not isinstance(document, dict) or not isinstance(document.get("cases"), list):
        return problems + ["gốc: thiếu danh sách cases"]
    problems += _keys("thresholds", document.get("thresholds"), THRESHOLD_KEYS)
    if document.get("source") != SOURCE or not _is_int(document.get("replayableBookings"), 1, 100_000) \
            or document.get("replayableBookings") != sum(1 for item in document["cases"] if not str(item.get("id", "")).startswith("replay-ev-")):
        problems.append("gốc: source sai hoặc replayableBookings khác số ca")
    for leaf in _leaves(document):
        if isinstance(leaf, str):
            problems += [f"chuỗi giống {label}: {leaf[:12]}…" for label, pattern in FORBIDDEN.items() if pattern.search(leaf)]
        elif isinstance(leaf, (int, float)) and not isinstance(leaf, bool) and abs(leaf) > MAX_NUMBER:
            problems.append(f"số giống epoch / id: {str(leaf)[:4]}…")
    usable = []
    for item in document["cases"]:
        found = _case_problems(item)
        problems += found
        if not found:
            usable.append(item)
    if [item["id"] for item in usable] != sorted({item["id"] for item in usable}):
        problems.append("id ca trùng hoặc không theo thứ tự")
    recomputed = rv.with_expectations([{key: value for key, value in item.items() if key != "expected"} for item in usable])
    for item, again in zip(usable, recomputed):
        if not isinstance(item["expected"], dict) or set(item["expected"]) != set(again["expected"]):
            problems.append(f"{item['id']}: khóa của expected khác lược đồ kỳ vọng; chạy {REFRESH_COMMAND}")
        elif item["expected"] != again["expected"]:
            problems.append(f"{item['id']}: kỳ vọng lệch bản tính lại; chạy {REFRESH_COMMAND}")
    return problems


def _input_problems(document: Any) -> list[str]:
    if not isinstance(document, dict) or not isinstance(document.get("cases"), list) or not _is_int(document.get("replayableBookings"), 1, 100_000):
        return ["gốc: thiếu cases hoặc replayableBookings"]
    return [problem for item in document["cases"] for problem in _case_problems(item)]


def sync(path: Path, *, csv_path: Path | None = None, refresh: bool = False, check: bool = False) -> bool:
    """CLI của `risk_vectors` cho file đơn thật: `check` chỉ kiểm file đang có; `csv_path` dựng lại từ CSV; `refresh` tính lại kỳ vọng từ đầu vào
    trong file. Chỉ ghi khi `replay_problems` sạch; thiếu file hay có lỗi thì in lý do + lệnh sửa và trả False."""
    if check or csv_path is None:
        if not path.exists():
            print(f"{path}: THIẾU file vector đơn thật; dựng lại (máy có CSV): python -m evidence.risk_vectors --replay-csv <CSV>", file=sys.stderr)
            return False
        document = json.loads(path.read_text(encoding="utf-8"))
        if refresh and not check:
            problems = _input_problems(document)
            document = refresh_document(document) if not problems else document
    else:
        document = build_replay(csv_path)
    problems = replay_problems(document)
    for problem in problems:
        print(f"{path}: {problem}", file=sys.stderr)
    if check or problems:
        print(f"{path}: {'khớp' if not problems else 'LỆCH' + ('' if check else ' (không ghi)')}")
        return not problems
    path.write_text(rv.render(document), encoding="utf-8", newline="\n")
    print(f"Đã ghi {path} ({len(document['cases'])} ca)")
    return True
