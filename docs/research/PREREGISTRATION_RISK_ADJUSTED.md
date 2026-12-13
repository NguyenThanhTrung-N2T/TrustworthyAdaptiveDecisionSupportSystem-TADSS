# ĐĂNG KÝ TRƯỚC: ĐÁNH GIÁ HIỆU QUẢ `RiskAdjusted` TRÊN TẬP KIỂM TRA KHÁCH SẠN

| | |
| :--- | :--- |
| **Trạng thái** | Đăng ký trước của Epic 6D-C (T11, 13/12/2026). **Tập kiểm tra chưa được mở.** T12 mở đúng một lần bằng script ở Mục 7, sau khi tài liệu này và script đã được commit (commit hash điền ở Mục 9). Không sửa tài liệu này sau khi mở tập kiểm tra; mọi sai lệch ghi thành phụ lục có ngày. |
| **Sở hữu** | Tham số đã chọn và quy tắc chọn, luật kết luận viết thành điều kiện kiểm được, phiên bản dữ liệu, nhóm so sánh, script mở tập kiểm tra và mã băm, bảng độ nhạy `HalfLifeDays` với tham số đã chọn (P6-93) |
| **Không sở hữu** | Thiết kế strategy, cổng G-A…G-F và lịch: [plan 6D-C](../../spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md) Mục 3, 4, 5; danh mục mã test: [methodology](EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md) |

## 1. Câu hỏi

Trên khách sạn, với **nhóm được định tuyến sang `RiskAdjusted`**, strategy có phân bổ cọc theo rủi ro tốt hơn `Default` không (G-C), có học được tín hiệu hủy không (G-B), và có tạo ra mức cọc đa dạng hơn không (G-D)? Câu trả lời quyết định `RiskAdjusted` lên PRIMARY với nhãn "tốt hơn" hay "chưa chứng minh được tốt hơn" (plan Mục 4.2). Cổng an toàn G-A, G-E, G-F nằm ngoài tài liệu này.

## 2. Dữ liệu

- **Nguồn:** Hotel Booking Demand (`data/datasets/hotels.csv`, tidytuesday 2020-02-11), SHA-256 `7c2ae42a7353905ea136e5c2287f17c92c5435826598bfbb8491c6f0c7b1fc06` (ghim ở `tools/evidence/hotel_adapter.py`; script từ chối file khác).
- **Quần thể (Phụ lục A.3):** `deposit_type = No Deposit`, `lead_time ≤ 180`, cả hai khách sạn, bỏ dòng thiếu ngày; `requestedAt` = ngày đến − `lead_time`; bỏ đơn đặt trước 01/07/2015. Dải chọn tham số: 01–04/2016 (phát triển), 05–08/2016 (xác nhận nội bộ, không độc lập: thăm dò 29/11 đã nhìn 01–08 với luật cũ). **Tập kiểm tra:** `requestedAt` ∈ [01/09/2016, 01/03/2017).
- **Nhãn L2:** `reservation_status` ∈ {`Canceled`, `No-Show`}.
- **Tập học và bảng đóng băng (plan Mục 5 ý 1, 3):** đơn đặt trong 180 ngày trước mốc cắt và `ngày đến + số đêm < mốc cắt`; mốc cắt = đầu dải − 1 ngày. Trên tập kiểm tra bảng là `hotel-v1` của `appsettings.json` (mốc cắt 31/08/2016): ô gốc 13.110 / 3.392, ô 0–7 ngày 4.240 / 384, 8–30 ngày 3.239 / 960, 31–90 ngày 3.686 / 1.322, 91–180 ngày 1.945 / 726 (`n` / `k`). Script học lại bảng này từ dữ liệu và **dừng nếu khác** bảng đã deploy.

## 3. Nhóm so sánh

Mô phỏng offline đúng thứ được deploy (cấu hình PT), ở `tools/evidence/risk_selection.py`:

| Strategy | Quyết định trên một đơn khách sạn |
| :--- | :--- |
| `Default` | Hạng luôn STANDARD ⇒ `APPROVED` 50 %; `adr × số đêm ≥ 750 EUR` ⇒ `NEED_APPROVAL`. Hai luật còn lại (không đến, hết hạn thanh toán) không bao giờ khớp vì khách sạn không có hai bộ đếm này |
| `RiskAdjusted` | Nền là `Default`. Nền khác `APPROVED` ⇒ giữ nguyên. Khách vãng lai (`is_repeated_guest = 0`) hoặc `Cancelled = 0` ⇒ giữ nền. Còn lại `max(nền, r_risk)` làm tròn nửa lên 4 chữ số, với `p̂_ô`, `p̂_khách`, `r_risk` theo plan Mục 3.2 trên bảng đóng băng |

**Nhóm được định tuyến** = thành viên (`is_repeated_guest = 1`) có `Cancelled > 0`, đúng `HasAdverseHistory` với bộ đếm `Cancelled` của PT. T05 (`risk_table.evaluate_new`) tính cả khách vãng lai có `Cancelled > 0`; định nghĩa ở đây hẹp hơn vì khách vãng lai không bao giờ vào `RiskAdjusted`. Toàn bộ khách chỉ để mô tả.

## 4. Chỉ số (trên nhóm được định tuyến)

| Cổng | Chỉ số |
| :--- | :--- |
| **G-B** | AUC của `p̂_khách` so với L2, KTC 95 %. BSS so với **tỷ lệ chung của toàn tập học** (ô gốc của bảng đóng băng, tức "mọi khách như nhau" của Phụ lục A.1 E1), KTC 95 %. Mô tả thêm: BSS so với tỷ lệ của nhóm được định tuyến trên tập học (định nghĩa cũ) |
| **G-C** | ΔCoverage = trung bình (cọc `RiskAdjusted` − cọc `Default`) trên đơn L2 = 1; ΔBurden = như vậy trên đơn L2 = 0; **NB = ΔCoverage − ΔBurden**, KTC 95 %. `NEED_APPROVAL` giống nhau ở hai bên nên Δ = 0. Mô tả thêm: Coverage và Burden tuyệt đối của hai strategy, tính `NEED_APPROVAL` = 1 (PT-03) |
| **G-D** | Tỷ lệ đơn có cọc khác `Default`; số mức quyết định (`NEED_APPROVAL` là một mức); entropy (bit) của phân bố quyết định; Spearman(mức cọc, `p̂_khách`) trên đơn `APPROVED` |

**Tham chiếu BSS (xem lại theo plan Mục 11.3, T05).** Định nghĩa cũ "tỷ lệ chung của cùng nhóm trên phần học" bị trôi nền thổi phồng: khách có hủy trước trong tập học cuối 2015 hủy 65 % (84 đơn), trong khi nhóm này ở dải phát triển chỉ hủy 12,5 % (14 / 112), nên BSS cũ dương lớn (+0,593) cả khi mô hình không tách được khách (AUC 0,538, KTC chứa 0,5). Tham chiếu chính đổi sang tỷ lệ chung của toàn tập học, đúng câu hỏi E1 ("tốt hơn mọi khách như nhau"); BSS cũ vẫn được báo để minh bạch, không dùng để kết luận.

**Bootstrap:** theo khối tuần ISO của `requestedAt`, 2.000 lần, seed 20261211, KTC = phân vị 2,5 / 97,5 (`policy_metrics.ci95`).

## 5. Luật kết luận (plan Mục 4.2, viết thành điều kiện kiểm được)

Xét theo thứ tự, điều kiện đầu tiên đúng quyết định kết luận (`risk_selection.verdict`):

| # | Điều kiện | Mã | Kết luận |
| :---: | :--- | :--- | :--- |
| 1 | nhóm được định tuyến `n < 300` **hoặc** số đơn L2 = 1 `< 30` | `INSUFFICIENT_SAMPLE` | "Không đủ mẫu", xử lý như KTC chứa 0 ⇒ PRIMARY; "chưa chứng minh được tốt hơn; an toàn đã chứng minh (G-A, G-F)" |
| 2 | cận trên KTC 95 % của NB `< 0` | `WORSE` | Không PRIMARY, giữ shadow, báo trung thực |
| 3 | NB `> 0` **và** cận dưới KTC 95 % của NB `> 0` **và** ΔCoverage `≥ 0,005` | `BETTER` | PRIMARY, báo cáo ghi "tốt hơn" |
| 4 | còn lại | `NOT_PROVEN` | PRIMARY; "chưa chứng minh được tốt hơn; an toàn đã chứng minh (G-A, G-F)" |

G-B và G-D được báo đầy đủ nhưng không tham gia luật. Không chọn lại nhãn, không sửa ngưỡng, tham số hay luật sau khi thấy kết quả tập kiểm tra.

**Dự báo trước khi mở:** ở dải phát triển và xác nhận, nhóm được định tuyến chỉ có 112 / 14 và 70 / 11 đơn / sự kiện; tập kiểm tra 6 tháng gần như chắc chắn dưới 300 / 30, tức kết luận dự kiến là `INSUFFICIENT_SAMPLE`. Ghi trước để kết quả không bị đọc như một bất ngờ.

## 6. Chọn tham số

**Lưới** (12 bộ, cố định trong `risk_selection.GRID` trước khi chạy; `M` = 20 theo A.2; `HalfLifeDays` không chọn trên khách sạn vì dữ liệu không có ngày của lần hủy trước, giữ 180):

| Bộ | PLo | PHi | RLo | RHi | MCustomer | Ngưỡng nâng hiệu dụng (nền 50 %): p̂ > |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| S01 | 0,1 | 0,4 | 0,2 | 0,8 | 5 | 0,250 |
| S02 | 0,1 | 0,4 | 0,2 | 0,8 | 2 | 0,250 |
| S03 | 0,1 | 0,4 | 0,2 | 0,8 | 10 | 0,250 |
| S04 | 0,05 | 0,35 | 0,2 | 0,8 | 5 | 0,200 |
| S05 | 0,15 | 0,45 | 0,2 | 0,8 | 5 | 0,300 |
| S06 | 0,2 | 0,5 | 0,2 | 0,8 | 5 | 0,350 |
| S07 | 0,1 | 0,6 | 0,2 | 0,8 | 5 | 0,350 |
| S08 | 0,1 | 0,3 | 0,2 | 0,8 | 5 | 0,200 |
| S09 | 0,1 | 0,4 | 0,2 | 1 | 5 | 0,212 |
| S10 | 0,1 | 0,4 | 0,2 | 0,6 | 5 | 0,325 |
| S11 | 0,1 | 0,4 | 0,5 | 0,8 | 5 | 0,100 |
| S12 | 0,25 | 0,55 | 0,5 | 1 | 5 | 0,250 |

**Luật chọn** (`risk_selection.choose`, viết và cố định trước khi chạy lưới trên cả hai dải):

1. Trên dải phát triển, bộ **đủ điều kiện** là bộ đạt điều kiện 3 của Mục 5 (không xét ngưỡng mẫu).
2. Xếp các bộ đủ điều kiện theo NB giảm dần, rồi ΔBurden tăng dần, rồi thứ tự lưới.
3. Đi theo thứ hạng: bộ đầu tiên đạt **đủ** tiêu chí "tốt hơn" trên dải xác nhận (điều kiện 3 **và** ngưỡng mẫu 300 / 30) được chọn.
4. Không bộ nào đạt xác nhận ⇒ chọn bộ hạng 1 (hoặc S01 = tham số khởi điểm nếu không bộ nào đủ điều kiện), ghi "xác nhận trượt" và vẫn đi tiếp theo luật Mục 5.

**Kết quả** (`python -m evidence.risk_selection`, nhóm được định tuyến, cả 12 bộ, chỉ dải 01–04 và 05–08/2016; cột "Tốt hơn" là điều kiện 3 không xét ngưỡng mẫu):

Dải phát triển 01–04/2016 (bảng đóng băng tại 31/12/2015):

| Bộ | n / sự kiện | AUC (KTC) | BSS chung | ΔCoverage | ΔBurden | NB (KTC 95 %) | Đổi cọc | Mức | Tốt hơn |
| :--- | ---: | :--- | ---: | ---: | ---: | :--- | ---: | ---: | :---: |
| S01 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0526 | 0,0777 | -0,0251 (-0,0847; 0,0398) | 0,339 | 19 | không |
| S02 | 112 / 14 | 0,540 (0,382; 0,688) | -0,637 | 0,1048 | 0,1067 | -0,0019 (-0,0779; 0,0722) | 0,455 | 16 | không |
| S03 | 112 / 14 | 0,546 (0,380; 0,742) | -0,257 | 0,0179 | 0,0627 | -0,0448 (-0,0967; 0,0145) | 0,277 | 15 | không |
| S04 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0871 | 0,0986 | -0,0116 (-0,0871; 0,0614) | 0,491 | 21 | không |
| S05 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0229 | 0,0627 | -0,0398 (-0,0903; 0,0180) | 0,304 | 18 | không |
| S06 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0052 | 0,0536 | -0,0484 (-0,1042; 0,0095) | 0,196 | 8 | không |
| S07 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0031 | 0,0464 | -0,0433 (-0,0934; 0,0057) | 0,196 | 11 | không |
| S08 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,1040 | 0,1098 | -0,0058 (-0,0917; 0,0781) | 0,491 | 11 | không |
| S09 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,1059 | 0,1419 | -0,0360 (-0,1433; 0,0784) | 0,402 | 23 | không |
| S10 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0081 | 0,0203 | -0,0122 (-0,0317; 0,0107) | 0,241 | 11 | không |
| S11 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,1154 | 0,1220 | -0,0066 (-0,0632; 0,0541) | 0,777 | 49 | không |
| S12 | 112 / 14 | 0,538 (0,378; 0,699) | -0,426 | 0,0439 | 0,1067 | -0,0628 (-0,1405; 0,0259) | 0,339 | 21 | không |

Dải xác nhận 05–08/2016 (bảng đóng băng tại 30/04/2016):

| Bộ | n / sự kiện | AUC (KTC) | BSS chung | ΔCoverage | ΔBurden | NB (KTC 95 %) | Đổi cọc | Mức | Tốt hơn |
| :--- | ---: | :--- | ---: | ---: | ---: | :--- | ---: | ---: | :---: |
| S01 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0561 | 0,0093 | 0,0468 (0,0111; 0,1125) | 0,143 | 8 | có |
| S02 | 70 / 11 | 0,753 (0,624; 0,929) | 0,123 | 0,0938 | 0,0235 | 0,0703 (0,0107; 0,1741) | 0,200 | 11 | có |
| S03 | 70 / 11 | 0,821 (0,702; 0,961) | 0,144 | 0,0351 | 0,0069 | 0,0283 (0,0049; 0,0732) | 0,143 | 8 | có |
| S04 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0996 | 0,0255 | 0,0741 (0,0180; 0,1757) | 0,329 | 17 | có |
| S05 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0197 | 0,0017 | 0,0180 (0,0046; 0,0456) | 0,086 | 4 | có |
| S06 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0000 | 0,0000 | 0,0000 (0,0000; 0,0000) | 0,000 | 1 | không |
| S07 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0000 | 0,0000 | 0,0000 (0,0000; 0,0000) | 0,000 | 1 | không |
| S08 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,1199 | 0,0357 | 0,0842 (0,0198; 0,1954) | 0,329 | 15 | có |
| S09 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,1143 | 0,0272 | 0,0871 (0,0187; 0,2115) | 0,229 | 13 | có |
| S10 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0018 | 0,0001 | 0,0017 (-0,0002; 0,0082) | 0,029 | 3 | không |
| S11 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,1376 | 0,0612 | 0,0765 (0,0357; 0,1483) | 0,700 | 41 | có |
| S12 | 70 / 11 | 0,794 (0,667; 0,957) | 0,138 | 0,0467 | 0,0078 | 0,0390 (0,0093; 0,0937) | 0,143 | 8 | có |

**Bộ được chọn: S01** (`PLo 0,10 / PHi 0,40 / RLo 0,2 / RHi 0,8`, `M 20`, `MCustomer 5`, trùng tham số khởi điểm và `appsettings.json`, nên cấu hình và vector không đổi). Lý do theo luật: ở dải phát triển **không bộ nào đủ điều kiện** (NB điểm âm ở cả 12 bộ, KTC đều chứa 0) ⇒ bước 4 chọn S01; dải xác nhận **trượt mọi bộ** vì nhóm được định tuyến chỉ có 70 đơn / 11 sự kiện (< 300 / 30), dù 9 bộ đạt điều kiện 3 khi bỏ ngưỡng mẫu. Hai dải cho chiều NB ngược nhau; với cỡ mẫu này không kết luận được bộ nào tốt hơn.

**Toàn bộ khách (mô tả, S01):** dải phát triển 19.190 / 5.108 đơn, BSS +0,059 (+0,050; +0,069), AUC 0,608; dải xác nhận 11.320 / 3.410, BSS +0,080 (+0,074; +0,084), AUC 0,633. Tín hiệu học được nằm ở ô đặt trước; phần lịch sử khách chỉ chạm 0,2 % (phát triển) và 0,09 % (xác nhận) số đơn (tỷ lệ đơn có cọc khác `Default`).

## 7. Script mở tập kiểm tra

- **File:** [`tools/evidence/preregistered_test.py`](../../tools/evidence/preregistered_test.py), SHA-256 `0dc1e99b8b9295ea64bd10a3b2247acff53f03637904bbf2c6e6d2c8f41ffe6a`. Chỉ file này trong `tools/` được truyền `open_test_set=True` (pytest `test_only_this_script_opens_the_test_set`). Phụ thuộc (SHA-256 lúc đăng ký): `risk_selection.py` `00fa9549ffd3dba53a7f14e7ea6a2a145b45e30240770b9b5bdd75b75c600516`, `risk_table.py` `aabc2f6dcef7ca3234e57369df461055f25c2b8410fc5964009a2d27ccdef200`, `hotel_adapter.py` `5434278872cfc8fdf59fc26456aa2f7c245090e05ad9c6b75244e6b19a8c3451`, `policy_metrics.py` `c18d3d8a76d6088945759e5776e1f1e0ec7a689d9e2e8fad819fee3a737032a0`. Năm file này cố định `eol=lf` trong `.gitattributes` để mã băm giống nhau trên Windows và Linux.
- **Thứ tự trong script:** (1) tham số `Tadss:Strategies:RiskAdjusted` của `appsettings.json` phải đúng S01, lệch ⇒ thoát 2 trước khi đọc dữ liệu; (2) khóa: đã có `result.json` ⇒ từ chối, thoát 3; chạy lại chỉ với `--force-rerun --reason "..."`, bản cũ giữ lại và lý do ghi vào `rerun-log.jsonl` (mọi lần chạy lại phải nêu trong báo cáo); (3) `--dry-run` in kế hoạch, không đọc dataset; (4) chạy thật: kiểm SHA-256 dataset, học lại bảng tại 31/08/2016 và so với `hotel-v1` (lệch ⇒ thoát 2, chưa tính chỉ số), rồi tính G-B / G-C / G-D và kết luận Mục 5; ghi `evidence/preregistered-test/result.json` + `result.json.sha256`.
- **T12 chạy (từ `tools/`):**
  1. Kiểm mã băm khớp Mục 7: `sha256sum evidence/preregistered_test.py evidence/risk_selection.py evidence/risk_table.py evidence/hotel_adapter.py evidence/policy_metrics.py`.
  2. `python -m evidence.preregistered_test --hotel-csv ../data/datasets/hotels.csv --dry-run`
  3. `python -m evidence.preregistered_test --hotel-csv ../data/datasets/hotels.csv` (đúng một lần).
  4. Chép `result.json`, mã băm của nó và commit hash của đăng ký trước vào báo cáo / Evidence.

## 8. Bảng độ nhạy `HalfLifeDays` (tham số đã chọn)

Sinh bằng `cd tools && python -m evidence.risk_vector_time` (cùng `weighted_adverse` + `score` của vector đối chiếu, nên trùng strategy C#). Mỗi ô là mức cọc cuối (%) khi mọi lần thiệt hại của chân dung cách `requestedAt` số ngày ở cột; hàng ∞ là không suy giảm (request không có sự kiện). Dữ liệu khách sạn không có ngày của lần hủy trước nên G-B / G-C / G-D chạy như không suy giảm; ảnh hưởng của thời gian chỉ thể hiện ở bảng này, replay SmashCourt và E2E.

Tham số: `appsettings.json` hiện tại, bảng `smashcourt-v1`, đặt trước 3405 phút (giờ cao điểm); ô = mức cọc cuối (%).

**P1/P9**: 1 lần không đến, chưa chơi đủ lần nào (STANDARD 50 %)

| `HalfLifeDays` \ tuổi (ngày) | 0 | 30 | 90 | 180 | 400 | 1000 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30 | 79,86 | 63,20 | 50,70 | 50,00 | 50,00 | 50,00 |
| 90 | 79,86 | 72,99 | 63,20 | 54,86 | 50,00 | 50,00 |
| 180 | 79,86 | 76,23 | 70,10 | 63,20 | 53,67 | 50,00 |
| 365 | 79,86 | 78,02 | 74,63 | 70,21 | 62,13 | 51,52 |
| 730 | 79,86 | 78,93 | 77,13 | 74,63 | 69,33 | 59,43 |
| ∞ | 79,86 | 79,86 | 79,86 | 79,86 | 79,86 | 79,86 |

**P3**: 4 lần hủy muộn, 6 lần chơi đủ (STANDARD 50 %)

| `HalfLifeDays` \ tuổi (ngày) | 0 | 30 | 90 | 180 | 400 | 1000 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30 | 71,95 | 50,00 | 50,00 | 50,00 | 50,00 | 50,00 |
| 90 | 71,95 | 60,94 | 50,00 | 50,00 | 50,00 | 50,00 |
| 180 | 71,95 | 66,13 | 56,32 | 50,00 | 50,00 | 50,00 |
| 365 | 71,95 | 68,99 | 63,57 | 56,50 | 50,00 | 50,00 |
| 730 | 71,95 | 70,45 | 67,58 | 63,57 | 55,09 | 50,00 |
| ∞ | 71,95 | 71,95 | 71,95 | 71,95 | 71,95 | 71,95 |

**P5**: GOLD, 1 lần không đến, 5 lần chơi đủ (nền GOLD 30 %)

| `HalfLifeDays` \ tuổi (ngày) | 0 | 30 | 90 | 180 | 400 | 1000 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30 | 43,56 | 34,47 | 30,00 | 30,00 | 30,00 | 30,00 |
| 90 | 43,56 | 39,81 | 34,47 | 30,00 | 30,00 | 30,00 |
| 180 | 43,56 | 41,58 | 38,24 | 34,47 | 30,00 | 30,00 |
| 365 | 43,56 | 42,56 | 40,71 | 38,30 | 33,89 | 30,00 |
| 730 | 43,56 | 43,05 | 42,07 | 40,71 | 37,82 | 32,42 |
| ∞ | 43,56 | 43,56 | 43,56 | 43,56 | 43,56 | 43,56 |

**P7-c2**: 1 lần không đến rồi chơi đủ 2 lần (STANDARD 50 %)

| `HalfLifeDays` \ tuổi (ngày) | 0 | 30 | 90 | 180 | 400 | 1000 |
| :--- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30 | 59,90 | 50,00 | 50,00 | 50,00 | 50,00 | 50,00 |
| 90 | 59,90 | 54,74 | 50,00 | 50,00 | 50,00 | 50,00 |
| 180 | 59,90 | 57,17 | 52,58 | 50,00 | 50,00 | 50,00 |
| 365 | 59,90 | 58,51 | 55,97 | 52,66 | 50,00 | 50,00 |
| 730 | 59,90 | 59,20 | 57,85 | 55,97 | 52,00 | 50,00 |
| ∞ | 59,90 | 59,90 | 59,90 | 59,90 | 59,90 | 59,90 |

## 9. Mã băm và commit

- Commit đăng ký trước: **điền sau khi người dùng commit** (`git log -1 --format=%H -- docs/research/PREREGISTRATION_RISK_ADJUSTED.md tools/evidence/preregistered_test.py`). Commit này phải có trước lần chạy T12.
- SHA-256 của chính tài liệu này không ghi được bên trong nó; ghi ở báo cáo T11 và kiểm lại bằng `git show <commit>:docs/research/PREREGISTRATION_RISK_ADJUSTED.md | sha256sum`.

## 10. Giới hạn (plan Mục 5 ý 7)

1. Miền khác: kết quả trên khách sạn không chuyển thẳng sang đặt sân.
2. Prior của bảng `smashcourt-v1` là giả định mượn từ miền khách sạn.
3. Nhãn L2 không phải "khách tự hủy đã xác minh".
4. Dự đoán dưới chính sách cũ, không phải quan hệ nhân quả giữa cọc và hành vi.
5. Coverage / Burden là proxy trên outcome cố định: *"Đây là chỉ số mô phỏng chính sách trên outcome cố định của dữ liệu lịch sử, không phải doanh thu thu hồi, tiền phạt thực tế hay tác động kinh tế quan sát được."*
6. Dữ liệu SmashCourt là dữ liệu thử.

Thêm cho đăng ký này: nhóm được định tuyến rất nhỏ (dưới ngưỡng ở cả hai dải chọn tham số), nên kết luận hiệu quả gần như chắc chắn là "không đủ mẫu"; dải xác nhận không độc lập (Mục 2); tập kiểm tra là "chưa dùng để chọn mô hình", không phải "chưa ai xem" (PT 17/10 đã gửi toàn bộ dữ liệu qua TADSS, `HighValueThreshold` 750 lấy từ p90 toàn bộ dataset); quần thể giữ đơn 0 đêm như bản thăm dò (PT bỏ các đơn này), ảnh hưởng không đáng kể với nhóm được định tuyến.
