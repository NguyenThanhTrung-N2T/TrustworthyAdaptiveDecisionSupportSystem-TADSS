"""Bảng rủi ro học offline cho strategy `RiskAdjusted` (Epic 6D-C, task T05; plan `spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md` Mục 3.2, Mục 5, Phụ lục A).

Ba phần, mỗi phần là hàm thuần (nhận dữ liệu làm đối số) để test được:

1. **Tái lập thăm dò 29/11 (`legacy_reproduce`, luật cũ, Phụ lục A.4).** Chép đúng mã thăm dò viết ngoài repo ngày 29/11 (khôi phục từ
   transcript phiên làm việc; mã gốc đã xóa): quần thể A.3 (`No Deposit`, `lead_time ≤ 180`, đặt từ 01/07/2015), bỏ dòng `requestedAt ≥ 01/09/2016`
   ngay lúc đọc; mốc ngày đầu mỗi tháng 08/2015…08/2016, `T` = mốc − 1 ngày; tập học = đơn đặt trong 180 ngày trước `T`, **kết thúc trước `T`**
   (ngày đến + số đêm < `T`) **và** đã biết kết quả trước `T` (ngày trạng thái + 1 ≤ `T`); prior tầng `toàn bộ → nhóm lịch sử → × nhóm đặt trước →
   × market_segment` (`M` = 20, gốc `(k + 0,5)/(n + 1)`), bằng chứng cá nhân `MCustomer` = 5; chấm đơn **đặt** trong tháng của mốc (01–08/2016);
   bootstrap 500 lần theo đơn, `random.Random(20261129)` dùng chung L1 rồi L2, KTC = phần tử thứ 12 và 487 của dãy đã sắp. Số học float như bản gốc.
2. **Luật mới (`evaluate_new`, Mục 3.2 + Mục 5).** Tập học: đơn đặt trong 180 ngày trước mốc cắt và `ngày đến + số đêm < mốc cắt` (mốc cắt = đầu dải
   − 1 ngày, giữ 24 giờ ân hạn của bản cũ); prior của khách là p̂ của **ô đặt trước** (ô gốc + 0–7, 8–30, 31–90, 91–180 ngày); bộ đếm theo miền
   (`DOMAINS`). Chỉ số trên **nhóm được định tuyến** (khách có `k > 0`) và toàn bộ khách (mô tả): Brier, BSS so với tỷ lệ chung của cùng nhóm trên
   tập học, AUC, `delta_r` của p̂; KTC 95 % bằng bootstrap theo khối tuần ISO của `requestedAt`, 2.000 lần, seed cố định. Hai cách học: `frozen`
   (một bảng học ở đầu dải, như bảng được deploy, đánh giá chính) và `monthly` (học lại mỗi tháng, độ nhạy).
   **Tập kiểm tra `requestedAt ∈ [01/09/2016, 01/03/2017)` chỉ mở một lần ở T12**: `population` bỏ các dòng từ 01/09/2016 trở đi và
   `ensure_outside_test_range` ném `TestRangeError` khi được yêu cầu chấm dải chạm tập kiểm tra (chỉ script đăng ký trước của T12 truyền `open_test_set=True`; CLI không có cờ này).
3. **Hàm chấm thuần `score`** (dùng lại ở T10 cho vector Python ↔ C#): p̂_ô = (k_ô + M·p̂_gốc)/(n_ô + M); p̂_khách = (k + MCustomer·p̂_ô)/(n + MCustomer);
   r_risk = RLo + (RHi − RLo)·clamp((p̂_khách − PLo)/(PHi − PLo), 0, 1); mức cuối = max(nền, r_risk) làm tròn 4 chữ số **nửa lên** (`ROUND_HALF_UP`,
   tương đương `MidpointRounding.AwayFromZero` với số dương); Z = số lần đến chơi đủ thêm nhỏ nhất để mức sau làm tròn ≤ nền (chạy lại đúng công thức,
   0 nếu đang không bị nâng, None nếu hơn 50). Số học `Decimal` (28 chữ số, gần `decimal` của C#); `k` có thể là số thực (tổng trọng số suy giảm
   `weighted_adverse` / `event_weight`, chỉ áp cho sự kiện thiệt hại, `n` không suy giảm — Mục 3.2 ý 4; `event_weight` chỉ dùng số nguyên nên trùng
   từng chữ số với C# `RiskEventWeight`), float đổi sang `Decimal` qua `repr`.
   Ngày đặt trước: số ngày nguyên (sàn); âm (đặt sau giờ chơi) vào ô 0–7; > 180 vào ô 91–180 (ô cuối mở) — T07 phải làm giống.

**Dạng bảng xuất** (`export_document`, file `risk_tables.json`), khớp `Tadss:Strategies:RiskAdjusted:Tables:{Id}` (T07 phản chiếu):

    {"Tadss": {"Strategies": {"RiskAdjusted": {"Tables": {
      "hotel-v1": {"Currency": "EUR", "LossCounters": ["Cancelled"], "ExposureCounters": ["Completed", "Cancelled"],
                   "Root": {"N": 0, "K": 0},
                   "LeadTimeCells": {"Days0To7": {"N": 0, "K": 0}, "Days8To30": {...}, "Days31To90": {...}, "Days91To180": {...}}},
      "smashcourt-v1": {...}}}}}}

Tên bộ đếm theo `CustomerHistory` của contract (bỏ hậu tố `Count`): `Completed`, `NoShow`, `Cancelled`, `LateCancelled`, `PaymentExpired`.
`hotel-v1` học từ dữ liệu trước 01/09/2016 (tập học luật mới tại mốc 31/08/2016); `smashcourt-v1` (VND): ô gốc mượn `n`, `k` của dải phát triển khách
sạn (đơn đặt 01/01–31/08/2016, nhãn L2; p̂ ≈ 0,28, "prior chủ quan hiệu chỉnh từ miền khác"), bốn ô đặt trước `n = k = 0`. Bảng chỉ chứa số đếm tổng hợp.

Chạy (từ `tools/`): `python -m evidence.risk_table --hotel-csv ../data/datasets/hotels.csv --out <thư mục>` (kiểm SHA-256 ghim trong `hotel_adapter`
trước khi đọc; lệch thì thoát 2). Ghi `risk_tables.json` và `risk_table_report.json` (chỉ số tổng hợp, không có dòng dữ liệu).
"""
from __future__ import annotations

import argparse
import hashlib
import json
import random
import sys
from collections import Counter, defaultdict
from dataclasses import dataclass
from datetime import date, timedelta
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path
from typing import Any, Iterable, Mapping, Sequence

from evidence import hotel_adapter, policy_metrics

# --- Đăng ký trước (Phụ lục A.3, Mục 5) ---
POP_START = date(2015, 7, 1)
LEAD_MAX = 180
WINDOW = timedelta(days=180)
GRACE = timedelta(days=1)  # mốc cắt = đầu dải − 24 giờ (outcomeGraceHours của bản thăm dò)
TEST_START = date(2016, 9, 1)
TEST_END = date(2017, 3, 1)
DEV_RANGE = (date(2016, 1, 1), date(2016, 5, 1))
CONFIRM_RANGE = (date(2016, 5, 1), date(2016, 9, 1))
SELECTION_RANGE = (DEV_RANGE[0], CONFIRM_RANGE[1])  # 8 tháng chọn tham số của A.4; nguồn ô gốc smashcourt-v1
BOOTSTRAP_ITERATIONS = 2000
BOOTSTRAP_SEED = 20261211

# --- Bản thăm dò 29/11 (luật cũ) ---
LEGACY_FIRST_ORIGIN = date(2015, 8, 1)
LEGACY_SCORED_FROM = date(2016, 1, 1)
LEGACY_M, LEGACY_M_CUSTOMER = 20.0, 5.0
LEGACY_BOOTSTRAP, LEGACY_SEED = 500, 20261129

RULE_LEGACY = "legacy"
RULE_NEW = "new"
MODE_FROZEN = "frozen"
MODE_MONTHLY = "monthly"
LOSS_STATUSES = ("Canceled", "No-Show")  # nhãn L2

# --- Bảng ---
COUNTERS = ("Completed", "NoShow", "Cancelled", "LateCancelled", "PaymentExpired")
LEAD_CELLS = (("Days0To7", 7), ("Days8To30", 30), ("Days31To90", 90), ("Days91To180", 180))
DOMAINS = {  # id bảng -> (LossCounters, ExposureCounters, Currency)
    "hotel-v1": (("Cancelled",), ("Completed", "Cancelled"), hotel_adapter.CURRENCY),
    "smashcourt-v1": (("NoShow", "LateCancelled"), ("Completed", "NoShow", "Cancelled", "LateCancelled"), "VND"),
}
RATE_DECIMALS = 4
Z_CAP = 50
_QUANTUM = Decimal(1).scaleb(-RATE_DECIMALS)


class TestRangeError(ValueError):
    """Yêu cầu chấm dải chạm tập kiểm tra cuối khi chưa được phép (chỉ mở một lần ở T12)."""

    __test__ = False  # không phải lớp test của pytest


@dataclass(frozen=True)
class Cell:
    n: int
    k: int


@dataclass(frozen=True)
class RiskTable:
    """Một bảng rủi ro: ô gốc + bốn ô đặt trước (theo `LEAD_CELLS`). Kiểm như `Validate()` của C#: đủ ô, số không âm, `k ≤ n`, ô gốc `n > 0`."""

    currency: str
    loss_counters: tuple[str, ...]
    exposure_counters: tuple[str, ...]
    root: Cell
    lead_cells: tuple[Cell, ...]

    def __post_init__(self) -> None:
        if len(self.lead_cells) != len(LEAD_CELLS):
            raise ValueError(f"bảng phải có đúng {len(LEAD_CELLS)} ô đặt trước, nhận {len(self.lead_cells)}")
        for cell in (self.root, *self.lead_cells):
            if cell.n < 0 or cell.k < 0 or cell.k > cell.n:
                raise ValueError(f"ô không hợp lệ (cần 0 ≤ k ≤ n): {cell}")
        if self.root.n == 0:
            raise ValueError("ô gốc phải có n > 0")
        for name in (*self.loss_counters, *self.exposure_counters):
            if name not in COUNTERS:
                raise ValueError(f"bộ đếm lạ: {name!r}")
        if not self.loss_counters or not self.exposure_counters:
            raise ValueError("LossCounters và ExposureCounters không được rỗng")


@dataclass(frozen=True)
class MappingParams:
    """Tham số ánh xạ của `RiskAdjusted` (Mục 3.2); số `Decimal`."""

    p_lo: Decimal
    p_hi: Decimal
    r_lo: Decimal
    r_hi: Decimal
    m: Decimal
    m_customer: Decimal

    def __post_init__(self) -> None:
        if self.p_lo >= self.p_hi:
            raise ValueError("PLo phải nhỏ hơn PHi")
        if self.r_lo > self.r_hi or self.r_lo < 0 or self.r_hi > 1:
            raise ValueError("cần 0 ≤ RLo ≤ RHi ≤ 1")
        if self.m <= 0 or self.m_customer <= 0:
            raise ValueError("M và MCustomer phải dương")


STARTING_PARAMS = MappingParams(Decimal("0.10"), Decimal("0.40"), Decimal("0.2"), Decimal("0.8"), Decimal(20), Decimal(5))  # tham số khởi điểm, T11 chọn lại
BASE_RATE_STANDARD = Decimal("0.5")


@dataclass(frozen=True)
class Score:
    """Kết quả chấm một khách: `rate` đã làm tròn; `completions_to_base` là Z (0 = không bị nâng, None = hơn 50 lần)."""

    cell_p: Decimal
    customer_p: Decimal
    r_risk: Decimal
    rate: Decimal
    raised: bool
    completions_to_base: int | None


def _dec(value: int | float | Decimal | str) -> Decimal:
    if isinstance(value, Decimal):
        number = value
    elif isinstance(value, bool):
        raise ValueError("giá trị số không được là bool")
    elif isinstance(value, float):
        number = Decimal(repr(value))
    else:
        number = Decimal(value)
    if not number.is_finite():
        raise ValueError(f"giá trị không hữu hạn: {value!r}")
    return number


def lead_cell_index(lead_days: int | float) -> int:
    """Ô đặt trước theo số ngày nguyên (sàn): ≤ 7 ⇒ 0, ≤ 30 ⇒ 1, ≤ 90 ⇒ 2, còn lại ⇒ 3 (âm vào ô đầu, > 180 vào ô cuối)."""
    days = int(lead_days // 1)
    for index, (_, upper) in enumerate(LEAD_CELLS):
        if days <= upper:
            return index
    return len(LEAD_CELLS) - 1


def round_rate(value: Decimal) -> Decimal:
    return value.quantize(_QUANTUM, rounding=ROUND_HALF_UP)


def cell_probability(table: RiskTable, params: MappingParams, lead_days: int | float) -> Decimal:
    root_p = Decimal(table.root.k) / Decimal(table.root.n)
    cell = table.lead_cells[lead_cell_index(lead_days)]
    return (Decimal(cell.k) + params.m * root_p) / (Decimal(cell.n) + params.m)


def customer_probability(cell_p: Decimal, params: MappingParams, n: int | float | Decimal, k: int | float | Decimal) -> Decimal:
    n_value, k_value = _dec(n), _dec(k)
    if n_value < 0 or k_value < 0 or k_value > n_value:
        raise ValueError(f"cần 0 ≤ k ≤ n, nhận n={n!r}, k={k!r}")
    return (k_value + params.m_customer * cell_p) / (n_value + params.m_customer)


def risk_rate(customer_p: Decimal, params: MappingParams) -> Decimal:
    position = min(max((customer_p - params.p_lo) / (params.p_hi - params.p_lo), Decimal(0)), Decimal(1))
    return params.r_lo + (params.r_hi - params.r_lo) * position


def final_rate(base_rate: Decimal, r: Decimal) -> Decimal:
    """C2: rủi ro chỉ đẩy cọc lên."""
    return round_rate(max(base_rate, r))


def completions_to_base(cell_p: Decimal, params: MappingParams, base_rate: Decimal, n: int | float | Decimal, k: int | float | Decimal) -> int | None:
    """Z nhỏ nhất (0…50) để mức sau làm tròn với `n + Z` ≤ nền, chạy lại đúng công thức; None nếu hơn 50 lần."""
    for extra in range(Z_CAP + 1):
        if final_rate(base_rate, risk_rate(customer_probability(cell_p, params, _dec(n) + extra, k), params)) <= base_rate:
            return extra
    return None


def score(table: RiskTable, params: MappingParams, base_rate: int | float | Decimal | str, n: int | float | Decimal, k: int | float | Decimal, lead_days: int | float) -> Score:
    """Hàm chấm thuần (T10 dùng để sinh vector đối chiếu). P8 (2 lần không đến) là `NEED_APPROVAL` của nền: strategy không gọi hàm này."""
    base = _dec(base_rate)
    if not Decimal(0) <= base <= Decimal(1):
        raise ValueError(f"mức nền phải trong [0, 1], nhận {base_rate!r}")
    cell_p = cell_probability(table, params, lead_days)
    customer_p = customer_probability(cell_p, params, n, k)
    r = risk_rate(customer_p, params)
    rate = final_rate(base, r)
    return Score(cell_p, customer_p, r, rate, rate > base, completions_to_base(cell_p, params, base, n, k))


# --- Suy giảm theo thời gian (T26): thuật toán số nguyên dùng chung với C# `RiskEventWeight`, từng bước giống hệt ---
TICKS_PER_DAY = 864_000_000_000  # tick 100 ns của .NET
WEIGHT_DECIMALS = 12
_FIXED = 10**40  # dấu chấm cố định bên trong
_LN2_FIXED = 6931471805599453094172321214581765680755  # sàn(ln 2 · 10^40)
_MAX_HALVINGS = 64  # từ 64 lần nửa đời trở lên trọng số < 2^-64, làm tròn 12 chữ số ra 0


def event_weight(age_ticks: int, half_life_days: int) -> Decimal:
    """Trọng số `0,5^(tuổi / HalfLifeDays)` của một sự kiện thiệt hại, tuổi tính bằng tick (.NET, 100 ns), làm tròn nửa lên 12 chữ số.

    Chỉ dùng số nguyên không âm (chia sàn = chia cắt của C# `BigInteger`), nên C# `RiskEventWeight.Of` cho cùng giá trị tới từng chữ số:
    `q, r = divmod(tuổi, HalfLifeDays·TICKS_PER_DAY)`; `y = r·ln2 / mẫu` ở dấu chấm cố định 10^40; `e^y` theo chuỗi Taylor (số hạng
    `t·y / (10^40·i)` tới khi bằng 0); `2^-(r/mẫu) = 10^80 / e^y`; chia sàn cho `2^q`; làm tròn nửa lên về 12 chữ số. Tuổi 0 ⇒ 1; đúng một nửa
    đời ⇒ 0,5; từ 64 nửa đời ⇒ 0."""
    if isinstance(age_ticks, bool) or isinstance(half_life_days, bool) or age_ticks < 0 or half_life_days <= 0:
        raise ValueError("tuổi phải ≥ 0 và HalfLifeDays phải > 0")
    halvings, rest = divmod(age_ticks, half_life_days * TICKS_PER_DAY)
    if halvings >= _MAX_HALVINGS:
        return Decimal(0).scaleb(-WEIGHT_DECIMALS)
    y = rest * _LN2_FIXED // (half_life_days * TICKS_PER_DAY)
    total, term, index = _FIXED, _FIXED, 1
    while True:
        term = term * y // (_FIXED * index)
        if term == 0:
            break
        total += term
        index += 1
    value = (_FIXED * _FIXED // total) >> halvings
    return Decimal((value * 10**WEIGHT_DECIMALS + _FIXED // 2) // _FIXED).scaleb(-WEIGHT_DECIMALS)


def decay_weight(age_days: float, half_life_days: float) -> float:
    """`event_weight` theo số ngày (float, cho phân tích offline); `HalfLifeDays` phải là số nguyên ngày như cấu hình C#."""
    if age_days < 0 or half_life_days <= 0 or half_life_days != int(half_life_days):
        raise ValueError("tuổi phải ≥ 0 và HalfLifeDays phải là số nguyên > 0")
    return float(event_weight(int((_dec(age_days) * TICKS_PER_DAY).to_integral_value(rounding=ROUND_HALF_UP)), int(half_life_days)))


# Loại sự kiện của contract v3 ↔ tên bộ đếm của bảng
EVENT_COUNTERS = {"COMPLETED": "Completed", "NO_SHOW": "NoShow", "CANCELLED": "Cancelled", "LATE_CANCELLED": "LateCancelled",
                  "PAYMENT_EXPIRED": "PaymentExpired"}


def weighted_adverse(table: RiskTable, history: Mapping[str, int], events: Sequence[tuple[str, int]], half_life_days: int) -> Decimal:
    """`k` có trọng số (Mục 3.2 ý 4): `events` = (loại, tuổi tính bằng tick), mới nhất trước. Không có sự kiện ⇒ `k` = tổng bộ đếm (như trước T26).
    Mỗi sự kiện thiệt hại trong danh sách mang trọng số theo tuổi của nó; thiệt hại ngoài danh sách (bộ đếm − số sự kiện cùng loại) lấy trọng số
    của sự kiện cũ nhất trong danh sách. `n` không suy giảm (không qua hàm này)."""
    _, count = customer_counts(table, history)
    if not events:
        return count
    loss = [age for kind, age in events if EVENT_COUNTERS[kind] in table.loss_counters]
    outside = int(count) - len(loss)
    if outside < 0:
        raise ValueError("số sự kiện thiệt hại vượt bộ đếm")
    return sum((event_weight(age, half_life_days) for age in loss), Decimal(0)) + outside * event_weight(events[-1][1], half_life_days)


def customer_counts(table: RiskTable, history: Mapping[str, int | float | Decimal]) -> tuple[Decimal, Decimal]:
    """(n, k) của khách theo bộ đếm của miền: k = tổng `LossCounters`, n = tổng `ExposureCounters` (khóa thiếu tính 0, khóa lạ báo lỗi)."""
    unknown = set(history) - set(COUNTERS)
    if unknown:
        raise ValueError(f"bộ đếm lạ: {sorted(unknown)}")
    n = sum((_dec(history.get(name, 0)) for name in table.exposure_counters), Decimal(0))
    k = sum((_dec(history.get(name, 0)) for name in table.loss_counters), Decimal(0))
    return n, k


# ---------------------------------------------------------------- dữ liệu khách sạn


@dataclass(frozen=True)
class Booking:
    """Một đơn trong quần thể A.3 (chỉ cột dùng cho học/chấm). `end` = ngày đến + số đêm; `known` = ngày trạng thái + 1 (outcome biết từ đầu ngày sau)."""

    requested: date
    arrival: date
    end: date
    lead: int
    status: str
    known: date
    prev_c: int
    prev_ok: int
    segment: str
    price: Decimal = Decimal(0)  # T11: adr × số đêm (EUR, 2 chữ số) như `hotel_adapter`, cho ngưỡng đơn lớn của Default
    member: bool = False  # T11: `is_repeated_guest = 1` (hotel_adapter: còn lại là khách vãng lai, không vào RiskAdjusted)

    @property
    def loss(self) -> int:
        return int(self.status in LOSS_STATUSES)

    def history(self) -> dict[str, int]:
        return {"Completed": self.prev_ok, "Cancelled": self.prev_c}  # hotel_adapter: completedCount, cancelledCount


def verify_dataset(path: Path | str) -> str:
    """SHA-256 của file khách sạn phải khớp bản ghim trong `hotel_adapter`; trả mã băm, lệch thì `ValueError`."""
    digest = hashlib.sha256(Path(path).read_bytes()).hexdigest()
    if digest != hotel_adapter.SOURCE_SHA256:
        raise ValueError(f"SHA-256 của dataset khách sạn không khớp: {digest} != {hotel_adapter.SOURCE_SHA256}")
    return digest


def population(rows: Iterable[hotel_adapter.HotelRow], open_test_set: bool = False) -> tuple[list[Booking], dict[str, int]]:
    """Quần thể A.3 theo đúng thứ tự lọc của bản thăm dò; dòng từ 01/09/2016 bị bỏ NGAY (trước mọi phép đếm theo nhãn) trừ khi `open_test_set` (T12)."""
    stats: Counter[str] = Counter()
    upper = TEST_END if open_test_set else TEST_START
    kept: list[Booking] = []
    for row in rows:
        stats["raw"] += 1
        if row.arrival is None:
            stats["bad_date"] += 1
            continue
        requested = row.arrival - timedelta(days=row.lead_time)
        if requested >= upper:
            stats["dropped_test_or_later"] += 1
            continue
        if row.deposit_type != "No Deposit":
            stats["not_no_deposit"] += 1
            continue
        if row.lead_time > LEAD_MAX:
            stats["lead_over_180"] += 1
            continue
        if requested < POP_START:
            stats["requested_before_2015_07"] += 1
            continue
        stats["kept"] += 1
        kept.append(Booking(
            requested=requested, arrival=row.arrival, end=row.arrival + timedelta(days=max(row.nights, 0)), lead=row.lead_time, status=row.reservation_status,
            known=row.reservation_status_date + timedelta(days=1), prev_c=row.previous_cancellations, prev_ok=row.previous_bookings_not_canceled, segment=row.market_segment,
            price=(row.adr * max(row.nights, 0)).quantize(Decimal("0.01"), rounding=ROUND_HALF_UP), member=row.is_repeated_guest == 1,
        ))
    return kept, dict(stats)


def ensure_outside_test_range(start: date, end: date, open_test_set: bool = False) -> None:
    """Chặn chấm dải `[start, end)` chạm tập kiểm tra `[01/09/2016, 01/03/2017)` khi chưa được phép."""
    if start >= end:
        raise ValueError(f"dải rỗng: {start} … {end}")
    if not open_test_set and start < TEST_END and end > TEST_START:
        raise TestRangeError(f"dải {start} … {end} chạm tập kiểm tra [{TEST_START}, {TEST_END}): chỉ mở một lần ở T12 bằng script đăng ký trước")


def training_rows(bookings: Iterable[Booking], cutoff: date, rule: str) -> list[Booking]:
    """Tập học tại mốc cắt: đặt trong 180 ngày trước mốc và kết thúc trước mốc; `legacy` thêm "đã biết kết quả trước mốc" (ngày trạng thái + 1 ≤ mốc)."""
    if rule not in (RULE_LEGACY, RULE_NEW):
        raise ValueError(f"rule phải là {RULE_LEGACY} hoặc {RULE_NEW}, nhận {rule!r}")
    chosen = [b for b in bookings if cutoff - WINDOW <= b.requested < cutoff and b.end < cutoff]
    return [b for b in chosen if b.known <= cutoff] if rule == RULE_LEGACY else chosen


def learn_table(training: Iterable[Booking], table_id: str = "hotel-v1") -> RiskTable:
    """Đếm nhãn L2 ở ô gốc và ô đặt trước của tập học; bộ đếm, tiền tệ theo `DOMAINS[table_id]`."""
    loss_counters, exposure_counters, currency = DOMAINS[table_id]
    root = [0, 0]
    cells = [[0, 0] for _ in LEAD_CELLS]
    for booking in training:
        for counts in (root, cells[lead_cell_index(booking.lead)]):
            counts[0] += 1
            counts[1] += booking.loss
    return RiskTable(currency, loss_counters, exposure_counters, Cell(*root), tuple(Cell(*c) for c in cells))


def _next_month(day: date) -> date:
    return date(day.year + day.month // 12, day.month % 12 + 1, 1)


def _month_starts(start: date, end: date) -> list[date]:
    months, current = [], date(start.year, start.month, 1)
    while current < end:
        months.append(current)
        current = _next_month(current)
    return months


# ---------------------------------------------------------------- luật mới: đánh giá


def _summarize(records: Sequence[tuple[float, float | None, int, tuple[int, int]]], seed: int, iterations: int) -> dict[str, Any]:
    """Chỉ số của một nhóm: `records` = (p̂, tỷ lệ nền của mốc, nhãn, khối tuần). Bootstrap theo khối tuần ISO, gộp sẵn theo khối."""
    scores = [r[0] for r in records]
    labels = [r[2] for r in records]
    result: dict[str, Any] = {"n": len(records), "positives": sum(labels)}
    if not records:
        return result
    usable = [r for r in records if r[1] is not None]
    blocks: dict[tuple[int, int], list[Any]] = defaultdict(lambda: [0.0, 0.0, Counter(), Counter()])
    for p, base, y, block in records:
        aggregate = blocks[block]
        if base is not None:
            aggregate[0] += (p - y) ** 2
            aggregate[1] += (base - y) ** 2
        aggregate[2 if y else 3][p] += 1
    sum_model = sum(a[0] for a in blocks.values())
    sum_base = sum(a[1] for a in blocks.values())
    result["brier_model"] = sum_model / len(usable) if usable else None
    result["brier_base"] = sum_base / len(usable) if usable else None
    result["bss"] = 1 - sum_model / sum_base if usable and sum_base > 0 else None
    point = policy_metrics.auc(scores, labels)
    result["auc"], result["auc_undefined"] = point.value, point.reason
    result["delta_r"] = policy_metrics.delta_r(scores, labels)
    rnd = random.Random(seed)
    keys = sorted(blocks)
    bss_samples, auc_samples = [], []
    for _ in range(iterations):
        model = base = 0.0
        positives: Counter[float] = Counter()
        negatives: Counter[float] = Counter()
        for _ in keys:
            aggregate = blocks[rnd.choice(keys)]
            model += aggregate[0]
            base += aggregate[1]
            positives.update(aggregate[2])
            negatives.update(aggregate[3])
        if base > 0:
            bss_samples.append(1 - model / base)
        if positives and negatives and len(set(positives) | set(negatives)) > 1:
            auc_samples.append(policy_metrics.auc_from_counts(positives, negatives))
    result["bss_ci95"] = policy_metrics.ci95(bss_samples)
    result["auc_ci95"] = policy_metrics.ci95(auc_samples)
    result["blocks"] = len(keys)
    return result


def evaluate_new(
    bookings: Sequence[Booking], start: date, end: date, mode: str = MODE_FROZEN, params: MappingParams = STARTING_PARAMS,
    table_id: str = "hotel-v1", seed: int = BOOTSTRAP_SEED, iterations: int = BOOTSTRAP_ITERATIONS, *, open_test_set: bool = False,
) -> dict[str, Any]:
    """Luật mới trên đơn đặt trong `[start, end)`: `frozen` học một bảng ở đầu dải, `monthly` học lại đầu mỗi tháng. Nhóm `routed` = khách có `k > 0`."""
    ensure_outside_test_range(start, end, open_test_set)
    if mode not in (MODE_FROZEN, MODE_MONTHLY):
        raise ValueError(f"mode phải là {MODE_FROZEN} hoặc {MODE_MONTHLY}, nhận {mode!r}")
    segments = [(start, end)] if mode == MODE_FROZEN else [(max(month, start), min(_next_month(month), end)) for month in _month_starts(start, end)]
    groups: dict[str, list[tuple[float, float | None, int, tuple[int, int]]]] = {"routed": [], "all": []}
    trained: list[dict[str, Any]] = []
    for seg_start, seg_end in segments:
        cutoff = seg_start - GRACE
        training = training_rows(bookings, cutoff, RULE_NEW)
        table = learn_table(training, table_id)
        routed_training = [b for b in training if customer_counts(table, b.history())[1] > 0]
        base_all = table.root.k / table.root.n
        base_routed = sum(b.loss for b in routed_training) / len(routed_training) if routed_training else None
        trained.append({"cutoff": cutoff.isoformat(), "training_n": table.root.n, "training_k": table.root.k,
                        "routed_training_n": len(routed_training), "base_all": base_all, "base_routed": base_routed})
        cache: dict[tuple[int, Decimal, Decimal], float] = {}
        for booking in bookings:
            if not seg_start <= booking.requested < seg_end:
                continue
            n, k = customer_counts(table, booking.history())
            key = (lead_cell_index(booking.lead), n, k)
            if key not in cache:
                cache[key] = float(customer_probability(cell_probability(table, params, booking.lead), params, n, k))
            block = booking.requested.isocalendar()[:2]
            groups["all"].append((cache[key], base_all, booking.loss, block))
            if k > 0:
                groups["routed"].append((cache[key], base_routed, booking.loss, block))
    return {
        "range": [start.isoformat(), end.isoformat()], "mode": mode, "tables": trained,
        "routed": _summarize(groups["routed"], seed, iterations), "all": _summarize(groups["all"], seed, iterations),
    }


# ---------------------------------------------------------------- luật cũ: tái lập A.4


def _legacy_label(b: Booking, scheme: str) -> tuple[bool, bool]:
    if scheme == "L1":
        return b.status in ("Check-Out", "No-Show"), b.status == "No-Show"
    return b.status in ("Check-Out", "No-Show", "Canceled"), b.status in LOSS_STATUSES


def _legacy_keys(b: Booking) -> list[tuple[str, ...]]:
    history = "has_cancel" if b.prev_c > 0 else "has_completed" if b.prev_ok > 0 else "no_history"
    lead = LEAD_CELLS[lead_cell_index(b.lead)][0]
    return [("g",), ("h", history), ("hl", history, lead), ("hls", history, lead, b.segment)]


def _legacy_predict(counts: Mapping[tuple[str, ...], list[int]], b: Booking, scheme: str) -> float:
    keys = _legacy_keys(b)
    n0, k0 = counts.get(keys[0], (0, 0))
    p = (k0 + 0.5) / (n0 + 1.0)
    for key in keys[1:]:
        n, k = counts.get(key, (0, 0))
        p = (k + LEGACY_M * p) / (n + LEGACY_M)
    k_i, n_i = (0, b.prev_ok) if scheme == "L1" else (b.prev_c, b.prev_c + b.prev_ok)  # L1: dataset không có bộ đếm không đến
    return (k_i + LEGACY_M_CUSTOMER * p) / (n_i + LEGACY_M_CUSTOMER)


def _brier(scores: Sequence[float], labels: Sequence[int]) -> float:
    return sum((s - y) ** 2 for s, y in zip(scores, labels)) / len(labels)


def legacy_reproduce(bookings: Sequence[Booking]) -> dict[str, Any]:
    """Chạy lại đúng bản thăm dò 29/11 (xem docstring module). `missing_outcome` đếm đơn trong cửa sổ đã kết thúc nhưng chưa biết kết quả."""
    pooled: dict[str, tuple[list[float], list[int], list[float]]] = {"L1": ([], [], []), "L2": ([], [], [])}
    monthly: dict[str, list[dict[str, Any]]] = {"L1": [], "L2": []}
    missing: dict[str, int] = {}
    for origin in _month_starts(LEGACY_FIRST_ORIGIN, TEST_START):
        cutoff = origin - GRACE
        visible = training_rows(bookings, cutoff, RULE_LEGACY)
        missing[origin.isoformat()] = len(training_rows(bookings, cutoff, RULE_NEW)) - len(visible)
        if origin < LEGACY_SCORED_FROM:
            continue
        scored = [b for b in bookings if origin <= b.requested < _next_month(origin)]
        for scheme in ("L1", "L2"):
            matured = [b for b in visible if _legacy_label(b, scheme)[0]]
            if not matured:
                continue
            counts: dict[tuple[str, ...], list[int]] = defaultdict(lambda: [0, 0])
            for b in matured:
                for key in _legacy_keys(b):
                    counts[key][0] += 1
                    counts[key][1] += int(_legacy_label(b, scheme)[1])
            base = counts[("g",)][1] / counts[("g",)][0]
            evaluated = [b for b in scored if _legacy_label(b, scheme)[0]]
            labels = [int(_legacy_label(b, scheme)[1]) for b in evaluated]
            scores = [_legacy_predict(counts, b, scheme) for b in evaluated]
            if not evaluated:
                continue
            model_brier, base_brier = _brier(scores, labels), _brier([base] * len(labels), labels)
            monthly[scheme].append({"origin": origin.isoformat(), "n": len(labels), "positives": sum(labels),
                                    "bss": 1 - model_brier / base_brier if base_brier > 0 else None, "auc": policy_metrics.auc(scores, labels).value})
            pooled[scheme][0].extend(scores)
            pooled[scheme][1].extend(labels)
            pooled[scheme][2].extend([base] * len(labels))
    rnd = random.Random(LEGACY_SEED)  # dùng chung L1 rồi L2 như bản gốc
    result: dict[str, Any] = {"missing_outcome": missing, "monthly": monthly, "pooled": {}}
    for scheme, (scores, labels, bases) in pooled.items():
        if not labels:
            continue
        model_brier, base_brier = _brier(scores, labels), _brier(bases, labels)
        boots = []
        indices = list(range(len(labels)))
        for _ in range(LEGACY_BOOTSTRAP):
            sample = [rnd.choice(indices) for _ in indices]
            model = sum((scores[i] - labels[i]) ** 2 for i in sample)
            base = sum((bases[i] - labels[i]) ** 2 for i in sample)
            boots.append(1 - model / base if base > 0 else 0.0)
        boots.sort()
        low, high = int(LEGACY_BOOTSTRAP * 0.025), LEGACY_BOOTSTRAP - 1 - int(LEGACY_BOOTSTRAP * 0.025)
        result["pooled"][scheme] = {"n": len(labels), "positives": sum(labels), "brier_model": model_brier, "brier_base": base_brier,
                                    "bss": 1 - model_brier / base_brier, "bss_ci95": [boots[low], boots[high]], "auc": policy_metrics.auc(scores, labels).value}
    return result


# ---------------------------------------------------------------- xuất bảng


def hotel_table(bookings: Sequence[Booking]) -> RiskTable:
    """`hotel-v1`: bảng đóng băng học (luật mới) tại mốc 31/08/2016 từ đơn đặt trước 01/09/2016."""
    return learn_table(training_rows(bookings, TEST_START - GRACE, RULE_NEW), "hotel-v1")


def smashcourt_table(bookings: Sequence[Booking]) -> RiskTable:
    """`smashcourt-v1`: ô gốc mượn n, k (nhãn L2) của đơn khách sạn đặt trong dải chọn tham số 01/01–31/08/2016; bốn ô đặt trước n = k = 0."""
    chosen = [b for b in bookings if SELECTION_RANGE[0] <= b.requested < SELECTION_RANGE[1]]
    loss_counters, exposure_counters, currency = DOMAINS["smashcourt-v1"]
    return RiskTable(currency, loss_counters, exposure_counters, Cell(len(chosen), sum(b.loss for b in chosen)), tuple(Cell(0, 0) for _ in LEAD_CELLS))


def table_document(table: RiskTable) -> dict[str, Any]:
    return {
        "Currency": table.currency, "LossCounters": list(table.loss_counters), "ExposureCounters": list(table.exposure_counters),
        "Root": {"N": table.root.n, "K": table.root.k},
        "LeadTimeCells": {name: {"N": cell.n, "K": cell.k} for (name, _), cell in zip(LEAD_CELLS, table.lead_cells)},
    }


def export_document(tables: Mapping[str, RiskTable]) -> dict[str, Any]:
    return {"Tadss": {"Strategies": {"RiskAdjusted": {"Tables": {table_id: table_document(table) for table_id, table in tables.items()}}}}}


def run(hotel_csv: Path, out_dir: Path, iterations: int = BOOTSTRAP_ITERATIONS) -> dict[str, Any]:
    digest = verify_dataset(hotel_csv)
    bookings, stats = population(hotel_adapter.load_rows(hotel_csv))
    tables = {"hotel-v1": hotel_table(bookings), "smashcourt-v1": smashcourt_table(bookings)}
    report = {
        "dataset": {"sha256": digest, "filters": stats},
        "legacy": legacy_reproduce(bookings),
        "new_rule": {
            "params": {name: str(value) for name, value in vars(STARTING_PARAMS).items()},
            "bootstrap": {"unit": "ISO week of requestedAt", "iterations": iterations, "seed": BOOTSTRAP_SEED},
            "development": {mode: evaluate_new(bookings, *DEV_RANGE, mode, iterations=iterations) for mode in (MODE_FROZEN, MODE_MONTHLY)},
            "confirmation": {mode: evaluate_new(bookings, *CONFIRM_RANGE, mode, iterations=iterations) for mode in (MODE_FROZEN, MODE_MONTHLY)},
        },
        "tables": {"hotel-v1": {"cutoff": (TEST_START - GRACE).isoformat(), "window_days": WINDOW.days, "rule": RULE_NEW},
                   "smashcourt-v1": {"root_source": "hotel L2, requestedAt in " + "…".join(d.isoformat() for d in SELECTION_RANGE)}},
    }
    out_dir.mkdir(parents=True, exist_ok=True)
    (out_dir / "risk_tables.json").write_text(json.dumps(export_document(tables), indent=2) + "\n", encoding="utf-8")
    (out_dir / "risk_table_report.json").write_text(json.dumps(report, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    return report


def _fmt(value: float | None, sign: bool = True) -> str:
    return "  -   " if value is None else (f"{value:+.3f}" if sign else f"{value:.3f}")


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python -m evidence.risk_table", description="Tái lập thăm dò A.4, đánh giá luật mới (dải 01–04 và 05–08/2016), xuất bảng rủi ro.")
    parser.add_argument("--hotel-csv", type=Path, required=True, help="hotels.csv (SHA-256 ghim trong hotel_adapter)")
    parser.add_argument("--out", type=Path, required=True, help="thư mục ghi risk_tables.json và risk_table_report.json")
    parser.add_argument("--iterations", type=int, default=BOOTSTRAP_ITERATIONS, help="số lần bootstrap của luật mới (mặc định 2000)")
    arguments = parser.parse_args(argv)
    try:
        report = run(arguments.hotel_csv, arguments.out, arguments.iterations)
    except (OSError, ValueError) as error:
        print(f"LỖI: {error}", file=sys.stderr)
        return 2
    print("Lọc:", json.dumps(report["dataset"]["filters"]))
    for scheme, pooled in report["legacy"]["pooled"].items():
        low, high = pooled["bss_ci95"]
        months = ", ".join(_fmt(m["bss"]) for m in report["legacy"]["monthly"][scheme])
        print(f"Luật cũ {scheme}: n={pooled['n']} pos={pooled['positives']} BSS {_fmt(pooled['bss'])} ({_fmt(low)}; {_fmt(high)}) AUC {_fmt(pooled['auc'], False)} | tháng: {months}")
    for range_name in ("development", "confirmation"):
        for mode, result in report["new_rule"][range_name].items():
            for group in ("routed", "all"):
                g = result[group]
                print(f"Luật mới {range_name}/{mode}/{group}: n={g['n']} pos={g['positives']} BSS {_fmt(g.get('bss'))} "
                      f"({_fmt(g.get('bss_ci95', {}).get('low'))}; {_fmt(g.get('bss_ci95', {}).get('high'))}) AUC {_fmt(g.get('auc'), False)}")
    print(f"Đã ghi {arguments.out / 'risk_tables.json'} và {arguments.out / 'risk_table_report.json'}")
    return 0


if __name__ == "__main__":
    for stream in (sys.stdout, sys.stderr):  # console Windows mặc định không phải UTF-8
        stream.reconfigure(encoding="utf-8", errors="replace")
    sys.exit(main())
