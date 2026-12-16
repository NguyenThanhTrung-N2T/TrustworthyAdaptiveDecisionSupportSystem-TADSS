# G-F: shadow `RiskAdjusted` trên bản deploy, 15/12/2026 (T17, OPS-13 lần 1)

Epic 6D-C, plan `spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md` Mục 4.1 (cổng G-F), RP-03 / RP-04.

## Trạng thái deploy lúc chạy

| Thành phần | Giá trị |
| :--- | :--- |
| Image `tadss-runtime` | `sha-064aeb1` (merge PR #20: có `RiskAdjustedDecisionStrategy` 1.0.0, contract v3, metric so song song P6-88) |
| Image `smashcourt-be` | `sha-08e17d7` |
| Shadow | `Tadss__Shadow__Enabled=true`, `Strategy=RiskAdjustedDecisionStrategy`, `SampleRate=1`, `QueueCapacity` 256 (appsettings) |
| Định tuyến | Không có luật: Default là chính cho mọi đơn |
| Cờ TADSS của BE | Bật (script không đổi cờ hay cấu hình) |

## Cách chạy

`python replay.py <thư mục kết quả>` trên máy deploy. Cần `docker`, container `smashcourt-postgres` và `smashcourt-be`, và các module `tools/evidence` của repo. Kỳ vọng offline đọc `src/TADSS.Runtime.Api/appsettings.json`, file này trùng với image `sha-064aeb1`.

Sau review cuối 6D-C (16/12), script có thêm (lượt 15/12 ở dưới chạy bằng bản trước đó, cùng phép kiểm của giai đoạn shadow):
- `--phase shadow|primary` (mặc định `shadow`). `primary` dùng cho T20: khách có thiệt hại phải có PRIMARY `RiskAdjusted` và SHADOW Default, khách sạch chỉ có PRIMARY Default (đi `RiskAdjusted` là lỗi). Kỳ vọng `RiskAdjusted` tính với nền là bản Default của cùng request. Vi phạm theo vai như luật cảnh báo P6-88: Default là shadow mà `higher`, hoặc `status_changed`.
- Trước khi gửi, so SHA-256 của `/app/appsettings.json` trong `tadss-runtime` với file của checkout; khác thì dừng.
- Body gửi qua file tạm `mktemp`, luôn bị xóa khi lệnh kết thúc; phản hồi không phải JSON là lỗi của riêng request đó.
- Test bằng dữ liệu giả, không cần deploy: `python -m pytest -q perf/evidence/6D-C-20261215`.

Script làm như sau:

1. Gửi các yêu cầu từ bên trong container `smashcourt-be` (khóa API không ra khỏi container). Nhịp gửi tối đa 5 yêu cầu/giây. Mỗi yêu cầu mang `correlation_id` dạng `6dc-g-f-<lượt>-<bộ>-<số>`.
2. Chờ worker shadow ghi xong.
3. Đọc các cặp PRIMARY / SHADOW trong database `tadss` (chỉ SELECT).

Hai bộ yêu cầu (chi tiết ở docstring của `replay.py`):

| Bộ | Số yêu cầu | Nguồn | Kiểm PRIMARY |
| :--- | ---: | :--- | :--- |
| `stored` | 255 | Quyết định thật của Default 2.2.0 tạo trước đợt A, cùng tập OPS-11 / R1. Dời ngày theo bội số 7 ngày. Chỉ có bộ đếm lịch sử, không có sự kiện | Phải khớp quyết định Default đã lưu |
| `vector-ev` | 340 | Ca `replay-ev-*` của `RiskAdjustedReplayVectors.json`: đơn thật đã ẩn danh và làm thô, **có sự kiện có ngày**. `requestedAt` là lúc chạy; đơn gắn vào một chi nhánh giả cố định | Là Default, không fallback |

**Kỳ vọng SHADOW:** tính bằng `risk_vectors.expected`, lấy **nền là quyết định PRIMARY thật của cùng request**. Trước khi chạy đã kiểm cách dựng request ⇒ đầu vào offline: tái tạo đúng kỳ vọng của file vector cho cả 340/340 ca.

**So song song:** như `ShadowComparison` của runtime (P6-88). Vi phạm là `lower` hoặc `status_changed`.

## Kết quả (lượt `6dc-g-f-202612151508-`, 15/12 22:08–22:10 giờ Việt Nam): **G-F ĐẠT**

| Tiêu chí G-F | Kết quả |
| :--- | :--- |
| ≥ 300 quyết định | 595 yêu cầu (255 `stored` + 340 `vector-ev`), 0 lỗi HTTP, nhịp 4,86 yêu cầu/giây |
| Ghép cặp PRIMARY / SHADOW ≥ 99 % (PT-04) | 595 / 595 (100 %), cùng `request_hash` và `created_at`. Trong khoảng chạy, database chỉ có 595 bản PRIMARY và 595 bản SHADOW, tất cả của lượt này |
| 0 bản bị bỏ (`dropped`) | Không thiếu bản SHADOW nào (mỗi lần bị bỏ sẽ làm thiếu một bản). Log TADSS không có Warning / Error nào ngoài 3 dòng lúc khởi động |
| 0 lỗi strategy | 0 bản SHADOW fallback; mọi bản SHADOW là `RiskAdjustedDecisionStrategy` 1.0.0 |
| SHADOW trùng 100 % với tính lại offline | 595 / 595 (trạng thái, mức cọc 4 chữ số, mã lý do) |
| PRIMARY không đổi | 255 / 255 khớp quyết định Default đã lưu. Mọi bản PRIMARY là Default, không fallback |
| Số đơn bị nâng > 0, đúng dự báo | 73 đơn bị nâng (29 `stored` + 44 `vector-ev`), đúng từng đơn với dự báo offline. Chênh lệch +0,1174 … +0,5 |
| So song song (P6-88) | `higher` 73, `equal` 522; **0 `lower`, 0 `status_changed`**, 0 `not_comparable` |
| Trễ PRIMARY | Thời gian pipeline: p50 0 ms, p95 0 ms, tối đa 14 ms (lượt R1 ngày 12/12, chưa bật shadow: p95 1 ms). Thời gian HTTP do TADSS tự đo cho 595 lời gọi: p50 7,1 ms, p95 12,1 ms, p99 18,0 ms, tối đa 384 ms |

Vì sao chỉ 44 / 340 ca `vector-ev` bị nâng, trong khi file vector (nền giả APPROVED) dự báo 204: nền thật của Default cho 160 ca không ở trạng thái APPROVED, gồm:
- `NO_SHOW_HISTORY_REVIEW` 99;
- hết hạn duyệt `APPROVAL_WINDOW_UNAVAILABLE` 36;
- `REPEATED_PAYMENT_EXPIRY` 21;
- `HIGH_VALUE_REVIEW` 4.

RiskAdjusted chỉ nâng quyết định APPROVED nên giữ nguyên các ca này, đúng thiết kế.

Chi tiết nằm ở `replay-summary.json` (số đếm, danh sách ngoại lệ, đang rỗng) và `replay-results.json` (từng yêu cầu: id quyết định của TADSS, trạng thái, mức cọc, mã lý do, kỳ vọng offline). Không có payload, id khách, chi nhánh hay sân.
