"""Mở tập kiểm tra khách sạn ĐÚNG MỘT LẦN theo đăng ký trước (Epic 6D-C: viết ở T11, chạy ở T12; plan Mục 4.2, Mục 5 ý 6, PT-07).

Đăng ký trước: `docs/research/PREREGISTRATION_RISK_ADJUSTED.md` (bộ tham số, luật quyết định, SHA-256 của file này và của dataset). Đây là chỗ DUY NHẤT
trong `tools/` được truyền `open_test_set=True` (pytest kiểm). Script:
1. kiểm cấu hình: tham số `Tadss:Strategies:RiskAdjusted` trong `appsettings.json` phải đúng bộ đã đăng ký; lệch ⇒ thoát 2, chưa đọc dữ liệu;
2. kiểm khóa: thư mục kết quả đã có `result.json` ⇒ từ chối (thoát 3); chạy lại chỉ khi có `--force-rerun --reason "..."`, bản cũ được giữ
   (`result.<thời điểm UTC>.json`) và lý do ghi vào `rerun-log.jsonl` (nhật ký phải nêu trong báo cáo);
3. `--dry-run`: in kế hoạch rồi dừng, **không đọc dataset** (không mở dải kiểm tra);
4. chạy thật: kiểm SHA-256 dataset, dựng quần thể A.3 có cả dải kiểm tra, học bảng đóng băng tại 31/08/2016 và đối chiếu với `hotel-v1` của
   appsettings (lệch ⇒ thoát 2, chưa tính chỉ số), rồi tính G-B / G-C / G-D + kết luận theo `risk_selection.verdict` trên `requestedAt` ∈
   [01/09/2016, 01/03/2017); ghi `result.json` + `result.json.sha256` và in tóm tắt.

Chạy (từ `tools/`): `python -m evidence.preregistered_test --hotel-csv ../data/datasets/hotels.csv [--dry-run]`.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from evidence import hotel_adapter
from evidence import risk_selection as rs
from evidence import risk_table as rt

REPO = Path(__file__).resolve().parents[2]
APPSETTINGS = REPO / "src" / "TADSS.Runtime.Api" / "appsettings.json"
DEFAULT_OUT = REPO / "evidence" / "preregistered-test"  # /evidence/ không vào git; T12 chép kết quả vào báo cáo / Evidence
PREREGISTERED_SET = "S01"  # bộ chọn ở T11 theo `risk_selection.choose` (xem đăng ký trước)
PARAMS = dict(rs.GRID)[PREREGISTERED_SET]
TABLE_ID = "hotel-v1"
TEST_RANGE = (rt.TEST_START, rt.TEST_END)
ITERATIONS = rt.BOOTSTRAP_ITERATIONS
SEED = rt.BOOTSTRAP_SEED
RESULT, LOG = "result.json", "rerun-log.jsonl"


def script_sha256() -> str:
    return hashlib.sha256(Path(__file__).read_bytes()).hexdigest()


def configuration_problems(appsettings: Path) -> list[str]:
    """Tham số trong appsettings phải đúng bộ đăng ký; bảng `hotel-v1` phải có."""
    section = json.loads(appsettings.read_text(encoding="utf-8"))["Tadss"]["Strategies"]["RiskAdjusted"]
    expected = rs.params_document(PARAMS)
    problems = [f"{key}: appsettings {section.get(key)!r} ≠ đăng ký {value}" for key, value in expected.items()
                if key not in section or rt._dec(section[key]) != rt._dec(value)]
    if TABLE_ID not in section.get("Tables", {}):
        problems.append(f"appsettings thiếu bảng {TABLE_ID}")
    return problems


def table_problems(bookings: list[rt.Booking], appsettings: Path) -> list[str]:
    """Bảng đóng băng học tại 31/08/2016 (chỉ đơn đặt trước 01/09/2016) phải trùng `hotel-v1` đã deploy."""
    learned = rt.table_document(rt.learn_table(rt.training_rows(bookings, rt.TEST_START - rt.GRACE, rt.RULE_NEW), TABLE_ID))
    deployed = json.loads(appsettings.read_text(encoding="utf-8"))["Tadss"]["Strategies"]["RiskAdjusted"]["Tables"][TABLE_ID]
    return [] if learned == deployed else [f"bảng học lại khác {TABLE_ID} của appsettings: {learned} ≠ {deployed}"]


def load_bookings(hotel_csv: Path) -> tuple[str, list[rt.Booking], dict[str, int]]:
    """Đọc dataset (kiểm SHA-256) và dựng quần thể A.3 **có** dải kiểm tra. Chỉ gọi khi chạy thật."""
    digest = rt.verify_dataset(hotel_csv)
    bookings, stats = rt.population(hotel_adapter.load_rows(hotel_csv), open_test_set=True)
    return digest, bookings, stats


def evaluate_test_set(bookings: list[rt.Booking], iterations: int = ITERATIONS) -> dict[str, Any]:
    return rs.evaluate(bookings, *TEST_RANGE, PARAMS, seed=SEED, iterations=iterations, open_test_set=True)


def _summary(result: dict[str, Any]) -> str:
    routed = result["routed"]
    b, c, d = routed["g_b"], routed["g_c"], routed["g_d"]
    return "\n".join([
        f"Nhóm được định tuyến: {routed['n']} đơn / {routed['positives']} sự kiện",
        f"G-B: AUC {b['auc']} KTC {b['auc_ci95']}; BSS (tỷ lệ chung tập học) {b['bss']} KTC {b['bss_ci95']}",
        f"G-C: ΔCoverage {c['delta_coverage']} ΔBurden {c['delta_burden']} NB {c['nb']} KTC {c['nb_ci95']}",
        f"G-D: đổi cọc {d['changed_share']}, {d['levels']} mức, entropy {d['entropy_bits']} bit, Spearman {d['spearman_rate_p']}",
        f"Kết luận: {result['verdict']['code']} — {result['verdict']['text']}",
    ])


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(prog="python -m evidence.preregistered_test", description="Mở tập kiểm tra khách sạn một lần theo đăng ký trước (T12).")
    parser.add_argument("--hotel-csv", type=Path, required=True)
    parser.add_argument("--out", type=Path, default=DEFAULT_OUT, help="thư mục kết quả (mặc định evidence/preregistered-test/)")
    parser.add_argument("--appsettings", type=Path, default=APPSETTINGS)
    parser.add_argument("--dry-run", action="store_true", help="chỉ kiểm cấu hình + khóa và in kế hoạch; không đọc dataset")
    parser.add_argument("--force-rerun", action="store_true", help="chạy lại khi đã có kết quả (bắt buộc kèm --reason, ghi nhật ký)")
    parser.add_argument("--reason", default="", help="lý do chạy lại (ghi vào rerun-log.jsonl)")
    args = parser.parse_args(argv)
    for stream in (sys.stdout, sys.stderr):
        getattr(stream, "reconfigure", lambda **_: None)(encoding="utf-8")

    problems = configuration_problems(args.appsettings)
    if problems:
        print("LỖI cấu hình (chưa đọc dữ liệu):\n- " + "\n- ".join(problems), file=sys.stderr)
        return 2
    result_path = args.out / RESULT
    if args.force_rerun and not args.reason.strip():
        print("LỖI: --force-rerun bắt buộc kèm --reason", file=sys.stderr)
        return 2
    if result_path.exists() and not args.force_rerun:
        print(f"TỪ CHỐI: {result_path} đã có — tập kiểm tra đã được mở. Chạy lại chỉ với --force-rerun --reason (ghi nhật ký).", file=sys.stderr)
        return 3
    plan = (f"Bộ {PREREGISTERED_SET} {rs.params_document(PARAMS)}; bảng {TABLE_ID} đóng băng tại {rt.TEST_START - rt.GRACE}; dải {TEST_RANGE[0]} … "
            f"{TEST_RANGE[1]}; bootstrap {ITERATIONS} lần seed {SEED}; dataset SHA-256 {hotel_adapter.SOURCE_SHA256}; script SHA-256 {script_sha256()}; "
            f"kết quả {result_path}")
    if args.dry_run:
        print("CHẠY KHÔ (không đọc dataset): " + plan)
        return 0

    try:
        digest, bookings, stats = load_bookings(args.hotel_csv)
    except (OSError, ValueError) as error:
        print(f"LỖI: {error}", file=sys.stderr)
        return 2
    problems = table_problems(bookings, args.appsettings)
    if problems:
        print("LỖI bảng (chưa tính chỉ số):\n- " + "\n- ".join(problems), file=sys.stderr)
        return 2
    result = evaluate_test_set(bookings)
    now = datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%SZ")
    args.out.mkdir(parents=True, exist_ok=True)
    if result_path.exists():
        previous = hashlib.sha256(result_path.read_bytes()).hexdigest()
        result_path.rename(args.out / f"result.{now}.json")
        with (args.out / LOG).open("a", encoding="utf-8") as log:
            log.write(json.dumps({"at": now, "reason": args.reason, "previous_sha256": previous}, ensure_ascii=False) + "\n")
    document = {"preregistration": {"set": PREREGISTERED_SET, "params": rs.params_document(PARAMS), "table": TABLE_ID, "iterations": ITERATIONS, "seed": SEED,
                                    "script_sha256": script_sha256(), "dataset_sha256": digest, "opened_at": now, "filters": stats},
                "result": result}
    text = json.dumps(document, indent=1, ensure_ascii=False) + "\n"
    result_path.write_text(text, encoding="utf-8", newline="\n")  # byte trên đĩa = byte được băm (Windows không đổi xuống dòng)
    (args.out / (RESULT + ".sha256")).write_text(hashlib.sha256(text.encode("utf-8")).hexdigest() + "  " + RESULT + "\n", encoding="utf-8", newline="\n")
    print(plan)
    print(_summary(result))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
