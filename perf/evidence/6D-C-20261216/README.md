# So sánh ba strategy cọc trên cùng đầu vào (UT-21, P6-95)

Sinh bằng: `TADSS_STRATEGY_COMPARISON_OUT=<đường dẫn> dotnet test tests/TADSS.UnitTests -c Release --filter "FullyQualifiedName~StrategyComparisonTests"`
(file `strategy-comparison.json` là kết quả thô, hàm thuần của đầu vào nên chạy lại ra đúng số này).

## Đầu vào

- Mọi ca `smashcourt-v1` của hai file vector đã ẩn danh: `RiskAdjustedReplayVectors.json` (đơn thật SmashCourt, 876 ca) và `RiskAdjustedSampledVectors.json` (700 ca mẫu có seed): 1.283 hồ sơ khách.
- Mỗi hồ sơ chạy ở ba khung giờ: **thấp điểm ngày thường** (thứ Tư 10:00), **cao điểm ngày thường** (thứ Tư 19:00), **cao điểm cuối tuần** (thứ Bảy 10:00): 3.849 lượt quyết định mỗi strategy.
- `Default` = cấu hình deploy (giảm cọc giờ thấp điểm 30 % cho STANDARD / SILVER); `MockAlternative` = tham số mặc định; `RiskAdjusted` = nền là chính Default, bảng `smashcourt-v1`.
- Khung giờ là **lưới giả lập**: file vector đã làm thô thời điểm đặt sân (không có giờ chơi), nên khung giờ được quét thay vì lấy từ dữ liệu. Phân phối hồ sơ khách là phân phối của đơn thật; phân phối khung giờ thì không.
- "Đổi trạng thái" = khác trạng thái của Default (APPROVED / NEED_APPROVAL / REJECTED). "Thấp hơn / cao hơn" chỉ đếm khi cùng trạng thái.

## Kết quả

| Nhóm | Số ca | Default: cọc TB | Mock: cọc TB | Mock: đổi trạng thái | Mock: cọc thấp hơn | Mock: cọc cao hơn | RiskAdjusted: cọc TB | RA: đổi trạng thái | RA: thấp hơn | RA: cao hơn |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Tất cả | 3849 | 0.4373 | 0.4190 | 1957 (51 %) | 192 | 140 | 0.5069 | 0 | 0 | 336 |
| Khách sạch lịch sử | 1476 | 0.4556 | 0.4256 | 432 (29 %) | 150 | 53 | 0.4556 | 0 | 0 | 0 |
| Thiệt hại 1–2 lần | 1257 | 0.4163 | 0.4256 | 810 (64 %) | 36 | 48 | 0.6585 | 0 | 0 | 297 |
| Thiệt hại từ 3 lần | 1116 | 0.3093 | 0.3964 | 715 (64 %) | 6 | 39 | 0.4170 | 0 | 0 | 39 |
| Giờ thấp điểm ngày thường | 1283 | 0.3754 | 0.3000 | 823 (64 %) | 192 | 28 | 0.4636 | 0 | 0 | 112 |
| Giờ cao điểm ngày thường | 1283 | 0.4683 | 0.5000 | 567 (44 %) | 0 | 56 | 0.5286 | 0 | 0 | 112 |
| Cao điểm cuối tuần | 1283 | 0.4683 | 0.5000 | 567 (44 %) | 0 | 56 | 0.5286 | 0 | 0 | 112 |
| Hạng STANDARD | 2772 | 0.4647 | 0.4277 | 1469 (53 %) | 183 | 0 | 0.5273 | 0 | 0 | 258 |
| Hạng GOLD | 312 | 0.3000 | 0.3949 | 169 (54 %) | 0 | 30 | 0.4831 | 0 | 0 | 24 |

## Đọc kết quả

1. **RiskAdjusted không vi phạm cổng an toàn G-A ở ca nào**: 0 ca đổi trạng thái, 0 ca thấp hơn Default. Cọc cao hơn ở đúng nhóm có thiệt hại (khách có thiệt hại 1–2 lần: cọc trung bình từ 0,4163 lên 0,6585); khách sạch giữ nguyên Default (0 ca khác).
2. **MockAlternative đổi trạng thái ở khoảng một nửa số ca** (1.957 / 3.849): nó không nhìn lịch sử khách nên chuyển các đơn Default đưa vào chờ duyệt hoặc từ chối thành APPROVED (khách có thiệt hại từ 3 lần: 715 / 1.116 ca). Nó cũng cọc thấp hơn Default ở 192 ca (giờ thấp điểm ngày thường, nơi Default không giảm cọc vì khách không đủ điều kiện giảm). Cọc trung bình của nó thấp hơn chủ yếu vì nó duyệt những đơn Default không duyệt.
3. Ở cột khách sạch, mức cọc trung bình của MockAlternative (0,4256) thấp hơn Default (0,4556) nhưng 29 % ca (432 / 1.476) là đơn Default đưa vào chờ duyệt / từ chối mà Mock cho qua; so sánh "gánh nặng cho khách sạch" như vậy không công bằng với phía Default.

## Luật định tuyến rút ra (P6-95)

| Nhóm khách | Strategy chính | Căn cứ |
| :--- | :--- | :--- |
| Có thiệt hại (`HasAdverseHistory`: không đến hoặc hủy sát giờ) | `RiskAdjusted` | Chỉ nó nâng cọc đúng nhóm này và qua G-A (0 ca thấp hơn, 0 ca đổi trạng thái) |
| Còn lại | `Default` | Giữ nguyên quyết định và lý do đã có; RiskAdjusted cho cùng kết quả ở nhóm này nên không cần đổi |
| Không nhóm nào | `MockAlternative` | Không qua G-A (đổi trạng thái 51 % ca, cọc thấp hơn 5 % ca), nên không bao giờ là strategy chính; vẫn chạy shadow trên mọi đơn để so sánh |

Luật này trùng với cấu hình `Tadss:Routing` đã chốt từ P6-82. Khác biệt của P6-95 so với trước là **căn cứ**: ba strategy được so trên cùng đầu vào, và cả ba cùng chạy trên deploy (một strategy chính, hai shadow) nên Grafana và E2E đánh giá được cả ba.

## Giới hạn

- Không có nhãn kết quả thật (khách có đến không) trong hai file vector, nên bảng này đo **hành vi của từng strategy trên cùng đầu vào**, không đo "bù được bao nhiêu thiệt hại". Phần đo hiệu quả là T11 / T12 (đăng ký trước) và PT-03 trên dữ liệu khách sạn.
- Khung giờ là lưới giả lập (xem trên); phân phối khách theo hạng lấy từ đơn thật nhưng đa số là STANDARD.
