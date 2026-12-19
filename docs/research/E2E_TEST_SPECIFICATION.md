# ĐẶC TẢ TỪNG BƯỚC CÁC KỊCH BẢN KIỂM THỬ ĐẦU–CUỐI (E2E-01…E2E-38)

| | |
| :--- | :--- |
| **Trạng thái** | Bản đặc tả cho Phase 6–8, **chưa hiện thực**; **rà lại theo mã BE / FE thật và bản deploy ngày 03/12/2026 (P6-72)**; SV2 review. Bản đầu do SV1 viết ngày 12/10/2026 theo yêu cầu người dùng (task T5.27, gói 5.7), bàn lại với SV2 sau Phase 5 |
| **Sở hữu** | Đặc tả **từng bước** của mỗi kịch bản E2E: điều kiện trước, thao tác, quan sát kỳ vọng ở giao diện, API, DB và TADSS, minh chứng, tiêu chí đạt |
| **Không sở hữu** | Mã kịch bản, tiêu chí tóm tắt và KPI: [`EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md`](EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md) Mục 4.8 và Mục 5 (khi khác nhau, methodology đúng). Hợp đồng BE ↔ FE (route, DTO, mã lỗi, sự kiện SignalR, câu hỏi mở Q1–Q11): [`DEPOSIT_APPROVAL_API.md`](../../../SmashCourt-BE/docs/api/DEPOSIT_APPROVAL_API.md). Hợp đồng BE ↔ TADSS: [`INTEGRATION_SPEC.md`](../contracts/INTEGRATION_SPEC.md). Dựng và vận hành E-STAGING: [`MASTER_EXECUTION_PLAN.md`](../planning/MASTER_EXECUTION_PLAN.md#môi-trường-tích-hợp-e-staging) |
| **Hiện thực** | **Từ 02/12/2026 (P6-69) bỏ bản chạy trên MSW**: Playwright chạy thẳng trên hệ thống thật (E-STAGING), E2E-15…E2E-25 (kịch bản nghiệp vụ, thêm 02/12) chạy cùng đợt; nhóm R E2E-26…E2E-38 (chiến lược cọc theo rủi ro, Epic 6D-C, thêm 11/12) chạy trên giai đoạn PRIMARY (task T19). Kế hoạch cũ: Phase 6: bản chạy trên MSW (FE-02, T6.15, SV2). Phase 7: chuyển Playwright sang E-STAGING (T7.3) và smoke các luồng của Gate M7 (T7.1). Phase 8: chạy chính thức E2E-01…E2E-14 kèm video và trace (T8.4, SV2) |

Tài liệu này không chọn selector, tên file test hay câu SQL cụ thể; các chi tiết đó chốt khi hiện thực (Mục 8). Mọi giá trị trong ví dụ là giá trị mẫu.

---

## 1. Mục đích và phạm vi

- **Mục đích:** mỗi kịch bản E2E của danh mục được viết thành các bước đủ chính xác để hai người chạy độc lập cho cùng kết luận đạt/không đạt, và để bản trên MSW (Phase 6) và bản trên E-STAGING (Phase 7–8) dùng chung một kịch bản.
- **Trong phạm vi:** luồng cọc, chờ duyệt, duyệt/từ chối, hết hạn duyệt, cọc 100 % khi có sự cố, thu phần còn lại tại quầy, cập nhật realtime, phạm vi chi nhánh, đặt tại quầy không qua TADSS — trên hệ thống thật FE → BE → TADSS, thanh toán bằng IPN giả có chữ ký đúng khóa sandbox (P6-70, Mục 4.6).
- **Ngoài phạm vi:** tải (LT-04), tiêm lỗi mạng FI-11…FI-14 do SV1 chạy riêng (methodology Mục 4.5), các kịch bản chỉ kiểm được ở mức BE hoặc TADSS (Mục 7). Nội dung email chỉ được ghi nhận là "có gửi", không kiểm nội dung.

---

## 2. Môi trường

### 2.1. MSW — Phase 6 (FE-02)

> **Bỏ từ 02/12/2026 (P6-69, người dùng chốt):** không dựng MSW; mọi kịch bản chạy trên E-STAGING (Mục 2.2) để kiểm cả BE, TADSS, VNPay sandbox và SignalR thật. Mục này giữ để truy vết.

- FE chạy với Mock Service Worker chặn mọi request tới BE; handler trả đúng các ví dụ của `DEPOSIT_APPROVAL_API.md` (FE-03). Không có BE, TADSS, DB hay VNPay thật.
- Mỗi kịch bản ở Mục 5 chạy với **cùng thao tác và cùng kiểm tra giao diện**. Các kiểm tra ở cột *DB*/*TADSS* được thay bằng kiểm request mà FE gửi đi (route, method, body, chỉ dùng `bookingId`, không có `decisionId`). VNPay thay bằng trang trả về giả lập; sự kiện SignalR phát giả lập (cách giả lập chốt ở T6.15).
- Các bước dừng TADSS hay đổi cờ (E2E-05, E2E-06, E2E-11) trên MSW chỉ là chọn response tương ứng: nhánh (d) của `POST /api/bookings/online` cho E2E-05/06, 503 `TADSS_UNAVAILABLE` rồi 200 cho E2E-11.

### 2.2. Môi trường chạy (bản deploy, P6-70)

> **Từ 03/12/2026 (P6-70):** bản cũ của mục này (ba repo dựng bằng Docker Compose, DB trên Neon `tadss-dev`, Mailpit, VNPay sandbox nhận callback qua ngrok) không còn dùng. Đợt Playwright chạy như dưới đây; cách chạy chi tiết: [plan F17](../../spec/PHASE6_PLAN_6B-F17_PLAYWRIGHT_E2E.md).

- **FE:** bản production trên Vercel (`https://smashcourt-ai.vercel.app`); trước mỗi đợt ghi commit FE đang chạy.
- **BE, TADSS, AI:** bản deploy trên máy nhóm (`SmashCourt-BE/deploy/docker-compose.yml`), container `smashcourt-be`, `tadss-runtime`, `smashcourt-ai`. Trình duyệt gọi BE qua ngrok; công cụ test gọi thẳng BE `http://127.0.0.1:8080`, TADSS `http://127.0.0.1:8081`.
- **DB:** PostgreSQL của bản deploy (`127.0.0.1:15432`): database `smashcourt` của BE (chép từ `tadss-dev` bằng `deploy/seed-db.sh`) và database `tadss` của TADSS (schema `tadss`). Không đụng Neon.
- **Thanh toán:** không mở trang VNPay; làm theo Mục 4.6.
- **Email:** SMTP thật của bản deploy. Địa chỉ thử `@smashcourt.test` không nhận thư (thư báo lỗi dội về hộp gửi là bình thường). Bước "Email gửi khách (chỉ ghi nhận)" kiểm bằng log BE (`docker logs smashcourt-be`): có dòng gửi thư cho đúng booking.
- **Log và trace:** dashboard Vận hành trên Grafana Cloud, hoặc `docker logs smashcourt-be`, `docker logs tadss-runtime`. Không có Grafana local.
- **Dừng / chạy TADSS:** `docker stop tadss-runtime`, `docker start tadss-runtime`. **Đổi cờ** `EnableTadssDecision`: `bash SmashCourt-BE/deploy/tadss-flag.sh off|on|status` (không khởi động lại BE).
- **Cấu hình TADSS:** đúng cấu hình bản deploy, không đổi trong đợt: `DefaultDecisionStrategy` 2.2.0, cache quyết định tắt (P6-58), giảm cọc giờ thấp điểm bật (Mục 3.3). Trước Epic 6D-C bản deploy không có rule định tuyến; từ giai đoạn PRIMARY (RUNBOOK mục 2.7) có một rule `HasAdverseHistory` ⇒ `RiskAdjustedDecisionStrategy` 1.0.0, nên khách dùng chung của E2E-01…25 phải giữ lịch sử sạch (Mục 4.6) để vẫn đi Default; nhóm R (E2E-26…38) cần đúng cấu hình này.
- **Link thanh toán có hạn** (P6-27): link hết hạn trước hạn thanh toán 2 phút (`vnp_ExpireDate` trong `paymentUrl`). Trang kết quả đọc `bookingStatus` của `POST /api/payments/vnpay/confirm` (P6-28).
- Các kịch bản chạy **tuần tự**: E2E-05 đổi cờ, E2E-06 và E2E-11 dừng TADSS, là trạng thái dùng chung của cả hệ thống, nên không chạy song song với kịch bản khác.
- **Mạch ngắt của BE bật** (P6-57, `TadssConfig__CircuitEnabled=true` trong compose deploy): một lần gọi TADSS lỗi mà `/health/ready` cũng lỗi thì BE ngừng gọi TADSS, đơn online cọc 100 % cho tới khi một đơn thử thành công (BE kiểm `/health/ready` 10 giây một lần). **Điều kiện chung trước mỗi đợt chạy và sau mỗi lần khởi động lại TADSS** (E2E-06 bước 3, E2E-11 bước 4): `GET http://127.0.0.1:8081/health/ready` trả 200 rồi chờ thêm **15 giây** trước khi đặt đơn kế tiếp.

### 2.3. Mốc thời gian dùng trong kịch bản

| Đại lượng | Giá trị | Nguồn |
| :--- | :--- | :--- |
| Hạn duyệt | `approvalExpiresAt = min(T0 + WindowMinutes, giờ bắt đầu − MinLeadMinutes)`, mặc định `WindowMinutes = 30`, `MinLeadMinutes = 120`; nếu kết quả ≤ T0 thì TADSS trả `APPROVED` cọc 100 % (`APPROVAL_WINDOW_UNAVAILABLE`) thay cho `NEED_APPROVAL` | INTEGRATION_SPEC §1.1; `CONFIGURATION_REFERENCE.md` `Tadss:Approval` |
| Khung giờ cho các ca chờ duyệt có cửa sổ đầy đủ | Giờ bắt đầu ≥ T0 + 150 phút ⇒ `approvalExpiresAt = T0 + 30 phút` | Suy từ dòng trên |
| Khung giờ cho E2E-04 (hết hạn nhanh) | Giờ bắt đầu − 120 phút − T0 ∈ [3; 10] phút ⇒ `approvalExpiresAt = giờ bắt đầu − 120 phút` | Suy từ dòng trên |
| Chu kỳ job hết hạn duyệt | 1 phút (như job hủy `PENDING` quá hạn hiện có) | DEPOSIT_APPROVAL_API Mục 7 |
| Hạn thanh toán sau khi duyệt | 15 phút (Q2, chốt 18/10/2026), không vượt giờ bắt đầu; cũng là hạn giữ chỗ tuyệt đối của đơn (thanh toán lại không kéo dài quá mốc này) | DEPOSIT_APPROVAL_API Q2, Mục 3.3 |
| Hạn thanh toán khi tạo booking `PENDING` | 10 phút (hành vi hiện có) | UC-BOOKING-01 |
| Cửa sổ check-in | Từ 15 phút trước tới 15 phút sau giờ bắt đầu | UC-BOOKING-05 |
| Hiệu lực khi đổi `EnableTadssDecision` | < 2 giây, không khởi động lại | INTEGRATION_SPEC §4.1; KPI SC5 |
| Chu kỳ job outcome | 5 phút, tối đa 20 booking mỗi chu kỳ, gửi tuần tự (chốt 27/10, P6-19, P6-26); E2E chờ tối đa 2 chu kỳ | spec Phase 6 Mục 7.11 |
| Lúc outcome đến hạn gửi | Đơn hủy: chu kỳ kế tiếp sau khi hủy. Đơn khách đến (`COMPLETED`) hoặc không đến (`NO_SHOW`): **chỉ sau giờ kết thúc chơi** của đơn, kể cả khi đã check-out sớm | BE `TadssOutcomeMapper` |
| Đánh dấu không đến | Đơn đã cọc chưa check-in, quá giờ bắt đầu 15 phút; job 5 phút một lần | BE `BookingJob` (Job-04) |
| Lịch sử khách gửi TADSS | Một lần hoàn tất hoặc không đến chỉ được tính khi giờ kết thúc chơi của đơn đó đã qua | BE `CustomerHistoryCalculator` |
| Đặt online | Slot chưa bắt đầu là đặt được (không có thời gian đặt trước tối thiểu); mốc giờ theo bước 30 phút, tối đa 12 giờ (P6-61) | BE `CreateOnlineBookingDto` |

T0 là thời điểm FE gửi `POST /api/bookings/online`. Khung giờ đặt phải nằm trong giờ mở cửa và bảng `time_slots` của chi nhánh thử. Các kịch bản phải chơi ngay hôm nay (Mục 3.2) chọn slot theo lưới 30 phút: E2E-04 chờ tới lúc có slot thỏa khoảng [3; 10] phút; E2E-09, E2E-15, E2E-20, E2E-22 đặt slot bắt đầu ở mốc 30 phút kế tiếp để check-in được ngay (cửa sổ check-in từ 15 phút trước giờ bắt đầu).

---

## 3. Điều kiện chung và dữ liệu thử

### 3.1. Tài khoản theo vai trò

Bí danh dưới đây dùng trong mọi kịch bản. Tài liệu không ghi mật khẩu; danh sách bước tạo lại nằm trong ghi chú của T7.2 (MASTER_EXECUTION_PLAN, mục Dữ liệu, bước 6).

| Bí danh | Vai trò | Chi nhánh | Dùng trong |
| :--- | :--- | :--- | :--- |
| `OWNER-1` | `OWNER` | Mọi chi nhánh | E2E-08 |
| `MGR-A1` | `BRANCH_MANAGER` | `CN-A` | E2E-02, 03, 04, 05, 07, 08, 10, 11, 12, 13 |
| `MGR-A2` | `BRANCH_MANAGER` | `CN-A` (Manager thứ hai) | E2E-07, 10. **Không dựng được (03/12, P6-70):** BE chỉ cho mỗi chi nhánh một Quản lý (`BranchManagerService` gỡ người cũ khi gán người mới) ⇒ đợt Playwright dùng `OWNER-1` làm người duyệt thứ hai |
| `MGR-B1` | `BRANCH_MANAGER` | `CN-B` (Manager chi nhánh khác) | E2E-08 |
| `STAFF-A1` | `STAFF` | `CN-A` | E2E-08, 09, 10, 13 |
| `CUS-STD` | `CUSTOMER` | — | Khách hạng thấp nhất (`STANDARD` sau ánh xạ), lịch sử sạch (không có booking `NO_SHOW`, chưa từng để hết hạn thanh toán, chưa từng hủy muộn tức đã trả cọc mà được hoàn dưới 100 %): các ca `APPROVED` (E2E-01, 05, 06, 09) và người đặt lại slot ở E2E-03 |
| `CUS-EXPIRY` | `CUSTOMER` | — | Khách có ít nhất `PaymentExpiryRejectThreshold` (5) booking hủy vì hết hạn thanh toán, nhiều hơn số booking hoàn tất (dựng bằng SQL): ca bị từ chối (E2E-14, E2E-21) |
| `CUS-SLV` | `CUSTOMER` | — | Khách hạng có giảm giá thành viên > 0 (hạng thứ hai trở lên), không có booking `NO_SHOW` hay hết hạn thanh toán: E2E-15, 22, 23 |
| `CUS-RACE` | `CUSTOMER` | — | Khách tranh slot với `CUS-STD` ở E2E-17; là người **để đơn hết hạn** trong kịch bản đó (Mục 4.6) |
| `CUS-NOSHOW` | `CUSTOMER` | — | Khách có đúng `NoShowReviewThreshold − 1` (1) booking `NO_SHOW` đã kết thúc (dựng bằng SQL): E2E-20 |
| `CUS-REVIEW` | `CUSTOMER` | — | Khách tạo các đơn chờ duyệt (E2E-02, 03, 04, 05, 07, 08, 10, 11, 12) theo điều kiện N ở Mục 3.3; ở E2E-05 còn đặt slot thỏa điều kiện N khi cờ tắt |
| `CUS-REFUND` | `CUSTOMER` | — | Khách **riêng** cho các kịch bản làm đổi lịch sử bằng hủy muộn: E2E-16 (ba đơn đã trả cọc, hủy ở mốc 100 %, 50 %, 0 %) và đơn hủy hoàn 50 % của E2E-25. Hủy muộn (đã trả cọc thành công, hoàn < 100 %) là thiệt hại trong lịch sử gửi TADSS; nếu dùng `CUS-STD` thì khách bị `RiskAdjusted` nâng cọc và mọi kịch bản sau trong cùng lượt tính cọc kỳ vọng sai (plan 6D-C Mục 11.3, T16). Lịch sử seed: sạch |
| `CUS-P1`, `CUS-P3`, `CUS-P5`, `CUS-P6`, `CUS-P7`, `CUS-P9` | `CUSTOMER` | — | Chân dung khách của plan 6D-C Mục 6.1 cho nhóm R (E2E-26…38, chưa viết bằng Playwright), lịch sử dựng sẵn bằng SQL ở `e2e/setup/history.ts` (đếm đúng cách `CustomerHistoryCalculator` của BE): P1 một lần không đến (n 1, k 1); P3 bốn lần hủy muộn (hoàn 50 %, 50 %, 50 %, 0 %) và sáu lần chơi đủ (10, 4); P5 hạng thứ ba (GOLD), một lần không đến và năm lần chơi đủ (6, 1); P6 ba lần hủy sớm hoàn 100 % và hai lần chơi đủ (5, 0), hủy sớm không là thiệt hại; P7 một lần không đến, kịch bản tự thêm lần chơi đủ (R8); P9 một lần không đến cách đây 400 ngày (suy giảm theo thời gian, contract v3) |
| `CUS-R6`, `CUS-R11`, `CUS-R12` | `CUSTOMER` | — | Khách riêng của các kịch bản nhóm R làm **đổi** lịch sử: R6 (trả cọc rồi hủy ở mốc 50 %), R11 (không trả tiền, hết hạn), R12 (hủy sớm hoàn 100 %). Mỗi khách có hình dạng P1 (một lần không đến) để đơn đầu bị nâng cọc. Khách của kịch bản chỉ đọc (R2, R3, R10, R13…) dọn đơn bằng quyền nhân viên (`STAFF_CANCELLED`, không vào lịch sử), không bằng hủy của khách |

Khách vãng lai không dùng trong E2E đặt online: từ Phase 6 đặt sân online bắt buộc đăng nhập `CUSTOMER` (DEPOSIT_APPROVAL_API P6-01; FE đã chỉ cho đặt khi đăng nhập từ 12/05/2026). Khách vãng lai chỉ xuất hiện ở đặt tại quầy (E2E-13). Mọi email của persona là địa chỉ thử `@smashcourt.test`, số điện thoại là số thử. **Mỗi lượt chạy dựng tài khoản khách mới** (P6-72): lịch sử khách là đầu vào của TADSS, tài khoản dùng lại qua nhiều lượt sẽ mang lịch sử của lượt trước làm đổi quyết định (Mục 4.6).

### 3.2. Chi nhánh, sân, bảng giá

- Hai chi nhánh dành riêng cho E2E, `CN-A` và `CN-B` (tên "SmashCourt E2E A / B"), hoạt động trong lúc chạy và chuyển `INACTIVE` sau đợt; mỗi chi nhánh ít nhất 5 sân thường và 2 sân VIP; giờ mở cửa 06:00 – 22:00 (khung giờ có giá của hệ thống `time_slots` chỉ từ 06:00 tới 22:00, mở rộng hơn thì slot ngoài khung không tính được tiền), nên kịch bản chơi hôm nay phải chạy trước khoảng 21:00. Chi nhánh riêng giữ cho màn hình của Manager / Staff thử chỉ chứa dữ liệu thử (Mục 3.5) và không có người thật đăng ký chờ slot nhận thông báo. Mỗi chi nhánh chỉ có một Quản lý (BE gỡ người cũ khi gán người mới), nên không gán Quản lý thử vào chi nhánh thật.
- Mỗi kịch bản dùng **slot riêng** (sân + ngày + giờ) để không đụng slot lock của kịch bản khác; bảng phân slot lập trước mỗi đợt chạy.
- **Ngày chơi:** kịch bản không cần giờ gần đặt slot từ 20 ngày tới trở đi. Kịch bản phải chơi hoặc hết hạn ngay trong lượt đặt slot **hôm nay**: E2E-04, E2E-09, E2E-15, đơn thứ ba của E2E-16, E2E-20, E2E-22, E2E-24 bước 2 và mọi đơn của E2E-25.
- Ghi lại `finalTotal` (ký hiệu F) của từng slot thử theo bảng giá để tính số cọc kỳ vọng. Giá sân cao nhất của bản deploy là 350.000 đ/giờ (VIP), nên đơn ≥ 2.000.000 đ (điều kiện N1) cần khoảng 2 sân VIP × 3 giờ cao điểm.
- Cho E2E-15…E2E-25 (thêm 02/12): `CN-A` có một khuyến mãi phần trăm có trần `PROMO-PCT` (ví dụ 10 %, trần 50.000 VND) đang hiệu lực, ít nhất hai dịch vụ bán tại quầy, bảng giá có ít nhất một ranh giới cao điểm / thấp điểm trong ngày (E2E-24). Chính sách hủy của bản deploy (đọc lại `GET /api/cancel-policies` trước lượt chạy): hủy trước **24 giờ** hoàn **100 %** (H1, P1), trước **2 giờ** hoàn **50 %** (H2, P2), trong vòng 2 giờ hoàn **0 %** (P3). Mọi số tiền kỳ vọng tính theo quy tắc làm tròn của P6-62 (`MoneyHelper.RoundVnd`, nửa đồng làm tròn lên).

### 3.3. Hạng thành viên, mức cọc và điều kiện tạo `NEED_APPROVAL`

Strategy mặc định (`DefaultDecisionStrategy` 2.2.0) với tham số của bản deploy (mặc định của `CONFIGURATION_REFERENCE.md`, `Tadss:Strategies:Default`, cộng giảm cọc giờ thấp điểm bật); BE ánh xạ hạng theo thứ tự `MinPoints` tăng dần (INTEGRATION_SPEC §4.2). Bảng dưới là tỷ lệ **giờ cao điểm**, hoặc mọi giờ khi môi trường chạy E2E tắt giảm cọc giờ thấp điểm (mặc định của mã):

| Khách | Hạng gửi TADSS | Tỷ lệ cọc khi `APPROVED` |
| :--- | :--- | :--- |
| Khách vãng lai; hạng thứ nhất hoặc chưa có hạng | `STANDARD` | 0.5 |
| Hạng thứ hai | `SILVER` | 0.4 |
| Hạng thứ ba | `GOLD` | 0.3 |
| Hạng thứ tư trở lên | `PLATINUM` / `DIAMOND` | 0.2 |

Số cọc kỳ vọng: `depositAmount = round(F × rate)`, VND không có chữ số thập phân, làm tròn nửa xa số 0 (INTEGRATION_SPEC §3.6, DEPOSIT_APPROVAL_API 2.2).

**Giảm cọc giờ thấp điểm (P6-59):** môi trường bật `OffPeakDiscountEnabled` như bản deploy (STANDARD, SILVER; tối đa 0.3) thì khách STANDARD hoặc SILVER **chưa từng** không đến và **chưa từng** để hết hạn thanh toán, đặt slot ngoài giờ cao điểm (`Tadss:Calendar`: thứ Hai–Sáu 17:00–21:00, thứ Bảy–Chủ Nhật 08:00–21:00; mốc bắt đầu tính là cao điểm, mốc kết thúc không), được tỷ lệ 0.3 với `reason_code = OFF_PEAK_DEPOSIT` (lý do có dấu vân tay tham số của strategy). Kịch bản nào kỳ vọng tỷ lệ theo hạng thì chọn slot giờ cao điểm, hoặc ghi rõ tỷ lệ thấp điểm. Kịch bản đặt slot **hôm nay** (Mục 3.2) không chọn được giờ: tỷ lệ kỳ vọng tính theo giờ của slot lúc chạy (`CUS-STD`: 0.5 trong giờ cao điểm, 0.3 ngoài giờ; `CUS-SLV`: 0.4 và 0.3).

- **Điều kiện A (kỳ vọng `APPROVED`):** F < `HighValueThreshold` (mặc định 2.000.000 VND) và khách có ít hơn `NoShowReviewThreshold` (mặc định 2) lần không đến. Với r = 0.5 của `CUS-STD` ở E2E-01, 05, 06, 09: slot giờ cao điểm (hoặc môi trường tắt giảm cọc).
- **Điều kiện N (kỳ vọng `NEED_APPROVAL`).** Đợt Playwright dùng **N2** cho mọi đơn chờ duyệt của `CUS-REVIEW` và **N1** cho E2E-23, E2E-24; không dùng N3 vì phải đổi cấu hình TADSS của bản deploy (P6-72):
  - N1 — đơn có F ≥ `HighValueThreshold` (nhiều sân cùng khung giờ hoặc nhiều giờ), giữ nguyên cấu hình mặc định;
  - N2 — `CUS-REVIEW` có ít nhất `NoShowReviewThreshold` booking `NO_SHOW` đã kết thúc (dựng bằng SQL, Mục 3.4);
  - N3 — hạ `Tadss:Strategies:Default:HighValueThreshold` của TADSS staging bằng biến môi trường (chỉ cấu hình, như cách PT cấu hình instance riêng), ghi giá trị vào cấu hình đã dùng của minh chứng.
- Với điều kiện N, giờ bắt đầu phải đủ xa theo Mục 2.3, nếu không TADSS trả `APPROVED` cọc 100 % (`APPROVAL_WINDOW_UNAVAILABLE`).
- Điều kiện N là thuộc tính của **cặp khách + slot**: N1 và N3 là thuộc tính của slot (F ≥ ngưỡng, khách nào đặt cũng cần duyệt), N2 là thuộc tính của khách `CUS-REVIEW` (slot nào cũng cần duyệt, khách khác đặt cùng slot thì `APPROVED`). Vì vậy mọi đơn chờ duyệt đều do `CUS-REVIEW` đặt trên slot thỏa cách đã chọn; bước nào cho khách khác đặt lại slot đó (E2E-03 bước 5) ghi kỳ vọng riêng cho từng cách.

- **Điều kiện R (kỳ vọng `REJECTED`):** khách `CUS-EXPIRY` có `paymentExpiredCount ≥ PaymentExpiryRejectThreshold` (mặc định 5) và `paymentExpiredCount > completedCount`. Điều kiện R xét trước điều kiện N: khách này bị từ chối kể cả khi đặt slot giá trị lớn. Lịch sử hết hạn thanh toán dựng bằng SQL trên DB của bản deploy lúc dựng dữ liệu (Mục 3.4).

### 3.4. Dựng và dọn dữ liệu

1. Dữ liệu thử dựng trên DB của bản deploy bằng lệnh dựng của bộ Playwright ([plan F17](../../spec/PHASE6_PLAN_6B-F17_PLAYWRIGHT_E2E.md) Mục 2): tài khoản theo Mục 3.1 (khách tạo mới mỗi lượt), chi nhánh, sân, giá, dịch vụ, khuyến mãi theo Mục 3.2; lịch sử không tạo được qua giao diện (hạng, `NO_SHOW` cho N2 và `CUS-NOSHOW`, hết hạn thanh toán cho `CUS-EXPIRY`, chân dung `CUS-P*` gồm đơn hoàn tất, không đến, hủy muộn và hủy sớm có hóa đơn, thanh toán, khoản hoàn khớp sổ cái) tạo bằng SQL. Lệnh dựng chạy lại được nhiều lần.
2. Sau đợt: hủy đơn còn mở, khóa tài khoản thử (`INACTIVE`), chuyển chi nhánh thử `INACTIVE`.
3. Không bao giờ sửa dữ liệu của Neon `main` hay `tadss-dev`; migration mới của DB TADSS không được tự áp (D-05).

### 3.5. Dữ liệu cá nhân

DB của bản deploy chép từ `tadss-dev`, nên có cả dữ liệu thật của `main` (tên, số điện thoại khách, booking thật). Vì vậy:

- Video, trace, ảnh chụp màn hình và log của E2E có thể chứa dữ liệu cá nhân: **không commit, không chia sẻ ra ngoài nhóm** (MASTER_EXECUTION_PLAN, mục Dữ liệu, bước 1). Chúng nằm trong thư mục `evidence/` ở gốc repo TADSS (đã gitignore) hoặc thư mục tương đương ngoài repo.
- Chỉ dùng tài khoản thử và chi nhánh thử; không đăng nhập bằng tài khoản của khách thật, không thao tác trên booking thật.
- Màn hình của `OWNER-1` thấy mọi chi nhánh: ở E2E-08 lọc theo chi nhánh thử trước khi chụp; ảnh đưa vào báo cáo chỉ lấy từ màn hình chỉ có dữ liệu thử.
- Không bao giờ xuất dữ liệu từ nhánh `tadss-dev` cho RP (MASTER_EXECUTION_PLAN, mục Thứ tự với việc xuất CSV RP).

### 3.6. Chuẩn bị trước mỗi đợt chạy

1. Ghi commit của ba repo, digest image, cấu hình đã dùng (không kèm bí mật), thông số máy.
2. Xác nhận đang chạy trên bản deploy: ba container `smashcourt-be`, `tadss-runtime`, `smashcourt-ai` `healthy`, image đúng bản đã ghi ở bước 1; công cụ test kết nối DB `127.0.0.1:15432` (database `smashcourt` và `tadss`), không phải Neon.
3. TADSS `GET http://127.0.0.1:8081/health/ready` trả 200 rồi chờ 15 giây (Mục 2.2); `bash SmashCourt-BE/deploy/tadss-flag.sh status` là bật; khóa VNPay sandbox của bản deploy đã nạp vào biến môi trường của công cụ test (không in, không lưu) để ký IPN giả (Mục 4.6).
4. Kiểm giới hạn tốc độ `booking` của BE (vượt ngưỡng trả 429 `OTP_LIMIT_EXCEEDED`, DEPOSIT_APPROVAL_API 3.1) đủ cho số booking của đợt chạy.
5. Ghi mốc bắt đầu `t_start` của đợt; cuối đợt ghi `t_end`. Bộ truy vấn SC6 chỉ xét dữ liệu trong `[t_start; t_end]`.
5a. **LT-04** (methodology 4.6; plan 6A-6 Task 14; chạy ở đợt đo hiệu năng P6-71, **không** thuộc đợt Playwright): BE bật kèm Mailpit. Lượt chính thức (cờ bật) trước khi chạy đối chiếu strategy bằng `GET /api/v3/decisions/{id}` của một đơn thử (`execution.strategyName`, `execution.strategyVersion`), lấy tỷ lệ kỳ vọng của hạng STANDARD từ cấu hình strategy của lượt chạy. Lệnh trong `TADSS-Runtime/tests/load` (k6 2.3.0 cùng image của evaluator, container nối mạng `smashcourt-network`):
   `docker run --rm --network smashcourt-network -v "<tests/load>:/load" -v "<thư mục kết quả>:/out" -w /load/scenarios -e BE_URL=http://smashcourt-be:8080 -e MAILPIT_URL=http://smashcourt-mailpit:8025 -e LT04_BRANCH_ID=<id> -e LT04_PROFILE=full -e LT04_EXPECT=tadss -e LT04_EXPECTED_RATE=<tỷ lệ, hoặc danh sách như 0.5,0.3 khi bật giảm cọc giờ thấp điểm> -e LT04_STRATEGY="<tên phiên bản>" -e LT04_EXPECTED_RATE_SOURCE="<file@commit khóa>" -e SUMMARY_PATH=/out/lt04.json grafana/k6:2.3.0 run --quiet lt04.js`
   (chạy thử cờ tắt: `LT04_PROFILE=smoke LT04_EXPECT=fallback`; tài khoản có sẵn qua `LT04_ACCOUNTS`). Đạt khi k6 thoát 0 (ngưỡng check), rồi chạy K-SC6 (bước 6) cho khoảng của lượt.
6. **Chạy bộ kiểm SC6 (K-SC6) sau đợt** (BE-IT-20; plan 6A-6 Task 11): trong `SmashCourt-BE`, đặt biến môi trường rồi chạy `dotnet test SmashCourt-BE.Tests --filter "Category=Staging"`.
   - `SC6_CONNECTION_STRING`: chuỗi kết nối Npgsql tới database `smashcourt` của bản deploy (`127.0.0.1:15432`), nên dùng role chỉ đọc. Cần quyền đọc `public` của BE; quyền đọc `tadss.decision_executions` chỉ phục vụ phần chẩn đoán "quyết định mồ côi", thiếu quyền **hoặc schema `tadss` nằm ở database khác** (trường hợp của bản deploy: schema `tadss` ở database `tadss`) thì báo cáo ghi `orphanCheckError` và các điều SC6 vẫn được kiểm.
   - `SC6_FROM_UTC = t_start`, `SC6_TO_UTC = t_end` (ISO 8601, bắt buộc, `t_end` phải trước lúc chạy kiểm để tập dữ liệu cố định); `TADSS_BASE_URL` (`http://127.0.0.1:8081`), `TADSS_API_KEY` (điều 5); `SC6_OUTPUT` (đường dẫn file JSON vào Evidence Pack).
   - Đọc trường `status` của file JSON: `PASS` (0 vi phạm và 0 mục không kết luận được, test đạt), `FAIL` (có vi phạm, xem `violations`, `violationsByRule`), `INCONCLUSIVE` (lỗi gọi TADSS, lỗi DB hoặc lượt bị dừng, xem `inconclusiveChecks`, `abortReason`: chạy lại sau khi sửa môi trường, không tính là đạt). `orphanDecisions` chỉ để chẩn đoán, không ảnh hưởng kết luận.

---

## 4. Quy ước chung cho mọi kịch bản

### 4.1. Bốn loại quan sát

| Ký hiệu | Quan sát | Cách lấy |
| :--- | :--- | :--- |
| **UI** | Nội dung, trạng thái giao diện | Assertion của Playwright |
| **API** | Request FE gửi và response BE trả | Network trong trace của Playwright; kiểm `code`, HTTP status, trường của `data` |
| **DB** | Trạng thái database `smashcourt` của bản deploy | Truy vấn **chỉ đọc**; tên cột mới (`tadss_decision_id`, trường cọc, `resolvedBy`/`resolvedAt`/`approvalResult`) chốt ở T6.1 |
| **TADSS** | Bản ghi của TADSS trong schema `tadss` của database `tadss` của bản deploy | Truy vấn chỉ đọc ba bảng `decision_executions`, `decision_overrides`, `decision_outcomes` (cột theo [`DECISION_PERSISTENCE_INVARIANTS.md`](../architecture/DECISION_PERSISTENCE_INVARIANTS.md) Mục B), chỉ xét `role = 'PRIMARY'` |

### 4.2. Định danh và correlation id

- `bookingId`: lấy từ response của `POST /api/bookings/online` (hoặc `/walk-in`) trong trace. FE và giao diện không bao giờ có `decisionId`.
- `decisionId`: đọc từ cột `tadss_decision_id` của booking trong DB; kiểm chéo bằng `tadss.decision_executions.reservation_id = bookingId`.
- Correlation id: `tadss.decision_executions.correlation_id` của quyết định; dùng để tra log và trace trên Grafana Cloud (dashboard Vận hành) hoặc `docker logs smashcourt-be`, `docker logs tadss-runtime`.

### 4.3. Các kiểm tra đặt tên dùng lại

| Mã | Kiểm tra |
| :--- | :--- |
| **K-DEC** | `decision_executions` có đúng một dòng `PRIMARY` với `reservation_id = bookingId`, `idempotency_key = bookingId`, `correlation_id` khác `null`; kèm giá trị `status`, `deposit_rate`, `deposit_amount`, `approval_expires_at`, `execution_type`, `reason_code` mà kịch bản chỉ ra |
| **K-NODEC** | `decision_executions` không có dòng nào với `reservation_id = bookingId` |
| **K-OVR(n)** | `decision_overrides` có đúng `n` dòng với `decision_id` của booking (n = 0 hoặc 1); khi n = 1 kiểm `action`, `deposit_rate`, `deposit_amount`, `actor_id` (= `userId` của Manager), `idempotency_key` (= `{decisionId}:APPROVE` hoặc `:REJECT`) |
| **K-OUT(v)** | Khi outcome đã đến hạn (Mục 2.3) cộng tối đa 2 chu kỳ job: `decision_outcomes` có đúng một dòng với `decision_id` của booking, `outcome = v`. Outcome `COMPLETED` / `NO_SHOW` chỉ đến hạn sau giờ kết thúc chơi, nên K-OUT của các kịch bản đó **kiểm dồn ở cuối nhóm** thay vì chờ tại chỗ |
| **K-SC6** | Bộ truy vấn bất biến booking (methodology Mục 5, điều 1–6) trong `[t_start; t_end]`: 0 vi phạm |

### 4.4. Minh chứng chung

- `run_id` theo methodology Mục 6, ví dụ `EV-20261210-E2E-02-r1`.
- Mỗi kịch bản: báo cáo HTML, trace và video của Playwright; ảnh chụp ở các mốc ghi trong kịch bản; file JSON kết quả các kiểm tra K-*; danh sách `bookingId`, `decisionId`, correlation id; JSON snapshot dashboard Vận hành trên Grafana Cloud trong khoảng thời gian của kịch bản (không lưu ảnh dashboard, như OB-3) với các panel kịch bản nêu, hoặc trích log container nếu không lấy được; manifest SHA-256 cho thư mục lưu (MASTER_EXECUTION_PLAN, mục Thu Evidence).

### 4.5. Tiêu chí đạt chung

Một kịch bản **đạt** khi mọi kỳ vọng của mọi bước đúng, K-SC6 cho 0 vi phạm, và không có lỗi hiển thị cho người dùng ngoài lỗi kịch bản chờ đợi. Thời gian chờ của Playwright (ví dụ 10 giây cho một sự kiện realtime) là tham số kiểm thử, không phải KPI. Mọi kịch bản đều liên quan **SC6**.

### 4.6. Thanh toán giả và dọn đơn trong lượt (P6-70, P6-72)

- **Thanh toán giả.** Bước "thanh toán", "thanh toán sandbox", "VNPay → callback và IPN" trong các kịch bản đều làm như sau: lấy `vnp_TxnRef`, `vnp_Amount`, `vnp_ExpireDate` từ `paymentUrl` mà BE trả; ký bộ tham số kết quả bằng HMAC-SHA512 với khóa sandbox của bản deploy (như BE `VnPayHelper`); gửi IPN `GET /api/payments/vnpay/ipn?...` thẳng tới BE; mở trang quay về của FE `/payment/result?...` với cùng bộ tham số (FE gọi `POST /api/payments/vnpay/confirm`). Thành công: `vnp_ResponseCode = 00`; khách hủy giao dịch: `24`. "Số tiền trên VNPay" = `vnp_Amount / 100`. Không gửi IPN cho link đã quá `vnp_ExpireDate` (VNPay thật chặn), trừ E2E-19 là ca cố ý tiền về muộn.
- **Không để đơn của khách dùng chung hết hạn thanh toán.** Khách STANDARD / SILVER chỉ được giảm cọc giờ thấp điểm khi chưa từng để hết hạn thanh toán, và từ 5 lần hết hạn (nhiều hơn số lần hoàn tất) thì bị `REJECTED`. Vì vậy đơn thừa của `CUS-STD`, `CUS-SLV`, `CUS-REVIEW`, `CUS-NOSHOW` được dọn bằng cách **hủy** (khách hủy đơn chưa trả, không hoàn), không để job hết hạn. Kịch bản cần một đơn hết hạn (E2E-17) dùng `CUS-RACE`.
- **Hủy để dọn** ghi lý do `CUSTOMER_CANCELLED`, không đổi tỷ lệ cọc của khách.
- **Khách dùng chung không được làm đổi lịch sử bằng thiệt hại (T16).** Từ khi `RiskAdjusted` là PRIMARY, khách có không đến hoặc hủy muộn bị nâng cọc, nên `CUS-STD`, `CUS-SLV`, `CUS-RACE` không được hủy muộn (đã trả cọc, hoàn dưới 100 %), không được không đến và không được để đơn hết hạn thanh toán. Kịch bản cần hủy muộn dùng `CUS-REFUND` (E2E-16, đơn hoàn 50 % của E2E-25). Khách chân dung `CUS-P*` và `CUS-R*` (Mục 3.1) dọn đơn bằng quyền nhân viên hoặc chủ (`STAFF_CANCELLED`, không vào lịch sử), không bằng hủy của khách: khách tự hủy đơn chưa trả cũng thành `Cancelled`, làm `n` tăng và đổi mức cọc của đơn kế tiếp.
- **Chạy lại sau T16.** Tệp trạng thái lượt trước (`e2e/.auth/secret.json`) không có các khách mới (`CUS-REFUND`, `CUS-P*`, `CUS-R*`), nên phải dựng lại dữ liệu (`npm run test:e2e`, hoặc `-- --project=seed --no-deps`) trước lượt đầu tiên; chạy riêng một project trên tệp cũ sẽ lỗi `undefined` ở các khách mới.

---

## 5. Các kịch bản

### E2E-01 — APPROVED và thanh toán cọc

**Mục tiêu:** khách đặt sân, TADSS trả `APPROVED`, khách trả đúng số cọc (thanh toán giả, Mục 4.6), booking được xác nhận (`PAID_ONLINE`).

**Điều kiện trước:** Mục 3.6; `CUS-STD` đăng nhập; slot `CN-A` giờ cao điểm thỏa điều kiện A, F đã biết; tỷ lệ kỳ vọng r = 0.5.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-STD` chọn `CN-A`, sân, ngày, khung giờ; xem tóm tắt (UC-BOOKING-01 bước 1–19) | UI: tóm tắt có F |
| 2 | `CUS-STD` bấm "Xác nhận đặt sân" | API: `POST /api/bookings/online` → 201, `status = PENDING`, `depositSource = TADSS`, `depositRate = 0.5`, `depositAmount = round(F × 0.5)`, `remainingAmount = F − depositAmount`, `paymentUrl` khác `null`, `approvalExpiresAt = null` |
| 3 | — | UI: hiển thị `depositAmount` và `remainingAmount` đúng giá trị của response trước khi chuyển sang VNPay |
| 4 | Kiểm DB và TADSS | DB: booking `PENDING`, `source = ONLINE`, trường cọc như bước 2, `tadss_decision_id` khác `null`, slot lock còn hiệu lực. TADSS: K-DEC với `status = APPROVED`, `deposit_rate = 0.5`, `deposit_amount = depositAmount`, `execution_type` ∈ {`AUTOMATED`, `CACHE_HIT`}, `reason_code = TIER_DEPOSIT`; K-OVR(0) |
| 5 | Thanh toán giả thành công (Mục 4.6) | `vnp_Amount / 100` của `paymentUrl` = `depositAmount` |
| 6 | IPN tới BE; trang quay về của FE | UI: trang kết quả thành công. DB: booking `PAID_ONLINE`, hóa đơn `PARTIALLY_PAID`, số đã thanh toán = `depositAmount`. Sự kiện `PaymentSuccess` |
| 7 | `CUS-STD` mở chi tiết booking | API: `GET /api/me/bookings/{id}` → `status = PAID_ONLINE`, trường cọc như bước 2, `approvalReasonCode = null`. UI: "Đã cọc" kèm phần còn lại |
| 8 | Kiểm K-SC6 | 0 vi phạm |

**Biến thể thanh toán hỏng (P6-03):** lặp bước 1–4 với booking mới, rồi gửi kết quả hủy giao dịch giả (`vnp_ResponseCode = 24`, Mục 4.6).

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| V1 | IPN và trang quay về báo thất bại | UI: trang kết quả thất bại có "Thanh toán lại" và "Hủy đơn". DB: booking vẫn `PENDING`, Payment `FAILED`, `expiresAt` ≤ thời điểm IPN + 5 phút. Sự kiện `PaymentFailed` |
| V2 | `CUS-STD` bấm "Thanh toán lại", thanh toán thành công | API: `POST /api/me/bookings/{id}/retry-payment` → 200 với số tiền = `depositAmount`. DB: booking `PAID_ONLINE`; hai Payment (`FAILED`, `SUCCESS`) |
| V3 | (booking khác) lặp V1 rồi bấm "Hủy đơn" | DB: booking `CANCELLED`, `cancel_reason = CUSTOMER_CANCELLED`, slot nhả ngay, không Refund |

**Bản ghi TADSS kỳ vọng:** một quyết định `APPROVED`; không override; chưa có outcome (outcome `COMPLETED` kiểm ở E2E-09).

**Minh chứng:** ảnh ở bước 3, 5, 7; panel "Quyết định theo trạng thái", "Độ trễ p95 theo endpoint".

**Tiêu chí đạt:** số cọc giống nhau ở bốn nơi — UI, response BE, `vnp_Amount / 100` của link thanh toán, `decision_executions.deposit_amount`; trạng thái cuối `PAID_ONLINE`/`PARTIALLY_PAID`; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-02, BE-UT-07, BE-UT-08, BE-IT-02, BE-IT-21, CT-04 · FE-04, FE-09, FE-11 · câu hỏi mở: không.

### E2E-02 — NEED_APPROVAL và Manager duyệt

**Mục tiêu:** đơn cần duyệt không đi tới VNPay; Manager duyệt kèm mức cọc dạng phần trăm; khách nhận kết quả và thanh toán đúng số cọc Manager chọn.

**Điều kiện trước:** `CUS-REVIEW` đăng nhập; slot `CN-A` thỏa điều kiện N, giờ bắt đầu ≥ T0 + 150 phút; `MGR-A1` mở trang hàng chờ ở ngữ cảnh trình duyệt riêng.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-REVIEW` đặt slot | API: 201, `status = PENDING_APPROVAL`, `paymentUrl = null`, `expiresAt = null`, bốn trường cọc `null`, `approvalExpiresAt` ≈ T0 + 30 phút (tính từ lúc TADSS đánh giá; giờ VN). UI: trang "Chờ duyệt cọc" có `bookingCode` và đồng hồ đếm; không chuyển sang VNPay |
| 2 | Kiểm DB và TADSS | DB: booking `PENDING_APPROVAL`, `tadss_decision_id` khác `null`, slot lock hiệu lực tới `approvalExpiresAt`, không có Payment. TADSS: K-DEC với `status = NEED_APPROVAL`, `approval_expires_at` trùng thời điểm của BE, `reason_code` ∈ {`HIGH_VALUE_REVIEW`, `NO_SHOW_HISTORY_REVIEW`} theo điều kiện N đã chọn |
| 3 | `CUS-STD` thử đặt đúng slot đó | API: bị từ chối bằng lỗi slot hiện có (`SLOT_UNAVAILABLE` hoặc `SLOT_UNAVAILABLE_NOTIFY_REGISTERED`); time grid hiện slot đã giữ với nhãn chờ duyệt |
| 4 | — (trang của `MGR-A1` đang mở) | Sự kiện `BookingPendingApproval` và `PendingApprovalQueueChanged` (`ADDED`/`NEW`); FE gọi lại `GET /api/bookings/pending-approval`; UI: đơn xuất hiện với tên khách, sân, giờ, F, lý do cần duyệt (Q6), hạn duyệt |
| 5 | `MGR-A1` mở hộp thoại duyệt, nhập 30 (%) và lý do ≥ 5 ký tự, bấm duyệt | API: `POST /api/bookings/{bookingId}/approve` với body `{ "depositRate": 0.3, "reason": "…" }` (URL và body không có `decisionId`) → 200, `approvalResult = APPROVED`, `status = PENDING`, `depositSource = MANAGER`, `depositRate = 0.3`, `depositAmount = round(F × 0.3)`, `remainingAmount = F − depositAmount`, `expiresAt` = thời điểm duyệt + 15 phút (Q2). UI: hộp thoại đóng, đơn rời hàng chờ (`PendingApprovalQueueChanged` `REMOVED`/`APPROVED`). DB: **không** có Payment (duyệt không tạo Payment/URL VNPay, DEPOSIT_APPROVAL_API P6-10), hóa đơn `deposit_source = MANAGER`, slot lock gia hạn tới `expiresAt` |
| 6 | Kiểm TADSS | K-OVR(1): `action = APPROVE`, `deposit_rate = 0.3`, `deposit_amount = depositAmount` của BE, `actor_id` = `userId` của `MGR-A1`, `idempotency_key = {decisionId}:APPROVE`. Dòng `decision_executions` không đổi (vẫn `NEED_APPROVAL`, bất biến) |
| 7 | — (trang chờ của `CUS-REVIEW` đang mở) | Sự kiện `BookingApprovalResolved` (`APPROVED`); FE gọi lại `GET /api/me/bookings/{id}`; UI: đã duyệt, số cọc, nút thanh toán. Email gửi khách (chỉ ghi nhận có gửi) |
| 8 | `CUS-REVIEW` bấm thanh toán | API: `POST /api/me/bookings/{id}/retry-payment` → 200, `status = PENDING`, `paymentUrl` khác `null`, `vnp_Amount / 100` = `depositAmount`. DB: đúng một Payment `PENDING` với số tiền = `depositAmount`; `expiresAt` **không đổi** (đã bằng hạn giữ chỗ tuyệt đối, DEPOSIT_APPROVAL_API 3.3) |
| 9 | Thanh toán giả thành công (Mục 4.6) | DB: booking `PAID_ONLINE`, hóa đơn `PARTIALLY_PAID`; Payment của bước 8 `SUCCESS`. Sự kiện `PaymentSuccess` |
| 10 | Kiểm K-SC6 | 0 vi phạm (kể cả lúc đơn còn `PENDING_APPROVAL`: điều 2 — có `decisionId` và slot lock) |

**Bản ghi TADSS kỳ vọng:** một quyết định `NEED_APPROVAL`, một override `APPROVE`, chưa có outcome.

**Minh chứng:** ảnh ở bước 1, 4, 5, 7, 8; panel "Quyết định chờ duyệt theo chi nhánh", "Override theo hành động".

**Tiêu chí đạt:** không có Payment nào trước bước 8 (lúc chờ duyệt và ngay sau khi duyệt); sau bước 8 đúng một Payment; hạn thanh toán không bị kéo dài khi bấm thanh toán; cọc = round(F × tỷ lệ Manager nhập) ở UI, response, link thanh toán và `decision_overrides`; đúng một override; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-03, BE-IT-03, BE-IT-05, BE-IT-06, BE-IT-07, BE-IT-18 · FE-04, FE-05, FE-08, FE-10 · câu hỏi mở: không (Q2, Q3, Q5, Q6 đã chốt).

### E2E-03 — Manager từ chối

**Mục tiêu:** Manager từ chối đơn chờ duyệt; khách thấy bị từ chối; slot được giải phóng và đặt lại được.

**Điều kiện trước:** một booking `PENDING_APPROVAL` của `CUS-REVIEW` ở `CN-A` (tạo như E2E-02 bước 1–2); `MGR-A1` mở hàng chờ; trang chờ của `CUS-REVIEW` đang mở.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `MGR-A1` bấm từ chối, nhập lý do ≥ 5 ký tự | API: `POST /api/bookings/{bookingId}/reject` với body `{ "reason": "…" }` → 200, `approvalResult = REJECTED`, `status = CANCELLED`, trường cọc `null`. UI: đơn rời hàng chờ (`REMOVED`/`REJECTED`) |
| 2 | Kiểm DB và TADSS | DB: booking `CANCELLED`, `cancel_source = STAFF`, `cancel_reason = APPROVAL_REJECTED`, `cancelled_at` khác `null`, slot lock đã xóa, không có Payment hay Refund. API nhân viên: `GET /api/bookings/details/{bookingId}` (phiên `MGR-A1`) → `cancelSource = STAFF`, `cancelReason = APPROVAL_REJECTED`, `cancelledByName` = họ tên của `MGR-A1`, `cancelledAt` bằng `cancelled_at` trong DB đổi sang giờ VN (P6-31). TADSS: K-OVR(1) với `action = REJECT`, `deposit_rate`/`deposit_amount` `null`, `idempotency_key = {decisionId}:REJECT` |
| 3 | — (trang chờ của khách) | Sự kiện `BookingApprovalResolved` (`REJECTED`); UI: đơn bị từ chối/đã hủy, nhãn "Không được nhận", không có tên Manager. API khách: `GET /api/me/bookings/{bookingId}` → `cancelSource = STAFF`, `cancelledByName = null`, `cancelledAt` khác `null` (P6-31). Email gửi khách (chỉ ghi nhận) |
| 4 | — (time grid của chi nhánh) | Sự kiện `BookingCancelled`; `GET /api/branches/{branchId}/courts/{courtId}/time-grid` hiện slot trống |
| 5 | `CUS-STD` đặt đúng slot đó | API: 201 (slot đã được giải phóng, không phải `SLOT_UNAVAILABLE`). `status` theo cách tạo điều kiện N đã chọn (Mục 3.3): N2 ⇒ `PENDING`, cọc theo hạng của `CUS-STD` (`depositSource = TADSS`); N1/N3 ⇒ `PENDING_APPROVAL` (F của slot vẫn ≥ ngưỡng). Dọn: `CUS-STD` hủy booking `PENDING` (không để hết hạn, Mục 4.6); booking `PENDING_APPROVAL` do `MGR-A1` từ chối |
| 6 | Chờ job outcome | K-OUT(`REJECTED`) (ánh xạ chốt ở spec Phase 6 Mục 4.4.1) |
| 7 | Kiểm K-SC6 | 0 vi phạm |

**Bản ghi TADSS kỳ vọng:** quyết định `NEED_APPROVAL`, một override `REJECT`, một outcome.

**Minh chứng:** ảnh ở bước 1, 3, 4; panel "Override theo hành động".

**Tiêu chí đạt:** booking `CANCELLED` với `STAFF`; slot đặt lại được ở bước 5; đúng một override `REJECT`; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-IT-06, BE-IT-09, BE-IT-18 · FE-06, FE-08, FE-09 · use case: UC-BOOKING-01 · câu hỏi mở: Q5.

### E2E-04 — Hết hạn duyệt

**Mục tiêu:** Manager không xử lý trước hạn ⇒ job hủy booking, giải phóng sân; không bao giờ tự duyệt; duyệt sau hạn bị từ chối.

**Điều kiện trước:** slot `CN-A` hôm nay thỏa điều kiện N, giờ bắt đầu sao cho giờ bắt đầu − 120 phút − T0 ∈ [3; 10] phút (Mục 2.3; công cụ test chờ tới khi có slot thỏa); `MGR-A1` mở hàng chờ.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-REVIEW` đặt slot | API: 201, `status = PENDING_APPROVAL`, `approvalExpiresAt` = giờ bắt đầu − 120 phút. TADSS: K-DEC với `status = NEED_APPROVAL` (không phải `APPROVAL_WINDOW_UNAVAILABLE`) |
| 2 | `MGR-A1` mở hộp thoại duyệt của đơn, nhập 30 % và lý do, **không bấm gửi** | UI: hộp thoại mở, đơn có đồng hồ đếm |
| 3 | Chờ tới `approvalExpiresAt` + tối đa 2 phút (một chu kỳ job 1 phút cộng biên) | DB: booking `CANCELLED`, `cancel_source = SYSTEM`, `cancel_reason = APPROVAL_EXPIRED`, nguồn cọc `null`, slot lock đã xóa, không có Payment. Sự kiện `BookingExpired` và `PendingApprovalQueueChanged` (`REMOVED`/`EXPIRED`); UI hàng chờ: đơn biến mất sau khi FE tải lại |
| 4 | `MGR-A1` bấm gửi ở hộp thoại đã mở từ bước 2 (hộp thoại vẫn mở khi đơn rời hàng chờ) | API: 409 `APPROVAL_EXPIRED` (kể cả khi job chưa chạy, vì BE kiểm `approvalExpiresAt ≤ now` trước khi gọi TADSS). UI: thông báo "Đơn đã hết hạn duyệt và sẽ được hệ thống hủy tự động.", hộp thoại đóng, tải lại hàng chờ. TADSS: K-OVR(0) |
| 5 | `CUS-REVIEW` mở chi tiết | API: `GET /api/me/bookings/{id}` → `status = CANCELLED`, `cancelReason = APPROVAL_EXPIRED`, `cancelSource = SYSTEM`, `cancelledByName = null`, `cancelledAt` khác `null` và sau `approvalExpiresAt`; UI: đã hủy, nhãn "Chi nhánh chưa xác nhận kịp, bạn chưa bị trừ tiền", dòng "Hệ thống tự hủy" (spec Phase 6 Mục 8.2) |
| 6 | Chờ job outcome | K-OUT(`APPROVAL_EXPIRED`) |
| 7 | Kiểm "không tự duyệt" và K-SC6 | Trong suốt kịch bản: không lúc nào booking ở `PENDING`, không có nguồn cọc `MANAGER`, không có Payment, K-OVR(0); K-SC6 0 vi phạm |

**Bản ghi TADSS kỳ vọng:** quyết định `NEED_APPROVAL`, không override, outcome `APPROVAL_EXPIRED`.

**Minh chứng:** ảnh ở bước 2, 3, 4; mốc thời gian `approvalExpiresAt` và thời điểm booking chuyển `CANCELLED`; panel "Quyết định chờ duyệt theo chi nhánh".

**Tiêu chí đạt:** booking bị hủy trong vòng 2 phút sau hạn; 0 override; 409 `APPROVAL_EXPIRED` ở bước 4; outcome đúng; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-05, BE-IT-08, BE-IT-09, BE-IT-12 · FE-06, FE-08 · câu hỏi mở: không.

### E2E-05 — Tắt cờ EnableTadssDecision

**Mục tiêu:** tắt `EnableTadssDecision` khi hệ thống đang chạy ⇒ booking mới cọc 100 %, không gọi TADSS, khách không thấy lỗi; bật lại thì quay về luồng TADSS.

**Điều kiện trước:** `EnableTadssDecision = true`; `CUS-STD`, `CUS-REVIEW` và `MGR-A1` đăng nhập; đổi cờ bằng `bash SmashCourt-BE/deploy/tadss-flag.sh off|on` (BE nạp lại file cờ, không khởi động lại); bốn slot `CN-A` riêng: slot Q thỏa điều kiện N (giờ bắt đầu ≥ T0 + 150 phút), slot cho bước 2 và bước 6 thỏa điều kiện A, slot cho bước 3 thỏa điều kiện N cùng `CUS-REVIEW` (Mục 3.3). **Trước `t_off`**, `CUS-REVIEW` đặt slot Q để có booking `bQ` ở `PENDING_APPROVAL` (như E2E-02 bước 1–2, K-DEC `NEED_APPROVAL`), nên mọi lượt chạy đều có đơn chờ duyệt cho bước 5.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `tadss-flag.sh off`, ghi `t_off` | BE không khởi động lại; log BE có dòng cờ đổi |
| 2 | Chờ 2 giây; `CUS-STD` đặt slot thỏa điều kiện A | API: 201, `status = PENDING`, `depositSource = FULL_PAYMENT_FALLBACK`, `depositRate = 1`, `depositAmount = F`, `remainingAmount = 0`. UI: luồng thanh toán bình thường, không có thông báo lỗi. TADSS: K-NODEC |
| 3 | `CUS-REVIEW` đặt slot của bước 3 (cặp khách + slot thỏa điều kiện N theo cách đã chọn, nên khi cờ bật sẽ là `NEED_APPROVAL`) | API: 201, `status = PENDING` (không phải `PENDING_APPROVAL`), cọc 100 % như bước 2. TADSS: K-NODEC |
| 4 | Thanh toán giả booking của bước 2 (Mục 4.6) | `vnp_Amount / 100` = F. DB: `PAID_ONLINE` |
| 5 | (Q7) Cờ vẫn tắt: `MGR-A1` duyệt `bQ` (tạo trước `t_off`) với 30 % và lý do R | Q7 đã chốt (BE không đọc cờ khi duyệt): BE vẫn gọi override của TADSS → 200, `status = PENDING`, `depositSource = MANAGER`. TADSS: K-OVR(1) cho `bQ` với `action = APPROVE` |
| 6 | `tadss-flag.sh on`, chờ 2 giây; `CUS-STD` đặt một slot thỏa điều kiện A | API: `depositSource = TADSS`; TADSS: K-DEC |
| 7 | Dọn: hủy các booking chưa trả của bước 3, 5, 6 (Mục 4.6); kiểm K-SC6 | 0 vi phạm; cờ ở trạng thái bật |

**Bản ghi TADSS kỳ vọng:** không có quyết định nào cho các booking tạo khi cờ tắt; `bQ` có một quyết định `NEED_APPROVAL` (tạo trước `t_off`) và một override `APPROVE`; có quyết định cho booking ở bước 6.

**Minh chứng:** `t_off`, thời điểm bật lại, `bookingId` của `bQ` và các bước 2, 3, 6; panel "Request/giây (mọi endpoint)" quanh `t_off`.

**Tiêu chí đạt:** mọi booking tạo khi cờ tắt cọc 100 % `FULL_PAYMENT_FALLBACK` và K-NODEC; `bQ` duyệt được khi cờ tắt (200, K-OVR(1)); không lỗi hiển thị; bật lại có hiệu lực; K-SC6 đạt. Kịch bản này minh họa SC5 trên giao diện; số đo SC5 (< 2 giây) lấy từ FI-13.

**Liên quan:** KPI SC5 (minh họa), SC6 · BE-IT-04, BE-IT-19, FI-13 · FE-04 · câu hỏi mở: Q7.

### E2E-06 — TADSS dừng khi đặt sân

**Mục tiêu:** TADSS dừng hẳn ⇒ booking vẫn tạo được với cọc 100 %, giao diện không báo lỗi; TADSS chạy lại thì luồng trở lại bình thường.

**Điều kiện trước:** `CUS-STD` đăng nhập; hai slot `CN-A` thỏa điều kiện A.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `docker stop tadss-runtime`, ghi thời điểm | `http://127.0.0.1:8081/health/live` không phản hồi |
| 2 | `CUS-STD` đặt slot thứ nhất | API: 201, `status = PENDING`, `depositSource = FULL_PAYMENT_FALLBACK`, `depositRate = 1`, `depositAmount = F`. UI: không có thông báo lỗi; `paymentUrl` có `vnp_Amount / 100` = F. Log BE: lỗi gọi TADSS kèm correlation id |
| 3 | `docker start tadss-runtime`; chờ `/health/ready` 200 rồi 15 giây (Mục 2.2) | — |
| 4 | `CUS-STD` đặt slot thứ hai | API: `depositSource = TADSS`; TADSS: K-DEC |
| 5 | Dọn: hủy hai booking (Mục 4.6); kiểm TADSS và K-SC6 | K-NODEC cho booking ở bước 2; K-SC6 0 vi phạm |

**Bản ghi TADSS kỳ vọng:** không có quyết định cho booking ở bước 2.

**Minh chứng:** ảnh ở bước 2; thời điểm dừng/chạy lại; panel "Request/giây (mọi endpoint)" (khoảng trống lúc TADSS dừng); log của BE trong khoảng dừng có lỗi gọi TADSS kèm correlation id, lấy bằng `docker logs smashcourt-be` (TADSS đang dừng nên không có log phía TADSS).

**Tiêu chí đạt:** bước 2 trả 201, không có lỗi hiển thị, cọc 100 %; bước 4 qua TADSS; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-IT-04, FI-11 · FE-04 · câu hỏi mở: không.

### E2E-07 — Hai Manager duyệt cùng đơn

**Mục tiêu:** hai người có quyền duyệt cùng một chi nhánh (`MGR-A1` và `OWNER-1`, vì mỗi chi nhánh chỉ có một Quản lý, P6-70) gửi duyệt gần như cùng lúc ⇒ đúng một thành công, người còn lại thấy thông báo xung đột; TADSS có đúng một override.

**Điều kiện trước:** một booking `PENDING_APPROVAL` của `CUS-REVIEW` ở `CN-A`; `MGR-A1` và `OWNER-1` đăng nhập ở hai ngữ cảnh trình duyệt riêng, cùng mở hộp thoại duyệt của đơn đó.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `MGR-A1` nhập 30 % và lý do R1; `OWNER-1` nhập 40 % và lý do R2 | — |
| 2 | Hai người bấm gửi cùng lúc (Playwright kích hoạt song song) | API: đúng một response 200 và một 409 `APPROVAL_ALREADY_RESOLVED` |
| 3 | — | UI người thắng: duyệt thành công. UI người thua: "Đơn này đã được xử lý trước đó.", hộp thoại đóng, hàng chờ tải lại, đơn không còn |
| 4 | Kiểm DB và TADSS | DB: booking `PENDING`, nguồn cọc `MANAGER`, `depositRate` = tỷ lệ của người thắng, `resolvedBy` = người thắng, không có Payment (duyệt không tạo Payment, P6-10). TADSS: K-OVR(1) với `actor_id` và `deposit_rate` của người thắng |
| 5 | — | Cả hai trang nhận `PendingApprovalQueueChanged` (`REMOVED`/`APPROVED`) |
| 6 | Lặp bước 1–5 với booking mới: `MGR-A1` duyệt, `OWNER-1` từ chối, gửi cùng lúc | Như trên: một 200, một 409 `APPROVAL_ALREADY_RESOLVED`; trạng thái booking theo người thắng; K-OVR(1) |
| 7 | Dọn: `CUS-REVIEW` hủy booking `PENDING` còn lại (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

Người thua có thể bị chặn ở bước kiểm DB của BE, ở TADSS (`IDEMPOTENCY_KEY_REUSE` hoặc `ALREADY_OVERRIDDEN`) hay ở câu lệnh cập nhật có điều kiện; mọi đường đều trả cùng mã (DEPOSIT_APPROVAL_API Mục 7). Ghi nhận đường nào xảy ra (từ log) chỉ để mô tả.

**Minh chứng:** trace của cả hai ngữ cảnh; ảnh màn hình người thua; panel "Override theo hành động".

**Tiêu chí đạt:** ở cả hai lượt, đúng một 200, một 409 `APPROVAL_ALREADY_RESOLVED` và đúng một override; booking khớp người thắng; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-04, BE-IT-13, BE-IT-15, IT-07 · FE-06 · câu hỏi mở: Q9 (chỉ khi booking còn chờ mà TADSS báo xung đột).

### E2E-08 — Phạm vi chi nhánh

**Mục tiêu:** Manager chỉ thấy và xử lý đơn chờ của chi nhánh được gán; `OWNER` thấy mọi chi nhánh; `STAFF`/`CUSTOMER` không vào được chức năng duyệt.

**Điều kiện trước:** booking `PENDING_APPROVAL` `bA` ở `CN-A` và `bB` ở `CN-B` (đều của `CUS-REVIEW`); `MGR-A1`, `MGR-B1`, `OWNER-1`, `STAFF-A1`, `CUS-STD` đăng nhập ở các ngữ cảnh riêng.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `MGR-A1` mở hàng chờ | API: `GET /api/bookings/pending-approval` (không `branchId` hoặc `branchId` = `CN-A`) → có `bA`, không có `bB`. UI: không có bộ chọn chi nhánh |
| 2 | `MGR-A1` gọi API cùng phiên với `branchId` = `CN-B` | 403 envelope, `code = FORBIDDEN` |
| 3 | `MGR-A1` gọi API cùng phiên `POST /api/bookings/{bB}/approve` với body hợp lệ | 403 envelope `FORBIDDEN`. DB: `bB` không đổi. TADSS: K-OVR(0) cho `bB` |
| 4 | Khi trang của `MGR-A1` và `MGR-B1` đang mở, `CUS-REVIEW` tạo thêm `bB2` ở `CN-B` | Trang `MGR-B1`: `bB2` xuất hiện. Trang `MGR-A1`: không đổi (không nhận sự kiện của `branch_{CN-B}`) |
| 5 | `MGR-B1` mở hàng chờ | Có `bB`, `bB2`; không có `bA` |
| 6 | `OWNER-1` mở hàng chờ không lọc, rồi lọc `CN-B` | Không lọc: có `bA`, `bB`, `bB2`. Lọc `CN-B`: chỉ `bB`, `bB2`. Ảnh chụp chỉ lấy ở trạng thái đã lọc (Mục 3.5) |
| 7 | `STAFF-A1` và `CUS-STD` tìm chức năng duyệt; gọi API hàng chờ cùng phiên | UI: không có menu/trang hàng chờ (RoleGuard). API: 403 **không** theo envelope (`{ "message": "Forbidden", … }`) |
| 8 | Gọi API hàng chờ không đăng nhập | 401 không theo envelope |
| 9 | Dọn: `MGR-A1` từ chối `bA`, `MGR-B1` từ chối `bB`, `bB2`; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** trace các ngữ cảnh; response 403/401 ở bước 2, 3, 7, 8; ảnh hàng chờ của `MGR-A1`, `MGR-B1`, `OWNER-1` (đã lọc).

**Tiêu chí đạt:** không ngữ cảnh nào thấy hay xử lý được đơn ngoài phạm vi; mã/HTTP status đúng từng bước; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-IT-05, BE-IT-11, BE-IT-18 · FE-07, FE-10 · câu hỏi mở: Q5, Q11.

### E2E-09 — Staff thu phần còn lại

**Mục tiêu:** booking đã cọc, khách đến chơi; Staff check-in rồi checkout, thu đúng phần còn lại; TADSS nhận outcome `COMPLETED`.

**Điều kiện trước:** một booking của `CUS-STD` ở `CN-A` theo E2E-01 bước 1–6 (`PAID_ONLINE`), đặt **hôm nay** ở slot bắt đầu tại mốc 30 phút kế tiếp để check-in được ở bước 3 (Mục 2.3); tỷ lệ cọc theo giờ của slot (Mục 3.3); `STAFF-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` mở chi tiết booking | API: `GET /api/bookings/{bookingId}` → `depositAmount` D, `remainingAmount` R = F − D, `paymentStatus = PARTIALLY_PAID`. UI: hiện D và R |
| 2 | (Biến thể) `STAFF-A1` thêm một dịch vụ giá S | API: `POST /api/bookings/{id}/services` thành công; chi tiết mới: `remainingAmount = F + S − D` (tính trên `finalTotal` hiện tại); D không đổi |
| 3 | `STAFF-A1` check-in | API: `POST /api/bookings/{id}/check-in` → booking `IN_PROGRESS`; sự kiện `BookingCheckedIn` |
| 4 | `STAFF-A1` checkout | UI: hộp xác nhận hiện số cần thu = `remainingAmount` hiện tại. API: `POST /api/bookings/{id}/checkout` thành công; sự kiện `BookingCheckedOut` |
| 5 | Kiểm DB | Booking `COMPLETED`, hóa đơn `PAID`, tổng đã thu (VNPay + tiền mặt) = `finalTotal` hiện tại |
| 6 | Sau giờ kết thúc chơi (kiểm dồn cuối nhóm, Mục 4.3) | K-OUT(`COMPLETED`) (booking có thời điểm check-in, P6-26) |
| 7 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh ở bước 1, 4; bản ghi Payment của booking.

**Tiêu chí đạt:** số thu tại quầy = `remainingAmount`; hóa đơn `PAID`; booking `COMPLETED`; một outcome; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-07, BE-IT-09, BE-IT-10 · FE-09 · use case: UC-BOOKING-05, UC-BOOKING-06 · câu hỏi mở: không.

### E2E-10 — Hàng chờ realtime

**Mục tiêu:** hàng chờ của Manager cập nhật không cần tải lại trang khi có đơn mới hoặc khi đơn được xử lý; khi mất kết nối, FE tải lại qua REST nên không mất đơn.

**Điều kiện trước:** `MGR-A1` mở hàng chờ `CN-A`, kết nối SignalR đã thiết lập; `OWNER-1` đăng nhập ở ngữ cảnh khác; `STAFF-A1` mở màn hình của mình.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Ghi số đơn N và badge trên trang `MGR-A1` | — |
| 2 | `CUS-REVIEW` tạo đơn chờ duyệt ở `CN-A` | Trang `MGR-A1` (không tải lại): nhận `BookingPendingApproval`, `PendingApprovalQueueChanged` (`ADDED`/`NEW`), gọi lại `GET /api/bookings/pending-approval`; đơn mới xuất hiện, badge = N + 1 (từ `totalItems`) |
| 3 | `OWNER-1` duyệt đơn đó | Trang `MGR-A1` (không tải lại): đơn biến mất (`REMOVED`/`APPROVED`), badge = N |
| 4 | Làm đứt kết nối SignalR của ngữ cảnh `MGR-A1` và **xác nhận đã đứt** trước khi đi tiếp: chế độ offline của Playwright có thể không đóng WebSocket đang mở, nên đóng hẳn kết nối tới `/hubs/notifications` (ví dụ `page.routeWebSocket` đóng kết nối, kèm chế độ offline để chặn kết nối lại); quan sát được ở chỉ báo kết nối trong ngăn Thông báo (trạng thái đang kết nối lại / mất kết nối) hoặc ở trace (khung WebSocket đóng). Khi đã đứt: `CUS-REVIEW` tạo đơn chờ duyệt khác; rồi bật mạng/bỏ chặn | Sau khi kết nối lại (UI về trạng thái đã kết nối, hoặc trace có lần negotiate/WebSocket mới), FE gọi lại `GET /api/bookings/pending-approval` — request này nằm trong trace **sau** mốc kết nối lại; đơn mới xuất hiện, badge tăng 1, dù sự kiện phát lúc mất kết nối đã mất. Không quan sát được việc đứt kết nối thì bước này không đạt (không kết luận từ chế độ offline đơn thuần) |
| 5 | — (màn hình `STAFF-A1`) | Không có thay đổi giao diện do hai sự kiện hàng chờ (Q5) |
| 6 | Dọn: `MGR-A1` từ chối đơn ở bước 4; `CUS-REVIEW` hủy đơn đã duyệt ở bước 3 (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** trace có khung WebSocket/SignalR (gồm lúc đóng và lúc kết nối lại ở bước 4) và các request REST gọi lại; ảnh chỉ báo kết nối lúc mất và lúc có lại kết nối (nếu UI có); mốc thời gian sự kiện và lúc đơn hiện trên UI.

**Tiêu chí đạt:** bước 2, 3, 4 đúng mà không tải lại trang thủ công; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-IT-18 · FE-08, FE-10 · câu hỏi mở: Q5.

### E2E-11 — TADSS dừng khi duyệt

**Mục tiêu:** khi Manager duyệt mà TADSS không phản hồi ⇒ không có đường lùi cọc 100 %, Manager được báo thử lại, booking vẫn chờ duyệt; TADSS chạy lại thì thử lại thành công với đúng một override.

**Lý do thêm vào danh mục:** quyết định "khi duyệt/từ chối không có đường lùi 100 %" (DEPOSIT_APPROVAL_API, quyết định 4; Mục 5 dòng 13–16) chưa có E2E nào phủ; E2E-06 chỉ dừng TADSS lúc đặt sân.

**Điều kiện trước:** một booking `PENDING_APPROVAL` ở `CN-A` với cửa sổ 30 phút; `MGR-A1` mở hàng chờ; trang chờ của `CUS-REVIEW` đang mở. Toàn bộ kịch bản phải xong trước `approvalExpiresAt`.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `docker stop tadss-runtime` | — |
| 2 | `MGR-A1` duyệt 30 % với lý do R | API: `POST /api/bookings/{bookingId}/approve` → 503 `TADSS_UNAVAILABLE`. UI: thông điệp "Hệ thống duyệt cọc tạm thời không phản hồi. Đơn vẫn đang chờ duyệt…" do FE chọn theo `code` (không phải thông báo lỗi chung); hộp thoại giữ nguyên 30 % và R; có nút "Thử lại ngay" |
| 3 | Kiểm DB và giao diện khách | DB: booking vẫn `PENDING_APPROVAL`, nguồn cọc `null`, không có Payment, slot lock không đổi. Trang khách: vẫn "Chờ duyệt cọc", không nhận `BookingApprovalResolved`. Hàng chờ (tải lại) vẫn có đơn |
| 4 | `docker start tadss-runtime`; chờ `/health/ready` 200 rồi 15 giây (Mục 2.2) | — |
| 5 | `MGR-A1` bấm "Thử lại ngay" | API: cùng body (`depositRate = 0.3`, cùng R) → 200, `status = PENDING`, `depositSource = MANAGER`. UI: đơn rời hàng chờ; trang khách nhận `BookingApprovalResolved` |
| 6 | Kiểm TADSS | K-OVR(1) với `actor_id` của `MGR-A1`, `idempotency_key = {decisionId}:APPROVE` |
| 7 | Dọn: `CUS-REVIEW` hủy đơn đã duyệt (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh ở bước 2, 3, 5; thời điểm dừng/chạy lại TADSS; panel "Override theo hành động"; log của BE ở bước 2 có lỗi gọi override kèm correlation id (`docker logs smashcourt-be`, như E2E-06).

**Tiêu chí đạt:** bước 2 là 503 `TADSS_UNAVAILABLE`, booking không đổi, không cọc 100 %; bước 5 thành công; đúng một override; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-04, BE-IT-14 · FE-06 · câu hỏi mở: không.

### E2E-12 — Bấm duyệt lần hai

**Mục tiêu:** cùng Manager gửi duyệt lần hai từ một tab cũ sau khi lần đầu đã thành công ⇒ 409 `APPROVAL_ALREADY_RESOLVED`, BE không gọi TADSS lần hai, kết quả lần đầu giữ nguyên.

**Lý do thêm vào danh mục:** quy tắc "bấm lần hai sau khi thành công ⇒ 409, không trả lại kết quả cũ" (DEPOSIT_APPROVAL_API 4.2 và Mục 7) chưa có E2E; E2E-07 chỉ phủ hai Manager khác nhau.

**Điều kiện trước:** một booking `PENDING_APPROVAL` ở `CN-A`; `MGR-A1` mở hàng chờ ở hai tab của cùng một phiên đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Tab 2: mở hộp thoại duyệt của đơn, nhập 30 % và lý do R, chưa gửi | — |
| 2 | Tab 1: duyệt 30 % với lý do R | API: 200, `status = PENDING` |
| 3 | Tab 2: bấm gửi ở hộp thoại đã mở (hộp thoại vẫn mở khi đơn rời hàng chờ) | API: 409 `APPROVAL_ALREADY_RESOLVED`. UI: "Đơn này đã được xử lý trước đó.", hộp thoại đóng, tải lại hàng chờ không còn đơn |
| 4 | Kiểm DB và TADSS | DB: booking chỉ chuyển trạng thái một lần, không có Payment (duyệt không tạo Payment, P6-10). TADSS: K-OVR(1); log của TADSS (`docker logs tadss-runtime` hoặc Grafana Cloud) trong khoảng thời gian của kịch bản có đúng một request override cho `decisionId` này |
| 5 | Dọn: `CUS-REVIEW` hủy đơn đã duyệt (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** trace của hai tab; truy vấn log/trace TADSS ở bước 4.

**Tiêu chí đạt:** 409 ở bước 3; đúng một request override tới TADSS và một override; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-IT-13 · FE-05, FE-06 · câu hỏi mở: không.

### E2E-13 — Đặt sân tại quầy không qua TADSS

**Mục tiêu:** booking tại quầy (`WALK_IN`) giữ nguyên hành vi Đồ án 1 khi tích hợp TADSS đang bật: không quyết định cọc, không chờ duyệt.

**Lý do thêm vào danh mục:** quy tắc "chỉ booking `ONLINE` đi qua TADSS; `WALK_IN` không bao giờ có quyết định cọc" (INTEGRATION_SPEC §4.2; DEPOSIT_APPROVAL_API, quyết định 6) cần hồi quy luồng UC-BOOKING-02 trên hệ thống đã tích hợp; E2E-01…E2E-10 chỉ có booking online.

**Điều kiện trước:** `EnableTadssDecision = true`, TADSS `/health/ready` 200; `STAFF-A1` đăng nhập; một slot trống ở `CN-A`.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` tạo booking tại quầy cho khách vãng lai (tên, số điện thoại thử) theo UC-BOOKING-02 | API: `POST /api/bookings/walk-in` → thành công, `BookingDto` có `status = CONFIRMED`, `source = WALK_IN`, `depositRate`, `depositAmount`, `remainingAmount`, `depositSource`, `approvalExpiresAt` đều `null`. UI: không có thông tin cọc hay trạng thái chờ duyệt |
| 2 | Kiểm TADSS | K-NODEC |
| 3 | `MGR-A1` mở hàng chờ | Booking không có trong hàng chờ |
| 4 | `MGR-A1` gọi API cùng phiên `POST /api/bookings/{bookingId}/approve` với body hợp lệ | 409 `BOOKING_NOT_PENDING_APPROVAL`; booking không đổi |
| 5 | — (time grid) | Sự kiện `BookingCreated`; slot hiện đã đặt |
| 6 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh ở bước 1; kết quả K-NODEC.

**Tiêu chí đạt:** booking `CONFIRMED` không trường cọc; K-NODEC; 409 ở bước 4; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-05, BE-UT-07, BE-IT-16 · FE-09 · use case: UC-BOOKING-02 · câu hỏi mở: không.

---

### E2E-14 — Đặt sân bị từ chối theo chính sách

**Mục tiêu:** khách lặp lại việc giữ chỗ rồi để hết hạn thanh toán bị từ chối ngay lúc đặt; không có gì để thanh toán, không giữ slot, không vào hàng chờ duyệt.

**Lý do thêm vào danh mục:** nhánh `REJECTED` của luồng đặt sân (DEPOSIT_APPROVAL_API, Q1) chưa có kịch bản kiểm; strategy mặc định 2.1.0 là nơi đầu tiên sinh ra trạng thái này.

**Điều kiện trước:** `CUS-EXPIRY` thỏa điều kiện R (Mục 3.3); `EnableTadssDecision = true`, TADSS `/health/ready` 200; một slot trống ở `CN-A`; `MGR-A1` mở hàng chờ.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-EXPIRY` đặt slot | API: 400 `BOOKING_REJECTED`, `data = null`. UI: thông báo không nhận đơn, gợi ý chọn khung giờ khác hoặc liên hệ chi nhánh; không hiển thị lý do hay lịch sử của khách |
| 2 | Kiểm TADSS | K-DEC với `status = REJECTED`, `reason_code = REPEATED_PAYMENT_EXPIRY`, `deposit_rate`/`deposit_amount`/`approval_expires_at` rỗng, `strategy_version = 2.2.0`; K-OVR(0) |
| 3 | Kiểm DB và lịch sử khách | Booking `CANCELLED` (hủy trước khi trả lỗi), `cancel_reason = POLICY_REJECTED`, `cancel_source = SYSTEM`, không có slot lock, không có Payment. Lịch sử của `CUS-EXPIRY` có đơn này ở trạng thái đã hủy, không có nút thanh toán |
| 4 | `MGR-A1` mở hàng chờ | Không có đơn của `CUS-EXPIRY`; không nhận `BookingPendingApproval` |
| 5 | `CUS-STD` đặt đúng slot đó | 201 như bình thường (slot đã được nhả); dọn: `CUS-STD` hủy đơn này (Mục 4.6) |
| 6 | Sau chu kỳ job outcome: K-OUT(`REJECTED`) | `decision_outcomes` có đúng một dòng `REJECTED` |
| 7 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh ở bước 1; kết quả K-DEC, K-OUT.

**Tiêu chí đạt:** 400 `BOOKING_REJECTED`; K-DEC đúng; booking `CANCELLED` không Payment; slot đặt lại được; K-SC6 đạt.

---

### E2E-15 — Trọn một buổi chơi có giảm giá thành viên, khuyến mãi và dịch vụ

**Mục tiêu:** đi trọn vòng đời một đơn có đủ các khoản tiền; mọi số tiền ở mọi màn khớp nhau tới từng đồng và khớp sổ của BE.

**Lý do thêm vào danh mục (02/12, P6-69):** E2E-01…E2E-14 dùng khách hạng thấp nhất, không khuyến mãi; chưa kịch bản nào kiểm cùng lúc giảm hạng, khuyến mãi có trần, cọc, dịch vụ và thu tại quầy.

**Điều kiện trước:** `CUS-SLV` (giảm giá thành viên L %), `PROMO-PCT` hiệu lực; hai sân của `CN-A` cùng khung giờ **hôm nay**, bắt đầu ở mốc 30 phút kế tiếp để check-in được ở bước 6; tỷ lệ cọc theo giờ của slot (0.4 giờ cao điểm, 0.3 ngoài giờ, Mục 3.3); `STAFF-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-SLV` chọn hai sân, chọn `PROMO-PCT` ở bước xác nhận | UI: tiền sân C (= `POST /api/prices/calculate`), giảm hạng, khuyến mãi (không vượt trần), tổng F; mọi số trên màn hình bằng số BE tính |
| 2 | Gửi đặt sân | API: `POST /api/bookings/online` → `finalTotal` = F của bước 1 (không lệch 1 đ), `status = PENDING`, `depositAmount` D theo quyết định cọc |
| 3 | Thanh toán giả thành công (Mục 4.6) | Booking `PAID_ONLINE`, hóa đơn `PARTIALLY_PAID`; trang kết quả hiện D và phần còn lại F − D |
| 4 | `STAFF-A1` thêm hai dịch vụ (S1 × q1, S2 × q2) | Chi tiết nhân viên: phần còn lại = F + S1·q1 + S2·q2 − D; D không đổi |
| 5 | `CUS-SLV` mở chi tiết đơn | Cùng tổng, cùng cọc, cùng phần còn lại như màn nhân viên |
| 6 | `STAFF-A1` check-in rồi check-out | Hộp check-out hiện số cần thu = phần còn lại; sau check-out booking `COMPLETED`, hóa đơn `PAID` |
| 7 | Kiểm DB | Tổng Payment `SUCCESS` (VNPay + tiền mặt) = tổng hóa đơn cuối; không có Refund |
| 8 | `CUS-SLV` xem điểm thưởng | `GET /api/loyalty/me`: điểm tăng đúng quy tắc tích điểm của hạng |
| 9 | Kiểm K-SC6; sau giờ kết thúc chơi (kiểm dồn cuối nhóm, Mục 4.3): K-OUT(`COMPLETED`) | 0 vi phạm; một dòng outcome |

**Minh chứng:** ảnh màn xác nhận (bước 1), trang kết quả (bước 3), hộp check-out (bước 6); bảng đối chiếu số tiền UI ↔ API ↔ DB.

**Tiêu chí đạt:** mọi số tiền ở bước 1, 2, 3, 5, 6 khớp nhau và khớp DB tới từng đồng; booking `COMPLETED`; điểm cộng đúng; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-59, P6-62 · BE-UT-07, BE-IT-09, BE-IT-10 · FE-09 · use case: UC-BOOKING-01, UC-BOOKING-05, UC-BOOKING-06 · câu hỏi mở: không.

---

### E2E-16 — Hủy theo từng mốc của chính sách hoàn tiền

**Mục tiêu:** số tiền hoàn khách thấy trước khi hủy, số BE ghi và số nhân viên xác nhận là một; mốc chính sách chọn đúng; tiền hoàn nhận bằng tiền mặt tại chi nhánh đặt sân.

**Điều kiện trước:** `CUS-REFUND` (khách riêng, Mục 3.1) có ba đơn đã trả cọc (D1, D2, D3), giờ bắt đầu lần lượt cách lúc hủy hơn 24 giờ, từ 2 tới 24 giờ, dưới 2 giờ (hôm nay, chưa tới giờ chơi) theo chính sách của bản deploy (Mục 3.2); `STAFF-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-REFUND` mở hộp hủy của từng đơn | UI: "Bạn được hoàn" lần lượt = D1 (100 %), `round(D2 × 50 %)`, 0; câu nhận tiền mặt tại chi nhánh đặt sân |
| 2 | Xác nhận hủy từng đơn | API: `POST /api/me/bookings/{id}/cancel`; đơn có tiền hoàn > 0 ⇒ `CANCELLED_PENDING_REFUND`, số chờ hoàn = số ở bước 1; đơn thứ ba (hoàn 0 %) ⇒ `CANCELLED`, không vào hàng chờ hoàn |
| 3 | `STAFF-A1` mở "Chờ hoàn tiền" | Chỉ có hai đơn đầu; "Cần hoàn" = số ở bước 1 |
| 4 | `STAFF-A1` xác nhận hoàn từng đơn | Hộp xác nhận ghi đúng số; đơn rời hàng chờ, `CANCELLED_REFUNDED`; khách thấy "Đã hoàn" đúng số |
| 5 | Kiểm K-SC6 | 0 vi phạm; tổng Refund = tổng số ở bước 1 |

**Minh chứng:** ảnh ba hộp hủy (bước 1) và hàng chờ hoàn (bước 3).

**Tiêu chí đạt:** ba con số (xem trước, BE, nhân viên) bằng nhau ở mỗi đơn; đơn hoàn 0 % không vào hàng chờ; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-62 · F1, F2 (handoff FE) · BE-UT-10, BE-UT-15, BE-IT-10 · FE-09 · use case: UC-BOOKING-03 · câu hỏi mở: không.

---

### E2E-17 — Hai khách tranh một khung giờ

**Mục tiêu:** không bao giờ có hai đơn còn hiệu lực trùng sân, trùng giờ; chỗ giữ hết hạn được nhả cho người sau; lưới giờ cập nhật realtime. Người giữ chỗ rồi để hết hạn là `CUS-RACE` (Mục 4.6).

**Điều kiện trước:** `CUS-STD` và `CUS-RACE` mở cùng sân, cùng ngày ở hai trình duyệt; slot X còn trống.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-RACE` đặt slot X, không trả cọc | Booking `PENDING`; lưới giờ của `CUS-STD` tự đổi X sang đang giữ (không tải lại trang) |
| 2 | `CUS-STD` cố đặt X (từ lưới cũ hoặc gửi thẳng API) | API: 4xx, slot đã được giữ; UI hiện câu của BE, không tạo đơn |
| 3 | Rút hạn thanh toán đơn của `CUS-RACE` (SQL rút hạn ở handoff FE Mục 4.4) và chờ job 1 phút | Đơn `CANCELLED` (`PAYMENT_EXPIRED`); lưới của `CUS-STD` tự trả X về trống |
| 4 | `CUS-STD` đặt X | Booking mới `PENDING`; dọn: `CUS-STD` hủy đơn này (Mục 4.6) |
| 5 | Kiểm DB, K-SC6 | Tại mọi thời điểm chỉ một đơn còn hiệu lực giữ X; 0 vi phạm |

**Minh chứng:** video hai trình duyệt cạnh nhau (bước 1–4).

**Tiêu chí đạt:** bước 2 bị chặn; bước 4 thành công; lưới cập nhật realtime ở bước 1 và 3; K-SC6 đạt.

**Liên quan:** KPI SC6 · BE-UT-08, BE-IT-20 · FE-09 · use case: UC-BOOKING-01 · câu hỏi mở: không.

---

### E2E-18 — Thanh toán hỏng rồi thanh toán lại

**Mục tiêu:** sau một giao dịch hỏng, khách trả lại bằng link mới; hạn giữ chỗ hiện đúng theo P6-02; link cũ không tạo thêm khoản thu.

**Điều kiện trước:** `CUS-STD` vừa đặt một đơn `PENDING`.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Bấm "Thanh toán cọc ngay"; gửi kết quả hủy giao dịch giả (`vnp_ResponseCode = 24`, Mục 4.6) | Trang kết quả mã 24 "Bạn đã hủy giao dịch"; đơn vẫn `PENDING` (P6-03); hạn giữ chỗ rút về `min(hạn, now + 5')`, đồng hồ hiện đúng hạn mới |
| 2 | Bấm "Thanh toán lại" | API: `POST /api/me/bookings/{id}/retry-payment` → URL mới (`vnp_TxnRef` khác lần 1); hạn = `min(hạn tuyệt đối, max(hạn, now + 10'))` |
| 3 | Thanh toán giả thành công cho link lần 2 | Booking `PAID_ONLINE`; đúng một Payment `SUCCESS`, Payment lần 1 `FAILED` |
| 4 | Kiểm link lần 1 | `vnp_ExpireDate` của link lần 1 ≤ hạn giữ chỗ lúc cấp link − 2 phút (P6-27), nên VNPay thật không nhận trả bằng link này sau khi đơn hết hạn; không gửi IPN cho link lần 1 (ca tiền về muộn kiểm ở E2E-19) |
| 5 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh trang kết quả bước 1 và 3; hai `vnp_TxnRef`.

**Tiêu chí đạt:** hai `vnp_TxnRef` khác nhau; một khoản thu; hạn giữ chỗ đúng ở bước 1 và 2; hạn link lần 1 đúng; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-02, P6-03, P6-27 · BE-UT-08, BE-UT-13, BE-IT-21, BE-IT-28 · FE-11 · use case: UC-PAYMENT-01 · câu hỏi mở: không.

---

### E2E-19 — Tiền về muộn sau khi đơn đã hủy và đã hoàn

**Mục tiêu:** khoản tiền về sau khi đơn đã hoàn xong chỉ tạo một khoản hoàn mới; nhân viên không đưa thừa tiền.

**Điều kiện trước:** `CUS-STD` có đơn đã trả cọc bằng link thứ hai, link thứ nhất chưa trả (như T1, handoff FE Mục 4.4).

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` hủy đơn, xác nhận hoàn | Đơn `CANCELLED_REFUNDED`, đã hoàn A |
| 2 | Gửi IPN thành công giả cho link thứ nhất (tiền về muộn, ngoại lệ có chủ đích của Mục 4.6) | P6-07: Payment `SUCCESS` + Refund mới; đơn quay lại `CANCELLED_PENDING_REFUND`; số chờ hoàn = khoản mới B (không phải A + B) |
| 3 | `STAFF-A1` mở "Chờ hoàn tiền" | "Cần hoàn" = B, dòng "Đã hoàn trước đó" = A; hộp xác nhận ghi B |
| 4 | Xác nhận hoàn | `CANCELLED_REFUNDED`; khách thấy tổng đã hoàn A + B |
| 5 | Kiểm K-SC6 (gồm luật sổ cái P6-68) | 0 vi phạm; tổng Refund = tổng Payment `SUCCESS` |

**Minh chứng:** ảnh hàng chờ hoàn ở bước 3.

**Tiêu chí đạt:** bước 2 và 3 đúng B; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-07, P6-68 · F1 (handoff FE) · BE-UT-15, BE-IT-22, BE-IT-29 · FE-09 · use case: UC-BOOKING-04 · câu hỏi mở: không.

---

### E2E-20 — Khách không đến

**Mục tiêu:** đơn đã cọc mà khách không check-in bị đánh `NO_SHOW`, giữ cọc, outcome báo về TADSS và lịch sử này đổi quyết định lần sau.

**Điều kiện trước:** `CUS-NOSHOW` có đúng 1 booking `NO_SHOW` đã kết thúc (`NoShowReviewThreshold − 1`, dựng bằng SQL); một đơn `PAID_ONLINE` của khách này đặt **hôm nay** ở slot bắt đầu tại mốc 30 phút kế tiếp, dài 30 phút; `STAFF-A1`, `MGR-A1` đăng nhập. Kịch bản thuộc nhóm D vì phải chờ thật khoảng 1 giờ (không dời giờ chơi bằng SQL).

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Không check-in; chờ giờ bắt đầu + 15 phút + tối đa một chu kỳ job (5 phút) | Booking `NO_SHOW`; không có Refund; sự kiện `BookingNoShow` |
| 2 | Khách và nhân viên mở chi tiết | Cùng trạng thái "Không đến"; tiền cọc không hoàn |
| 3 | Chờ qua giờ kết thúc chơi của đơn (lần không đến chỉ được tính vào lịch sử khi giờ chơi đã kết thúc, Mục 2.3) | K-OUT(`NO_SHOW`) sau tối đa 2 chu kỳ job outcome |
| 4 | `CUS-NOSHOW` đặt một slot thỏa điều kiện A (giá dưới ngưỡng, giờ bắt đầu ≥ T0 + 150 phút) | TADSS trả `NEED_APPROVAL`, `reason_code = NO_SHOW_HISTORY_REVIEW` (đủ ngưỡng 2) thay vì `APPROVED`; dọn: `MGR-A1` từ chối |
| 5 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** kết quả K-OUT; quyết định ở bước 4.

**Tiêu chí đạt:** `NO_SHOW` đúng, cọc giữ lại, outcome ghi nhận, quyết định sau đổi theo lịch sử; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-26 · BE-UT-09, BE-IT-09 · FE-09 · câu hỏi mở: không.

---

### E2E-21 — Khách bị từ chối đặt online vẫn được đặt tại quầy

**Mục tiêu:** bổ sung E2E-14: khách bị từ chối online thấy câu rõ ràng và vẫn được nhân viên đặt tại quầy (đơn tại quầy không qua TADSS).

**Điều kiện trước:** `CUS-EXPIRY` thỏa điều kiện R; `STAFF-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-EXPIRY` đặt online | Như E2E-14 bước 1: 400 `BOOKING_REJECTED`, không có nút thanh toán, không tạo đơn treo |
| 2 | `STAFF-A1` đặt tại quầy cho `CUS-EXPIRY` cùng slot | `POST /api/bookings/walk-in` thành công, booking `CONFIRMED`; K-NODEC |
| 3 | `CUS-EXPIRY` mở Lịch sử | Thấy đơn tại quầy |
| 4 | Kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh bước 1 và 3.

**Tiêu chí đạt:** bước 1 bị từ chối với câu rõ ràng; bước 2 thành công; K-SC6 đạt.

**Liên quan:** KPI SC6 · E2E-13, E2E-14 · BE-IT-16, BE-IT-17 · FE-09 · use case: UC-BOOKING-02 · câu hỏi mở: không.

---

### E2E-22 — Đặt tại quầy cho khách thành viên, có khuyến mãi, trả sau

**Mục tiêu:** giá tại quầy (giảm hạng + khuyến mãi) khớp BE; thu đủ khi check-out; khách thấy đơn của mình.

**Điều kiện trước:** `CUS-SLV`, `PROMO-PCT`; `STAFF-A1` ở màn đặt tại quầy; slot **hôm nay** bắt đầu ở mốc 30 phút kế tiếp để check-in được ở bước 3.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` chọn khách `CUS-SLV`, chọn sân, chọn `PROMO-PCT`, trả sau | UI: giảm hạng, khuyến mãi, tổng như cách tính ở E2E-15 bước 1 |
| 2 | Tạo đơn | `POST /api/bookings/walk-in` → `finalTotal` = tổng ở bước 1; `CONFIRMED`, hóa đơn chưa thu |
| 3 | Check-in, check-out | Số cần thu = `finalTotal`; hóa đơn `PAID`, booking `COMPLETED` |
| 4 | `CUS-SLV` mở Lịch sử | Thấy đơn, cùng tổng tiền |
| 5 | Kiểm K-NODEC, K-SC6 | Không có quyết định TADSS; 0 vi phạm |

**Minh chứng:** ảnh màn đặt tại quầy (bước 1) và hộp check-out (bước 3).

**Tiêu chí đạt:** tổng ở UI = BE = số thu; khách thấy đơn; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-62 · E2E-13 · BE-IT-10, BE-IT-16 · FE-09 · use case: UC-BOOKING-02 · câu hỏi mở: không.

---

### E2E-23 — Mức cọc lẻ do Quản lý duyệt, trả rồi hủy

**Mục tiêu:** mức cọc có phần lẻ (ví dụ 7,15 %) hiện và làm tròn giống nhau ở mọi màn và ở tiền hoàn.

**Điều kiện trước:** một đơn chờ duyệt của `CUS-SLV` (điều kiện N1 hoặc N3), F đã biết.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `MGR-A1` duyệt 7,15 % | Hộp duyệt hiện cọc `round(F × 0.0715)`; API gửi `depositRate = 0.0715` |
| 2 | `CUS-SLV` mở trang kết quả và chi tiết | "Tiền cọc (7.15%)", cùng số tiền; không hiện "7%" |
| 3 | Thanh toán giả thành công (Mục 4.6), rồi hủy khi còn hơn 24 giờ (hoàn 100 %) hoặc 2–24 giờ (hoàn 50 %) | "Bạn được hoàn" = `round(D × P %)` với P theo mốc |
| 4 | `STAFF-A1` mở "Chờ hoàn tiền" | "Cần hoàn" = số ở bước 3; nhãn cọc "7.15%" ở chi tiết nhân viên |
| 5 | Kiểm K-OVR(1), K-SC6 | Override `deposit_rate = 0.0715`; 0 vi phạm |

**Minh chứng:** ảnh hộp duyệt, trang kết quả, hộp hủy, hàng chờ hoàn.

**Tiêu chí đạt:** một số cọc và một số hoàn duy nhất ở mọi màn và DB; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-62 · T14 (handoff FE Mục 4.4) · BE-UT-10, BE-IT-06, BE-IT-07 · FE-05, FE-09 · use case: UC-BOOKING-03 · câu hỏi mở: không.

---

### E2E-24 — Giờ biên khi đặt sân

**Mục tiêu:** giá chia đúng theo khung giờ; các ca giờ không hợp lệ bị chặn với câu của BE; "ngày mai" tính theo giờ VN.

**Điều kiện trước:** bảng giá `CN-A` có ranh giới thấp điểm / cao điểm trong ngày; `CUS-STD` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Chọn lượt vắt qua ranh giới thấp điểm / cao điểm | Tiền sân = tổng từng phần theo giá từng khung (`POST /api/prices/calculate`), FE hiện đúng số BE |
| 2 | Slot điều kiện N1 hoặc N3, bắt đầu quá gần để kịp duyệt (Mục 2.3) | `APPROVED` cọc 100 % (`APPROVAL_WINDOW_UNAVAILABLE`), không vào hàng chờ; cùng loại slot đủ xa ⇒ `NEED_APPROVAL` |
| 3 | Gửi thẳng API lượt 20 phút và lượt 12 giờ 30 phút | 400 theo P6-61 (bước 30 phút, tối đa 12 giờ) |
| 4 | Lúc 23:50 giờ VN, trình duyệt ở múi giờ khác (ví dụ UTC−5), chọn "ngày mai" | Ngày gửi lên là ngày mai theo giờ VN (P6-22, T-7, T-8) |
| 5 | Dọn: hủy các đơn chưa trả của bước 1, 2 (Mục 4.6), từ chối đơn chờ duyệt; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh bước 1, 2, 4; phản hồi API bước 3.

**Tiêu chí đạt:** bước 1 đúng giá; bước 2 đúng nhánh; bước 3 bị chặn; bước 4 đúng ngày; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-22, P6-61 · BE-UT-12, BE-IT-02, BE-IT-12 · FE-12 · câu hỏi mở: không.

---

### E2E-25 — Một ca làm của chi nhánh

**Mục tiêu:** sau một chuỗi thao tác trộn trong một ca, bảng tóm tắt của nhân viên và badge chờ duyệt của Quản lý khớp đúng dữ liệu.

**Cách BE tính bảng tóm tắt** (`GET /api/bookings/dashboard-summary`, `BookingRepository`): đếm đơn theo **ngày chơi = hôm nay** (không theo ngày tạo); doanh thu hôm nay = tổng `finalTotal` của hóa đơn `PAID` thuộc đơn chơi hôm nay và không bị hủy; "Chờ hoàn tiền" = số khoản hoàn `PENDING` của chi nhánh (mọi ngày).

**Điều kiện trước:** mọi đơn của kịch bản đặt **ngày chơi hôm nay** ở `CN-A`; ghi lại `GET /api/bookings/dashboard-summary?branchId=CN-A` lúc bắt đầu (S0); `STAFF-A1`, `MGR-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | Trong một phiên: 2 đơn online `APPROVED` đã trả, 1 đơn chờ duyệt, 1 đơn tại quầy, 1 đơn khách hủy có hoàn (của `CUS-REFUND`, vì hủy hoàn 50 % là hủy muộn trong lịch sử khách), 1 đơn hoàn tất qua check-out | Mỗi thao tác thành công như các kịch bản tương ứng |
| 2 | `STAFF-A1` xem bảng tóm tắt và các tab lọc | Số đơn theo trạng thái = S0 + các đơn vừa tạo theo trạng thái cuối; "Chờ hoàn tiền" = S0 + 1 |
| 3 | `MGR-A1` xem menu | Badge "Duyệt cọc" = số đơn đang chờ duyệt (F10), tự giảm sau khi duyệt |
| 4 | So doanh thu trên bảng | Doanh thu = S0 + `finalTotal` của đơn hoàn tất qua check-out (đơn duy nhất có hóa đơn `PAID`) |
| 5 | Dọn: hủy các đơn còn mở (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh bảng tóm tắt trước (S0) và sau; ảnh badge.

**Tiêu chí đạt:** mọi số đếm, badge và doanh thu khớp DB; K-SC6 đạt.

**Liên quan:** KPI SC6 · F10 (handoff FE) · BE-IT-20 · FE-08, FE-10 · câu hỏi mở: không.

---

### Nhóm R — chiến lược cọc theo rủi ro (E2E-26…E2E-38)

Thêm 11/12/2026 cho Epic 6D-C (P6-84, P6-87; nội dung tóm tắt từng ca ở [plan 6D-C](../../spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md) Mục 6.2 dòng "E2E nhóm R", R1…R13 ứng với E2E-26…E2E-38 theo thứ tự). Viết bằng Playwright 17/12 (task T19) ở `smashcourt-fe/e2e/specs/risk.spec.ts`; số kỳ vọng tính bằng `e2e/helpers/risk.ts` (mức cọc, `riskAssessment`, câu giải thích viết lại độc lập theo quy tắc của BE, unit test lấy đúng các ca của bộ test BE).

- **Cấu hình TADSS:** giai đoạn **PRIMARY** của [RUNBOOK mục 2.7](../guides/RUNBOOK.md#27-đổi-giai-đoạn-chiến-lược-cọc-shadow--primary): khách có lần không đến hoặc hủy muộn (`HasAdverseHistory`) đi `RiskAdjustedDecisionStrategy` 1.0.0, khách còn lại đi `DefaultDecisionStrategy`; từ P6-95 cả ba strategy chạy trên mọi đơn: hai strategy không phải strategy chính chạy shadow (Default và MockAlternative khi `RiskAdjusted` là chính, `RiskAdjusted` và MockAlternative khi Default là chính), nên mỗi đơn có một dòng `PRIMARY` và hai dòng `SHADOW` cùng `correlation_id`. Bảng `smashcourt-v1`, tham số của `appsettings.json` (bộ S01, P6-93). Kịch bản nhận biến giai đoạn (`shadow` / `primary`): chạy thử dưới giai đoạn shadow thì mọi kỳ vọng mức cọc là của Default (chỉ kiểm dữ liệu dựng, đường đi, thanh toán).
- **Khách:** chân dung của plan 6D-C Mục 6.1 (Mục 3.1: `CUS-P*`, `CUS-R*`; `CUS-STD` là khách sạch P0; `CUS-REVIEW` có hai lần không đến như P8). Khách chỉ đọc dọn đơn bằng quyền nhân viên (Mục 4.6).
- **Số kỳ vọng** tính độc lập bằng helper TypeScript `expectedDepositRate` (T16, sửa 15/12 sau review cuối) từ bảng đóng băng, cho đúng thời gian đặt trước, hạng và giờ chơi của slot, **kể cả suy giảm theo thời gian**: BE luôn gửi sự kiện có ngày cho khách có lịch sử, nên `k` là tổng trọng số `0,5^(tuổi / 180 ngày)` của các sự kiện thiệt hại, tuổi = lúc đặt trừ lúc xảy ra (tối đa 20 sự kiện gần nhất; thiệt hại ngoài danh sách lấy trọng số của sự kiện cũ nhất trong danh sách; `n` không suy giảm). Helper hiện thực trọng số bằng BigInt, khớp từng chữ số với `RiskEventWeightVectors.json` và các ca `time-*` của `RiskAdjustedVectors.json`; kịch bản truyền vào ngày đặt thật (`requestedAt`) và danh sách sự kiện của đơn seed (`historyEvents`). Số phần trăm trong bảng dưới là của file vector **không có sự kiện** (P0…P10, không suy giảm), chỉ để người đọc hình dung: số kỳ vọng thật của lượt chạy thấp hơn một chút tùy tuổi sự kiện lúc đặt (ví dụ không đến cách 3 ngày: 79,48 % thay vì 79,86 %, ca `time-no-show-3d`); Playwright không viết tay số.
- **Ngày giờ chơi:** kịch bản kỳ vọng mức cao điểm đặt slot ngày thường 17:00–21:00 (thứ Bảy, Chủ nhật cả ngày là cao điểm nên không dùng được cho ca cần giờ thấp điểm).

Hai kiểm tra đặt tên thêm cho nhóm R (bổ sung Mục 4.3):

| Mã | Kiểm tra |
| :--- | :--- |
| **K-RISK(r)** | K-DEC với `strategy_name = RiskAdjustedDecisionStrategy`, `reason_code = RISK_ADJUSTED_DEPOSIT`, `deposit_rate = r`, `deposit_amount = round(F × r)`; `reasons` có id và SHA-256 bảng; `riskAssessment` khớp số kỳ vọng (mức nền, số lần thiệt hại, số đơn đã kết thúc, ngày thiệt hại gần nhất, số lần còn lại); request đã lưu có đúng bộ đếm và danh sách sự kiện có ngày của lịch sử kỳ vọng; có đúng hai dòng `role = 'SHADOW'` (Default với mức cọc thấp hơn, đúng mức và mã lý do nền; MockAlternative) cùng `correlation_id`; booking có `deposit_explanation` khác `null`, khớp câu khách thấy |
| **K-BASE(s)** | K-DEC với `strategy_name = s` và `reason_code` của Default (không phải `RISK_ADJUSTED_DEPOSIT`); booking có `deposit_explanation = null`; `riskAssessment = null`; có đúng hai dòng `SHADOW` của hai strategy còn lại cùng `correlation_id` (P6-95), dòng của `RiskAdjusted` (chính hay shadow) trùng quyết định nền |

**Câu giải thích** (P6-88, BE soạn từ `riskAssessment`) có dạng "Cọc 79,86 % (mức thường 50 %) vì bạn có 1 lần không đến hoặc hủy sát giờ, gần nhất ngày dd/MM/yyyy. Đến chơi đầy đủ thêm 4 lần nữa thì cọc về mức thường."; kịch bản kiểm phần trăm, mức thường, số lần thiệt hại, ngày (giờ Việt Nam) và số lần còn lại theo `riskAssessment` của quyết định ([DEPOSIT_APPROVAL_API](../../../SmashCourt-BE/docs/api/DEPOSIT_APPROVAL_API.md), trường `depositExplanation`).

---

### E2E-26 — Khách sạch đi Default (R1)

**Mục tiêu:** khách không có thiệt hại không bị đổi gì: cọc như Default, giảm giờ thấp điểm vẫn còn, không có câu giải thích.

**Điều kiện trước:** `CUS-STD` (P0, lịch sử sạch); hai slot ở `CN-A`: một giờ cao điểm, một giờ thấp điểm ngày thường.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-STD` đặt slot giờ cao điểm | `APPROVED` 50 %; K-BASE(`DefaultDecisionStrategy`); trang kết quả không có câu giải thích |
| 2 | `CUS-STD` đặt slot giờ thấp điểm | `APPROVED` 30 %, `reason_code = OFF_PEAK_DEPOSIT`; K-BASE(`DefaultDecisionStrategy`) |
| 3 | Dọn (Mục 4.6); kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh trang kết quả hai đơn; K-DEC.

**Tiêu chí đạt:** hai đơn đúng mức của Default, không có câu giải thích, hai bản `SHADOW` (`RiskAdjusted` trùng nền, MockAlternative); K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-59, P6-80, P6-81 · UT-18 (P0), IT-17 · câu hỏi mở: không.

---

### E2E-27 — Một lần không đến bị nâng cọc (R2)

**Mục tiêu:** khách có một lần không đến bị nâng đúng mức tính trước và thấy câu giải thích đúng số.

**Điều kiện trước:** `CUS-P1` (P1: n 1, k 1, hạng STANDARD); slot giờ cao điểm ngày thường, F dưới `HighValueThreshold`.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P1` đặt slot | `APPROVED`, tỷ lệ = `expectedDepositRate` (vector P1: 79,86 %); K-RISK(tỷ lệ đó) |
| 2 | `CUS-P1` xem trang kết quả và chi tiết đơn | Tiền cọc `round(F × r)`; câu giải thích: "Cọc 79,86 % (mức thường 50 %)…", 1 lần thiệt hại, ngày của lần không đến, "thêm 4 lần" |
| 3 | `GET /api/me/bookings/{id}` | `depositExplanation` trùng câu ở bước 2 |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh trang kết quả và chi tiết; K-RISK.

**Tiêu chí đạt:** mức cọc, tiền cọc và câu giải thích khớp kỳ vọng tính trước ở cả UI, API, DB, TADSS; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-80, P6-85, P6-88 · UT-18 (P1), IT-17, BE (T27) · use case: UC-BOOKING-01 · câu hỏi mở: không.

---

### E2E-28 — Hay hủy muộn bị nâng cả giờ thấp điểm (R3)

**Mục tiêu:** hủy muộn tính là thiệt hại như không đến; `RiskAdjusted` nâng cả khi Default đã giảm giờ thấp điểm.

**Điều kiện trước:** `CUS-P3` (P3: bốn lần hủy muộn, sáu lần chơi đủ; n 10, k 4); một slot giờ cao điểm, một slot giờ thấp điểm ngày thường.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P3` đặt slot giờ cao điểm | Tỷ lệ = `expectedDepositRate` (vector P3: 71,95 %); K-RISK; câu nêu 4 lần thiệt hại |
| 2 | `CUS-P3` đặt slot giờ thấp điểm | Cùng 71,95 % (nền Default lúc này là 30 % vì Default không xét hủy muộn); K-RISK; câu ghi mức thường 30 % và số lần còn lại lớn hơn bước 1 (vector P3 thấp điểm: 21 lần, cao điểm: 7 lần) |
| 3 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh câu giải thích hai đơn; K-RISK.

**Tiêu chí đạt:** hai đơn cùng mức nâng, câu khác đúng ở mức thường và số lần còn lại; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-80, P6-85 · UT-18 (P3) · câu hỏi mở: không.

---

### E2E-29 — Chỉ hủy đúng hạn không bị nâng (R4)

**Mục tiêu:** hủy sớm được hoàn đủ không phải thiệt hại: khách không vào `RiskAdjusted`.

**Điều kiện trước:** `CUS-P6` (P6: ba lần hủy sớm hoàn 100 %, hai lần chơi đủ; n 5, k 0); slot giờ cao điểm.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P6` đặt slot | `APPROVED` 50 %; K-BASE(`DefaultDecisionStrategy`); không có câu giải thích |
| 2 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** K-DEC; ảnh trang kết quả.

**Tiêu chí đạt:** quyết định của Default, không câu giải thích; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-80, P6-81 · UT-18 (P6), UT-20 (định tuyến) · câu hỏi mở: không.

---

### E2E-30 — Hai lần không đến vẫn chờ duyệt (R5)

**Mục tiêu:** khi nền đã `NEED_APPROVAL`, `RiskAdjusted` giữ nguyên; Quản lý duyệt mức nào khách trả đúng mức đó.

**Điều kiện trước:** `CUS-REVIEW` (hai lần không đến như P8; điều kiện N2); slot giờ cao điểm, giờ bắt đầu ≥ T0 + 150 phút; `MGR-A1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-REVIEW` đặt slot | `NEED_APPROVAL`, `reason_code = NO_SHOW_HISTORY_REVIEW`; K-DEC với `strategy_name = RiskAdjustedDecisionStrategy` (được định tuyến vì có thiệt hại) nhưng giữ quyết định nền; không có `riskAssessment`, không có câu giải thích |
| 2 | `MGR-A1` duyệt 60 % | K-OVR(1) `deposit_rate = 0.6`; booking chờ thanh toán `round(F × 0.6)` |
| 3 | Thanh toán giả thành công (Mục 4.6) | Số tiền trên VNPay = `round(F × 0.6)`; booking đã cọc |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh hộp duyệt và trang kết quả; K-DEC, K-OVR.

**Tiêu chí đạt:** trạng thái chờ duyệt giữ nguyên, tiền khách trả bằng mức Quản lý duyệt; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-06 (duyệt kèm mức cọc), P6-80 · UT-18 (P8) · E2E-02 · use case: UC-BOOKING-03 · câu hỏi mở: không.

---

### E2E-31 — Bị nâng rồi trả tiền và hủy ở mốc 50 % (R6)

**Mục tiêu:** tiền cọc đã nâng đi trọn luồng thanh toán và hoàn: hoàn đúng 50 % của cọc mới.

**Điều kiện trước:** `CUS-R6` (hình dạng P1); slot giờ cao điểm cách T0 từ 2 tới 24 giờ (mốc hoàn 50 %, Mục 3.2), F đã biết.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-R6` đặt slot | Tỷ lệ = `expectedDepositRate` (P1: 79,86 %); K-RISK; tiền cọc D = `round(F × r)` |
| 2 | Thanh toán giả thành công (Mục 4.6) | Số tiền trên VNPay = D; booking đã cọc |
| 3 | `CUS-R6` hủy | "Bạn được hoàn" = `round(D × 50 %)` |
| 4 | `STAFF-A1` mở "Chờ hoàn tiền", xác nhận hoàn | "Cần hoàn" = số ở bước 3; khoản hoàn `COMPLETED` |
| 5 | Kiểm K-OUT(`CANCELLED_BY_CUSTOMER`), K-SC6 | Outcome đúng; 0 vi phạm (sổ thu / hoàn khớp, SC6-8…15) |

**Minh chứng:** ảnh trang kết quả, hộp hủy, hàng chờ hoàn; K-RISK; K-SC6.

**Tiêu chí đạt:** một số cọc và một số hoàn duy nhất ở mọi màn và DB; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-62, P6-68 · E2E-16 · BE-IT-22 · use case: UC-BOOKING-03, UC-PAYMENT-01 · câu hỏi mở: không.

---

### E2E-32 — Không đến từ lâu bị nâng ít hơn (R7)

**Mục tiêu:** thiệt hại cũ nặng ít hơn thiệt hại mới (suy giảm theo `HalfLifeDays`, contract v3 có ngày của sự kiện).

**Điều kiện trước:** `CUS-P9` (một lần không đến có ngày chơi cách đây 400 ngày); slot giờ cao điểm cùng loại với E2E-27.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P9` đặt slot | Tỷ lệ = `expectedDepositRate` (suy giảm 400 ngày: khoảng 53,67 %, đúng số theo phút đặt), thấp hơn E2E-27; K-RISK |
| 2 | Xem câu giải thích | Ngày gần nhất là ngày của lần không đến cách đây 400 ngày; số lần còn lại theo `riskAssessment` (vector P9: 1) |
| 3 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh câu giải thích; K-RISK; request đã lưu ở `tadss.decision_executions.request_payload` có `customer.history.events` với sự kiện `NO_SHOW` đúng ngày.

**Tiêu chí đạt:** mức nâng thấp hơn E2E-27 đúng số tính trước; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-86, P6-92 · UT-18 (phần thời gian), CT-05 · câu hỏi mở: không.

---

### E2E-33 — Khách sửa mình (R8)

**Mục tiêu:** chơi đủ thêm một lần làm cọc giảm và số lần còn lại giảm đúng 1.

**Điều kiện trước:** `CUS-P7` (một lần không đến, chưa có lần chơi đủ: P7 với c = 0); hai slot giờ cao điểm.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P7` đặt slot thứ nhất | Tỷ lệ của P7 c = 0 (79,86 %), câu "thêm 4 lần"; K-RISK |
| 2 | Dọn đơn bằng quyền nhân viên; dựng thêm một đơn chơi đủ đã kết thúc bằng `insertPastBooking` (check-in thật cần giờ chơi gần hiện tại) | Lịch sử khách thành n 2, k 1 |
| 3 | `CUS-P7` đặt slot thứ hai | Tỷ lệ của P7 c = 1 (68,46 %), câu "thêm 3 lần"; K-RISK |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh câu giải thích hai đơn; K-RISK hai đơn.

**Tiêu chí đạt:** cọc giảm đúng số tính trước, "thêm Z lần" giảm đúng 1; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-85 · UT-18 (chuỗi P7), UT-20 (đơn điệu giảm theo số lần chơi đủ) · câu hỏi mở: không.

---

### E2E-34 — Khách GOLD bị nâng (R9)

**Mục tiêu:** nền là mức của hạng GOLD (30 %, không có giảm giờ thấp điểm), `RiskAdjusted` nâng từ nền đó.

**Điều kiện trước:** `CUS-P5` (hạng thứ ba, một lần không đến, năm lần chơi đủ; n 6, k 1); slot giờ thấp điểm ngày thường.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-P5` đặt slot | Tỷ lệ = `expectedDepositRate` (vector P5: 43,56 %), câu ghi mức thường 30 %; K-RISK; không có `OFF_PEAK_DEPOSIT` ở nền |
| 2 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh câu giải thích; K-RISK.

**Tiêu chí đạt:** đúng mức nâng trên nền GOLD; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-59, P6-80 · UT-18 (P5) · câu hỏi mở: không.

---

### E2E-35 — Đặt tại quầy cho khách có thiệt hại (R10)

**Mục tiêu:** đơn tại quầy không qua TADSS dù khách có lịch sử xấu; không có câu giải thích.

**Điều kiện trước:** `CUS-P1`; `STAFF-A1` ở màn đặt tại quầy.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` đặt tại quầy cho `CUS-P1` | `POST /api/bookings/walk-in` thành công; K-NODEC; `deposit_explanation = null` |
| 2 | `CUS-P1` mở Lịch sử | Thấy đơn, không có câu giải thích |
| 3 | Dọn; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh màn đặt tại quầy và chi tiết đơn của khách.

**Tiêu chí đạt:** không có quyết định TADSS, không có câu giải thích; K-SC6 đạt.

**Liên quan:** KPI SC6 · E2E-13 · BE-IT-16, BE (T27) · use case: UC-BOOKING-02 · câu hỏi mở: không.

---

### E2E-36 — Bị nâng rồi không trả tiền (R11)

**Mục tiêu:** hết hạn thanh toán không phải thiệt hại: slot được nhả, đơn kế tiếp cùng mức.

**Điều kiện trước:** `CUS-R11` (hình dạng P1); hai slot giờ cao điểm. Kịch bản chờ hết hạn thanh toán thật (10 phút, Mục 2.3) nên xếp cuối lượt.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-R11` đặt slot thứ nhất, không thanh toán | Tỷ lệ = `expectedDepositRate` (P1: 79,86 %); K-RISK |
| 2 | Chờ hạn thanh toán + một chu kỳ job | Booking hủy lý do hết hạn thanh toán; slot trống lại trên lưới giờ |
| 3 | `CUS-R11` đặt slot thứ hai | Cùng tỷ lệ như bước 1 (hết hạn thanh toán không tăng `n` hay `k`); K-RISK |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** K-RISK hai đơn; trạng thái đơn thứ nhất sau hạn.

**Tiêu chí đạt:** đơn kế tiếp cùng mức; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-80 · E2E-17 · câu hỏi mở: không.

---

### E2E-37 — Bị nâng rồi hủy sớm (R12)

**Mục tiêu:** hủy sớm được hoàn đủ không thành hủy muộn; vì `Cancelled` thuộc bộ đếm đơn đã kết thúc (tăng `n`, không tăng `k`), đơn kế tiếp giảm như khách có thêm một lượt.

**Điều kiện trước:** `CUS-R12` (hình dạng P1); slot thứ nhất cách T0 hơn 24 giờ (mốc hoàn 100 %), slot thứ hai giờ cao điểm.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `CUS-R12` đặt slot thứ nhất | Tỷ lệ của P1 (79,86 %); K-RISK |
| 2 | Thanh toán giả thành công; `CUS-R12` hủy; `STAFF-A1` xác nhận hoàn | Hoàn 100 % cọc đã trả |
| 3 | `CUS-R12` đặt slot thứ hai | Tỷ lệ = `expectedDepositRate` với `n` + 1, `k` giữ nguyên, thấp hơn bước 1; K-RISK |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** K-RISK hai đơn; khoản hoàn.

**Tiêu chí đạt:** đơn kế tiếp giảm đúng số tính trước (không tăng như hủy muộn); K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-80 · E2E-16 · câu hỏi mở: không.

---

### E2E-38 — Nhân viên và Quản lý xem đơn bị nâng (R13)

**Mục tiêu:** nhân viên và Quản lý đúng chi nhánh thấy mức cọc và câu giải thích như khách; chi nhánh khác không thấy đơn.

**Điều kiện trước:** một đơn bị nâng của `CUS-P1` ở `CN-A` (tạo mới hoặc đơn của E2E-27 trước khi dọn); `STAFF-A1`, `MGR-A1`, `MGR-B1` đăng nhập.

| # | Tác nhân → thao tác | Kỳ vọng |
| :---: | :--- | :--- |
| 1 | `STAFF-A1` mở chi tiết đơn | Mức cọc, tiền cọc và câu giải thích giống màn của khách |
| 2 | `MGR-A1` mở chi tiết đơn | Như bước 1 |
| 3 | `MGR-B1` tìm đơn (danh sách theo mã, kể cả truyền chi nhánh của đơn; `GET /api/bookings/{id}`, `GET /api/bookings/details/{id}`) | Danh sách không có đơn (BE thay bộ lọc chi nhánh bằng chi nhánh của người gọi); hai API chi tiết trả 403 `FORBIDDEN` |
| 4 | Dọn bằng quyền nhân viên; kiểm K-SC6 | 0 vi phạm |

**Minh chứng:** ảnh chi tiết đơn ở ba màn (khách, nhân viên, Quản lý).

**Tiêu chí đạt:** cùng một câu ở mọi màn được phép xem; chi nhánh khác bị chặn; K-SC6 đạt.

**Liên quan:** KPI SC6 · P6-88 · E2E-08 · BE (T27) · câu hỏi mở: không.

## 6. Ma trận truy vết

Endpoint TADSS là endpoint BE gọi (FE không bao giờ gọi TADSS). Use case theo `docs/use-cases/` của repo SmashCourt-BE.

| E2E | Endpoint BE | Sự kiện SignalR | Endpoint TADSS | BE | FE | Use case |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| E2E-01 | `POST /api/bookings/online`; `GET /api/payments/vnpay/ipn`; `POST /api/payments/vnpay/confirm`; `GET /api/me/bookings/{id}` | `BookingCreated`, `PaymentSuccess` | `POST /api/v3/decisions` | BE-UT-02, BE-UT-07, BE-IT-02, CT-04 | FE-04, FE-09 | UC-BOOKING-01, UC-PAYMENT-01 |
| E2E-02 | `POST /api/bookings/online`; `GET /api/bookings/pending-approval`; `POST /api/bookings/{bookingId}/approve`; `GET /api/me/bookings/{id}`; `POST /api/me/bookings/{id}/retry-payment`; VNPay | `BookingPendingApproval`, `PendingApprovalQueueChanged`, `BookingApprovalResolved`, `PaymentSuccess` | `POST /api/v3/decisions`; `POST /api/v3/decisions/{decisionId}/override` | BE-UT-03, BE-IT-03, BE-IT-05, BE-IT-06, BE-IT-07, BE-IT-18 | FE-04, FE-05, FE-08, FE-10 | UC-BOOKING-01, UC-PAYMENT-01 |
| E2E-03 | `POST /api/bookings/{bookingId}/reject`; `GET /api/me/bookings/{id}`; `GET /api/branches/{branchId}/courts/{courtId}/time-grid`; `POST /api/bookings/online` | `BookingApprovalResolved`, `BookingCancelled`, `PendingApprovalQueueChanged` | `.../override`; `.../outcome` | BE-IT-06, BE-IT-09, BE-IT-18 | FE-06, FE-08, FE-09 | UC-BOOKING-01 |
| E2E-04 | `POST /api/bookings/online`; `POST /api/bookings/{bookingId}/approve` (sau hạn); `GET /api/me/bookings/{id}` | `BookingExpired`, `PendingApprovalQueueChanged` | `POST /api/v3/decisions`; `.../outcome` | BE-UT-05, BE-IT-08, BE-IT-09, BE-IT-12 | FE-06, FE-08 | UC-BOOKING-01 |
| E2E-05 | `POST /api/bookings/online` (nhánh d khi cờ tắt; nhánh b trước `t_off`, nhánh a sau khi bật lại); `POST /api/bookings/{bookingId}/approve` (Q7); VNPay | `BookingCreated`, `PaymentSuccess`, `BookingApprovalResolved` | không gọi `POST /api/v3/decisions` khi cờ tắt (chỉ gọi trước `t_off` và sau khi bật lại); `.../override` cho `bQ` (Q7) | BE-IT-04, BE-IT-19 | FE-04 | UC-BOOKING-01, UC-PAYMENT-01 |
| E2E-06 | `POST /api/bookings/online` (nhánh d) | `BookingCreated` | `POST /api/v3/decisions` (lỗi kết nối) | BE-IT-04 | FE-04 | UC-BOOKING-01 |
| E2E-07 | `POST /api/bookings/{bookingId}/approve` (hai phiên), `/reject` | `BookingApprovalResolved`, `PendingApprovalQueueChanged` | `.../override` | BE-UT-04, BE-IT-13, BE-IT-15 | FE-06 | — |
| E2E-08 | `GET /api/bookings/pending-approval` (không/đúng/sai `branchId`); `POST /api/bookings/{bookingId}/approve` (chi nhánh khác) | `BookingPendingApproval` (chỉ `branch_{branchId}` của mình) | không gọi khi bị chặn | BE-IT-05, BE-IT-11, BE-IT-18 | FE-07, FE-10 | — |
| E2E-09 | `GET /api/bookings/{bookingId}`; `POST /api/bookings/{id}/services`; `POST /api/bookings/{id}/check-in`; `POST /api/bookings/{id}/checkout` | `BookingCheckedIn`, `BookingCheckedOut` | `.../outcome` | BE-UT-07, BE-IT-09, BE-IT-10 | FE-09 | UC-BOOKING-05, UC-BOOKING-06 |
| E2E-10 | `GET /api/bookings/pending-approval` (tải lại khi có sự kiện, khi kết nối lại) | `BookingPendingApproval`, `PendingApprovalQueueChanged` | — | BE-IT-18 | FE-08, FE-10 | — |
| E2E-11 | `POST /api/bookings/{bookingId}/approve` (503 rồi 200) | `BookingApprovalResolved`, `PendingApprovalQueueChanged` (chỉ sau lần thành công) | `.../override` (lỗi kết nối, rồi thành công) | BE-UT-04, BE-IT-14 | FE-06 | — |
| E2E-12 | `POST /api/bookings/{bookingId}/approve` (hai tab) | `BookingApprovalResolved`, `PendingApprovalQueueChanged` (một lần) | `.../override` (đúng một lần) | BE-IT-13 | FE-05, FE-06 | — |
| E2E-14 | `POST /api/bookings/online` (nhánh c: bị từ chối); `GET /api/bookings/pending-approval` | không có `BookingPendingApproval` | `POST /api/v3/decisions` (`REJECTED`); `.../outcome` | BE-IT-02, BE-IT-09 | FE-04 | UC-BOOKING-01 |
| E2E-13 | `POST /api/bookings/walk-in`; `POST /api/bookings/{bookingId}/approve` | `BookingCreated` | không gọi | BE-UT-05, BE-UT-07, BE-IT-16 | FE-09 | UC-BOOKING-02 |
| E2E-15 | `POST /api/prices/calculate`; `GET /api/promotions/applicable`; `POST /api/bookings/online`; VNPay; `POST /api/bookings/{id}/services`, `/check-in`, `/checkout`; `GET /api/loyalty/me` | `PaymentSuccess`, `BookingCheckedIn`, `BookingCheckedOut` | `POST /api/v3/decisions`; `.../outcome` | BE-UT-07, BE-IT-09, BE-IT-10 | FE-09 | UC-BOOKING-01, UC-BOOKING-05, UC-BOOKING-06 |
| E2E-16 | `GET /api/cancel-policies`; `POST /api/me/bookings/{id}/cancel`; `POST /api/bookings/{id}/confirm-refund` | `BookingCancelled` | `.../outcome` | BE-UT-10, BE-UT-15, BE-IT-10 | FE-09 | UC-BOOKING-03 |
| E2E-17 | `POST /api/bookings/online` (hai khách); `GET /api/branches/{branchId}/courts/{courtId}/time-grid` | `BookingCreated`, `BookingExpired` | `POST /api/v3/decisions` | BE-UT-08, BE-IT-20 | FE-09 | UC-BOOKING-01 |
| E2E-18 | VNPay (hủy giao dịch rồi trả); `POST /api/me/bookings/{id}/retry-payment` | `PaymentSuccess` | — | BE-UT-08, BE-UT-13, BE-IT-21, BE-IT-28 | FE-11 | UC-PAYMENT-01 |
| E2E-19 | `POST /api/bookings/{id}/cancel`, `/confirm-refund`; VNPay IPN về muộn | `BookingCancelled` | — | BE-UT-15, BE-IT-22, BE-IT-29 | FE-09 | UC-BOOKING-04 |
| E2E-20 | Job không đến; `GET /api/me/bookings/{id}`; `POST /api/bookings/online` (lần sau) | — | `.../outcome` (`NO_SHOW`); `POST /api/v3/decisions` | BE-UT-09, BE-IT-09 | FE-09 | — |
| E2E-21 | `POST /api/bookings/online` (bị từ chối); `POST /api/bookings/walk-in` | `BookingCreated` | `POST /api/v3/decisions` (`REJECTED`); không gọi cho đơn tại quầy | BE-IT-16, BE-IT-17 | FE-09 | UC-BOOKING-01, UC-BOOKING-02 |
| E2E-22 | `POST /api/bookings/walk-in`; `/check-in`, `/checkout` | `BookingCheckedIn`, `BookingCheckedOut` | không gọi | BE-IT-10, BE-IT-16 | FE-09 | UC-BOOKING-02, UC-BOOKING-05, UC-BOOKING-06 |
| E2E-23 | `POST /api/bookings/{bookingId}/approve` (0.0715); VNPay; `POST /api/me/bookings/{id}/cancel`; `/confirm-refund` | `BookingApprovalResolved`, `PaymentSuccess` | `.../override` | BE-UT-10, BE-IT-06, BE-IT-07 | FE-05, FE-09 | UC-BOOKING-03 |
| E2E-24 | `POST /api/prices/calculate`; `POST /api/bookings/online` (giờ biên, mốc lẻ, quá 12 giờ) | — | `POST /api/v3/decisions` | BE-UT-12, BE-IT-02, BE-IT-12 | FE-12 | UC-BOOKING-01 |
| E2E-25 | `GET /api/bookings/dashboard-summary`; `GET /api/bookings`; `GET /api/bookings/pending-approval` | mọi sự kiện booking của chi nhánh | — | BE-IT-20 | FE-08, FE-10 | — |
| E2E-26 | `POST /api/bookings/online` (giờ cao điểm, giờ thấp điểm) | `BookingCreated` | `POST /api/v3/decisions` (Default; shadow `RiskAdjusted`, MockAlternative) | BE (T27) | FE-04 | UC-BOOKING-01 |
| E2E-27 | `POST /api/bookings/online`; `GET /api/me/bookings/{id}` (`depositExplanation`) | `BookingCreated` | `POST /api/v3/decisions` (`RiskAdjusted`, `riskAssessment`; shadow Default, MockAlternative) | BE (T25), BE (T27) | FE-04, FE-09 | UC-BOOKING-01 |
| E2E-28 | `POST /api/bookings/online` (hai giờ) | `BookingCreated` | `POST /api/v3/decisions` (`RiskAdjusted`) | BE (T25), BE (T27) | FE-04 | UC-BOOKING-01 |
| E2E-29 | `POST /api/bookings/online` | `BookingCreated` | `POST /api/v3/decisions` (Default) | BE (T25) | FE-04 | UC-BOOKING-01 |
| E2E-30 | `POST /api/bookings/online`; `POST /api/bookings/{bookingId}/approve`; VNPay | `BookingPendingApproval`, `BookingApprovalResolved`, `PaymentSuccess` | `POST /api/v3/decisions` (`NEED_APPROVAL` của nền); `.../override` | BE-IT-06, BE-IT-07 | FE-05, FE-06 | UC-BOOKING-01, UC-BOOKING-03 |
| E2E-31 | `POST /api/bookings/online`; VNPay; `POST /api/me/bookings/{id}/cancel`; `/confirm-refund` | `PaymentSuccess`, `BookingCancelled` | `POST /api/v3/decisions` (`RiskAdjusted`); `.../outcome` | BE-UT-10, BE-UT-15, BE-IT-22 | FE-09 | UC-BOOKING-03, UC-PAYMENT-01 |
| E2E-32 | `POST /api/bookings/online` | `BookingCreated` | `POST /api/v3/decisions` (`customer.history.events` có ngày) | BE (T25), BE (T27) | FE-04 | UC-BOOKING-01 |
| E2E-33 | `POST /api/bookings/online` (hai lần); hủy bằng quyền nhân viên | `BookingCreated`, `BookingCancelled` | `POST /api/v3/decisions` (hai lần, `RiskAdjusted`) | BE (T25), BE (T27) | FE-04 | UC-BOOKING-01 |
| E2E-34 | `POST /api/bookings/online` | `BookingCreated` | `POST /api/v3/decisions` (`RiskAdjusted`, nền GOLD) | BE (T27) | FE-04 | UC-BOOKING-01 |
| E2E-35 | `POST /api/bookings/walk-in`; `GET /api/me/bookings/{id}` | `BookingCreated` | không gọi | BE-IT-16, BE (T27) | FE-09 | UC-BOOKING-02 |
| E2E-36 | `POST /api/bookings/online` (hai lần); job hết hạn thanh toán; `GET /api/branches/{branchId}/courts/{courtId}/time-grid` | `BookingCreated`, `BookingExpired` | `POST /api/v3/decisions` (hai lần); `.../outcome` | BE-UT-08, BE (T25) | FE-09 | UC-BOOKING-01 |
| E2E-37 | `POST /api/bookings/online` (hai lần); VNPay; `POST /api/me/bookings/{id}/cancel`; `/confirm-refund` | `PaymentSuccess`, `BookingCancelled` | `POST /api/v3/decisions` (hai lần); `.../outcome` | BE (T25), BE-IT-10 | FE-09 | UC-BOOKING-01, UC-BOOKING-03 |
| E2E-38 | `GET /api/bookings/{bookingId}`; `GET /api/bookings` (hai chi nhánh) | — | — | BE (T27), BE-IT-11 | FE-09 | — |

KPI: mọi dòng liên quan SC6; E2E-05 thêm SC5 (minh họa, số đo ở FI-13). Bảng truy vết E2E ↔ endpoint ↔ sự kiện ở phía hợp đồng BE ↔ FE: DEPOSIT_APPROVAL_API Mục 8.

---

## 7. Hành vi không tách thành E2E riêng

| Hành vi | Vì sao không thành E2E | Được kiểm ở |
| :--- | :--- | :--- |
| Fallback của runtime (`APPROVED` 100 %, `fallbackUsed = true`) và `APPROVAL_WINDOW_UNAVAILABLE` | Giao diện giống E2E-01 với `depositRate = 1`, `depositSource = TADSS`; tiêm lỗi strategy chỉ có ở môi trường `Testing` | FI-02…FI-04, UT-10 (TADSS); BE-IT-02 |
| TADSS chậm hơn `TimeoutMs`, đứt mạng BE ↔ TADSS | Kịch bản tiêm lỗi mạng của SV1 trên E-STAGING | FI-12, FI-14; BE-IT-04 |
| Thử lại sau 503 khi TADSS thực ra đã ghi override | Cần chặn đúng lúc sau khi TADSS ghi, khó tạo ổn định trên E-STAGING | BE-IT-13 |
| Khách hủy khi đang chờ duyệt hoặc chưa thanh toán | Đã chốt (Q8, P6-09); thao tác ngắn, không cần TADSS | BE-IT-23, FE-09 |
| Thanh toán thất bại, ân hạn 5 phút, hạn giữ chỗ tuyệt đối (P6-02, P6-03) | Thẻ lỗi kiểm ở biến thể của E2E-01; chờ hết ân hạn và bấm thanh toán lại liên tục tốn thời gian, kiểm ở mức BE | E2E-01 (biến thể), BE-UT-08, BE-IT-21, FE-11 |
| Cọc 0 % và cọc dưới mức tối thiểu (Q4, P6-06) | Đã chốt; không qua VNPay nên không có gì thêm để quan sát ở UI ngoài trang kết quả | BE-IT-07, BE-IT-24, FE-05, FE-11 |
| Tiền về sau khi đơn đã hủy (P6-07), với VNPay thật | Từ P6-70 kiểm bằng IPN giả ở E2E-19; với VNPay thật: trước P6-27 tái hiện được bằng tay (mở trang VNPay, chờ Job-01 hủy rồi trả trong khoảng 15 phút trang còn sống; đã làm 28/10, spec 10.1 bước 2) nhưng tốn khoảng 12 phút mỗi lần; từ 6A-6 link có hạn nên ca này chỉ còn xảy ra khi IPN về muộn hơn khoảng đệm | BE-IT-22 |

---

## 8. Việc chốt khi hiện thực (Phase 6–7)

| Việc | Khi nào | Ai |
| :--- | :--- | :--- |
| Quy ước selector (ví dụ thuộc tính `data-testid`) và cấu trúc thư mục test Playwright | T5.25, T6.15 | SV2 |
| Câu SQL chỉ đọc của K-DEC, K-NODEC, K-OVR, K-OUT, K-SC6 (theo tên cột chốt ở T6.1) | T6.10, T7.3 | SV1 |
| ~~Cách đổi `EnableTadssDecision` lúc chạy~~ | Đã có: `deploy/tadss-flag.sh` (P6-56) | SV1 |
| ~~Chọn điều kiện N1/N2/N3 và ghi vào ghi chú dựng lại~~ | Đã chốt 03/12 (P6-72): N2 cho `CUS-REVIEW`, N1 cho E2E-23, E2E-24 (Mục 3.3) | SV1 |
| ~~Chu kỳ job outcome và ánh xạ trạng thái → outcome~~ | Đã chốt 27/10 (spec Phase 6 Mục 4.4.1, 7.11, P6-26) | SV1 |
| Lưới khung giờ của `CN-A` để lên lịch E2E-04 (hết hạn sau 3–10 phút) và các kịch bản chơi hôm nay (Mục 3.2) | Khi code F17 | SV1 |
| ~~Cách giả lập SignalR và trang VNPay trên MSW~~ | Bỏ (P6-69); thanh toán giả theo Mục 4.6 | SV2 |
| ~~Chỉ báo trạng thái kết nối SignalR trên UI~~; cách làm đứt kết nối ở E2E-10 bước 4 | Chỉ báo đã có trong ngăn Thông báo; cách làm đứt chốt khi code F17 | SV2 |
| Cập nhật tài liệu này theo kết luận Q1–Q11 của SV2 | T5.29 | SV2, SV1 |
| Hiệu năng E-STAGING không đạt vì nghẽn `LWLock: LockManager` ⇒ xét bật auto-prepare của BE (P6-54, mặc định tắt): chỉ sau khi đạt đủ 5 bước kiểm (kết nối không qua pooler hoặc `No Reset On Close`, bộ test BE với `SMASHCOURT_TEST_DB_MAX_AUTO_PREPARE=50`, E2E-01…14 + K-SC6, LT-04 trước/sau, khởi động lại BE sau mỗi script schema) ở [plan 6C Mục 10.1](../../spec/PHASE6_PLAN_6C_DEVOPS_OBSERVABILITY_PERF.md#101-phương-án-dự-phòng-bật-auto-prepare-p6-54-cho-môi-trường-chạy-e2e-phase-7) | T7.2–T7.4 (khi cần) | SV1 |
