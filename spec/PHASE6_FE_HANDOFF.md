# PHASE 6 — HƯỚNG DẪN CHO NGƯỜI LÀM FE (EPIC 6B)

| | |
| :--- | :--- |
| **Dành cho** | Người làm `smashcourt-fe` ở Epic 6B (Phase 6, W09–W12, 02/11 – 29/11/2026) |
| **Trạng thái (30/11)** | BE xong và đang chạy trên bản deploy (`023699a`; hợp đồng API không đổi từ 31/10, trừ P6-61, P6-62 và một trường hợp 409 mới của `retry-payment` ở P6-68, Mục 7). FE `develop` `c391291` (29/11): soát lại toàn bộ luồng đặt sân / thanh toán / hóa đơn / duyệt cọc ngày 30/11 ⇒ **19 việc F1…F19 ở Mục 4** (gộp phần còn lại của V1…V14 và lỗi mới tìm thấy). `tsc` đạt, lint 0 lỗi (140 cảnh báo), unit test 184/184 |
| **Hạn** | Gate M6 (29/11) chưa đạt: còn F16, F17 (MSW, Playwright trên mock). Phase 7 (30/11 – 06/12) ghép FE ↔ BE ↔ TADSS thật, **feature freeze 06/12**: sau mốc này chỉ sửa lỗi. Làm Mục 4 từ 01/12 |
| **Chia việc** | Từ 23/11 toàn bộ việc ở Mục 4 do người làm FE làm, cả logic lẫn giao diện. Người giữ BE trả lời câu hỏi hợp đồng và review |
| **Vai trò file** | Điểm vào duy nhất cho FE: việc còn lại (Mục 4), đã xong (Mục 5), cách chạy, hợp đồng đọc từ mã BE (Mục 7), bẫy (Mục 8). Chi tiết hành vi từng màn ở spec Phase 6 Mục 8; lệch nhau thì theo mã BE và báo để sửa file này |

---

## 1. Bắt đầu nhanh

1. Đọc Mục 3 (nghiệp vụ, 5 dòng) và Mục 8 (bẫy).
2. Làm Mục 4 theo thứ tự trong bảng. Mỗi việc có file, hiện trạng, cách làm và điều kiện "xong".
3. Trước mỗi lần push chạy đủ bốn lệnh ở Mục 4.3; CI chạy đúng các lệnh đó.
4. Không chắc một trường, mã lỗi hay công thức thì tra Mục 7 (đọc từ mã C#), đừng đoán theo một lần gọi API.

## 2. Đọc gì, theo thứ tự nào

| # | Tài liệu | Đọc phần nào | Để làm gì |
| :---: | :--- | :--- | :--- |
| 1 | File này | Toàn bộ | Việc còn lại, hợp đồng, bẫy |
| 2 | [`PHASE6_DESIGN_SPEC.md`](PHASE6_DESIGN_SPEC.md) | Mục 8.1–8.5 (hành vi từng màn); Mục 9.1 dòng FE-11, FE-12 | Khi cần biết một màn phải chạy thế nào |
| 3 | [`SmashCourt-BE/docs/api/DEPOSIT_APPROVAL_API.md`](../../SmashCourt-BE/docs/api/DEPOSIT_APPROVAL_API.md) | Mục 2–7, nhất là **Mục 5 (mã lỗi)** | Ví dụ JSON để chép vào handler MSW |
| 4 | [`docs/research/E2E_TEST_SPECIFICATION.md`](../docs/research/E2E_TEST_SPECIFICATION.md) | Mục 2.1 (chạy trên MSW), Mục 5 (E2E-01…14) | Kịch bản Playwright (việc F17) |
| 5 | [`docs/report/USE_CASES.md`](../docs/report/USE_CASES.md) Mục 5, [`docs/report/ACTIVITY_AND_STATE_DIAGRAMS.md`](../docs/report/ACTIVITY_AND_STATE_DIAGRAMS.md) | UC-DEPOSIT-01…07, sơ đồ trạng thái booking | Hiểu luồng |
| 6 | `smashcourt-fe/CLAUDE.md` | Toàn bộ | Quy ước đặt file, tên, gọi API, thư mục test |

Không cần đọc: các plan `archive/phase6/PHASE6_PLAN_6A-*.md` (việc của BE), hợp đồng BE ↔ TADSS (FE không gọi TADSS).

## 3. Nghiệp vụ trong 5 dòng

1. Khách đặt online ⇒ BE hỏi TADSS ⇒ đơn ra một trong ba trạng thái: `PENDING` (phải trả cọc qua VNPay trước `expiresAt`), `CONFIRMED` (cọc 0 đ hoặc quá nhỏ, thu tại quầy, không có link), `PENDING_APPROVAL` (chờ Manager duyệt trước `approvalExpiresAt`). TADSS từ chối ⇒ 400 `BOOKING_REJECTED`; đơn **vẫn có** trong lịch sử ở trạng thái `CANCELLED`, `cancelReason = POLICY_REJECTED`.
2. Manager/Owner duyệt (nhập % cọc) hoặc từ chối đơn chờ duyệt. Duyệt xong đơn thành `PENDING`; khách lấy link bằng `retry-payment` (email không chứa link VNPay).
3. Thanh toán thất bại không hủy đơn: hạn rút còn tối đa 5 phút, khách thanh toán lại hoặc hủy. Quá hạn ⇒ job hủy (`cancelReason = PAYMENT_EXPIRED`).
4. Check-out: nhân viên thu `remainingAmount` (tổng trừ số đã trả online).
5. Mọi sự cố phía TADSS ⇒ cọc 100 %; FE không cần biết TADSS, chỉ rẽ nhánh theo `status` và `code` BE trả.

## 4. Việc còn lại (soát lại toàn bộ 30/11 trên FE `develop` `c391291`, BE `023699a`)

**Soát 30/11:** đọc mã thật của cả hai bên cho ba luồng đặt sân, thanh toán, hóa đơn và phần duyệt cọc TADSS (không dựa vào file này), rồi kiểm lại từng việc V1…V14 cũ trên mã. Kết quả: hợp đồng khớp BE (route, DTO, enum, mã lỗi đặt online / duyệt / thanh toán lại, tên và payload SignalR, ngày gửi lên không lệch múi giờ, rẽ nhánh `PENDING` / `PENDING_APPROVAL` / `CONFIRMED` / `BOOKING_REJECTED`, kiểm dữ liệu khi duyệt, công thức xem trước tiền hoàn, điều kiện check-in / hủy / check-out; FE không gọi thẳng TADSS). `tsc` đạt, unit test 184/184, lint 0 lỗi (140 cảnh báo). V1, V6, V7, V8 xong hẳn (V7: 409 nay tải lại cả danh sách). Bảng V1…V14 cũ thay bằng bảng gộp dưới đây (tra bản cũ qua git); mã V còn xuất hiện ở Mục 5, 7, 8 chỉ để truy vết việc đã làm.

**Tiến độ 01/12/2026:** nhóm 1 **F1…F8 và F19 đã làm xong trên cây làm việc (chưa commit)**: F1 (BE `pendingRefundAmount` + FE `getRefundDisplay`), F2, F3, F4, F5, F6, F7, F8, F19 (kèm hàng chờ duyệt, UX chờ duyệt của khách, tải lại khi hết hạn có giới hạn và theo `BookingExpired` / `BookingCancelled`). Kiểm: FE lint 0 lỗi, `tsc` đạt, 370 unit test, build đạt; BE 3050 test đạt. Mỗi việc có review riêng và review cuối. **Thứ tự phát hành: BE (có `pendingRefundAmount`) trước hoặc cùng lúc với FE**, vì FE chưa thấy trường này sẽ quay về cách tính cũ (hiện cả khoản đã hoàn). Còn lại: F9…F18 (bảng dưới; hàng F1…F8 và F19 giữ để truy vết).

Số dòng tại `c391291`, có thể xê dịch. **P1** = người dùng thấy sai hoặc sai tiền, làm trước; **P2** = điều kiện Gate M6 / phát hành; **P3** = nên làm trước feature freeze 06/12.

### 4.1. Bảng việc (19 việc)

| # | Ưu tiên | Việc | File và hiện trạng | Làm thế nào | Xong khi |
| :---: | :---: | :--- | :--- | :--- | :--- |
| F1 | **P1 (tiền)** | Màn "Chờ hoàn tiền" hiện **tổng mọi khoản hoàn**, kể cả khoản đã hoàn xong | BE `Services/BookingService.cs` (map `BookingDto`, khoảng dòng 2019 và 2066): `RefundAmount` = tổng `Refund.Amount` mọi trạng thái. FE `shared/components/management/RefundConfirmDrawer.tsx` (107) hiện "Hoàn: {refundAmount}"; `customer/components/booking-history/BookingDetailModal.tsx` (352–365) cũng vậy. Ca thật (BE đã xử lý đúng, BE-IT-22): tiền của link cũ về **sau** khi đơn đã hoàn xong ⇒ đơn quay lại `CANCELLED_PENDING_REFUND` với một khoản mới; màn hiện khoản cũ + khoản mới ⇒ nhân viên đưa thừa tiền mặt (email và sổ của BE chỉ tính khoản đang chờ) | **BE** (người giữ BE): thêm `BookingDto.PendingRefundAmount` (`decimal?`, tổng khoản hoàn `PENDING`), giữ nguyên `RefundAmount`; cập nhật Mục 7 và `DEPOSIT_APPROVAL_API`. **FE**: thêm trường vào `BookingDto`; màn xác nhận hoàn dùng `pendingRefundAmount` ("Cần hoàn"); chi tiết đơn của khách hiện "Đã hoàn" / "Đang chờ hoàn" tách riêng | Test BE (map DTO hai khoản, một xong một chờ) và unit test FE; đơn có một khoản xong + một khoản chờ hiện đúng khoản chờ |
| F2 | **P1** | Câu "Nhân viên sẽ xác nhận và hoàn tiền trong vòng 3-5 ngày làm việc" sai nghiệp vụ | `customer/components/booking-history/CancelBookingModal.tsx` (165), `customer/components/booking-history/BookingDetailModal.tsx` (369) | Hoàn tiền luôn **tiền mặt tại chi nhánh đặt sân** (khách đến nhận, nhân viên bấm xác nhận). Câu gợi ý: "Vui lòng đến chi nhánh {tên} để nhận tiền hoàn bằng tiền mặt" (tên chi nhánh có ở `booking.branchName`) | Không còn chữ "ngày làm việc", "chuyển khoản" ở FE |
| F3 | **P1** | Nút "Thanh toán cọc ngay" ở trang kết quả đặt sân không xử lý lỗi theo `code` và có thể dùng lại link VNPay cũ | `customer/components/booking-result/BookingResultPage.tsx` (`handlePayDeposit`, khoảng 190–218): lỗi chỉ toast `message`, không tải lại đơn; không phân biệt 409 mới của P6-68 ("Đơn đang được xử lý, vui lòng tải lại sau ít giây", khi hóa đơn chưa có mức cọc), `PAYMENT_HOLD_EXPIRED`, `BAD_REQUEST`. Dùng lại `paymentUrl` lưu ở `sessionStorage` lúc đặt nếu chưa quá `paymentLinkExpiresAt`, kể cả khi link đó đã thanh toán thất bại | Dùng chung `resolveRetryPaymentError` (như `PaymentResult`, `BookingHistoryList`): `shouldReload` ⇒ `loadBooking`, `suggestRebook` ⇒ nút "Đặt sân mới". Chỉ dùng lại link cũ khi đơn vẫn `PENDING`, chưa có lần thanh toán thất bại và link chưa quá hạn; còn lại luôn gọi `retry-payment` | Unit test nhánh chọn "dùng link cũ / gọi retry"; thử tay 409 (bấm lúc TADSS đang chậm) thấy câu của BE và đơn được tải lại |
| F4 | **P1** | Lỗi của check-out, hủy (nhân viên), xác nhận hoàn, thu tiền tại quầy bị nuốt | `shared/hooks/useBookingManagement.ts` (200–262): chỉ toast "… thất bại", bỏ `message` của BE (VD 409 "Đơn đã được xử lý bởi người khác", 400 "Không thể hủy đơn ở trạng thái này"), không tải lại danh sách / chi tiết khi 409 hay 400 ⇒ màn hiện trạng thái cũ. `RefundConfirmDrawer.tsx` (56–63) không tải lại danh sách chờ hoàn khi lỗi. Check-in đã làm đúng (mẫu để chép) | Một hàm thuần chọn cách xử lý theo `code` cho các thao tác này (như check-in): 409 / 400 ⇒ hiện `message` của BE + tải lại danh sách, tóm tắt, chi tiết; lỗi khác ⇒ câu chung | Unit test hàm chọn cách xử lý; hai tab nhân viên cùng hủy một đơn: tab thua thấy câu 409 và đơn đã hủy |
| F5 | **P1** | `retry-payment` lỗi `BAD_REQUEST` luôn báo "Đơn đã hết hạn thanh toán, vui lòng đặt lại" | `customer/hooks/useRetryPayment.ts` (`resolveRetryPaymentError`, nhánh `BAD_REQUEST`): BE trả `BAD_REQUEST` cả khi đơn **không còn `PENDING`** (đã trả bằng tab khác ⇒ `PAID_ONLINE`, đang chờ duyệt) với câu "Chỉ có thể thanh toán lại cho đơn đang chờ thanh toán" ⇒ khách bị bảo đặt lại sai | Hiện `message` của BE; `suggestRebook` chỉ khi đơn thật sự hết hạn (tải lại đơn rồi xem trạng thái, hoặc để màn quyết định sau khi tải lại) | Unit test từng `code` của `resolveRetryPaymentError` (gộp với F9) |
| F6 | **P1** | Thanh toán lại lỗi trong chi tiết đơn của khách không tải lại đơn | `customer/components/booking-history/BookingDetailModal.tsx` (`handleRetryPayment`, 65–76): bỏ qua `errorMeta.shouldReload` (phần nhỏ còn lại của V5) | `shouldReload` ⇒ tải lại chi tiết và danh sách | Thử tay: đơn vừa hết hạn bấm thanh toán lại thấy trạng thái mới |
| F7 | **P1** | Màn nhân viên hiện câu viết cho khách (V2) | `shared/utils/bookingStatus.ts` `getCancelReasonText` (225) trả "Bạn đã hủy", "Chi nhánh chưa xác nhận kịp, bạn chưa bị trừ tiền" nhưng được gọi ở `shared/components/management/BookingDetailDrawer.tsx` (449) và `court/staff/components/BookingDetailModal.tsx` (333) | Câu cho nhân viên ở `shared/utils` ("Khách hủy", "Nhân viên hủy", "Hết hạn duyệt", "Hết hạn thanh toán", "Quản lý từ chối", "TADSS từ chối", "Dọn đơn dở dang"); câu cho khách giữ ở `customer/utils` | Unit test đủ 7 lý do, 4 nguồn hủy; hai màn nhân viên không còn chữ "bạn" |
| F8 | P2 | Mã lỗi BE không có (phần còn lại của V13) | `features/customer/shared/utils/error-handling.ts` (67), `features/branch/owner/utils/error-handling.ts` (62): điều kiện `code === 'INSUFFICIENT_PERMISSIONS'` | Bỏ điều kiện (BE trả `FORBIDDEN`) | `grep INSUFFICIENT_PERMISSIONS` không còn |
| F9 | P2 | Unit test cho phần đã làm (V3, V4, V5) | Chưa có file test nào cho `getStaffDepositSummary`, `formatDepositPercent` (`shared/utils/bookingStatus.ts`), `getPaidAmountForRefund`, `calculateRefundInfo` (`customer/utils/bookingStatus.ts`), `resolveRetryPaymentError` | Ca: `UNPAID` / `PARTIALLY_PAID` / `PAID`, `FULL_PAYMENT_FALLBACK`, tỷ lệ `0.0715` ⇒ "7.15%"; chính sách không theo thứ tự, mốc biên, chưa trả tiền, giờ VN (`describeEachTimeZone`); mỗi `code` của retry một ca | `npm test` có các ca mới, chạy dưới 4 múi giờ |
| F10 | P2 | Badge số đơn chờ duyệt trên menu (V9) | `layouts/manager/navigation/manager.navigation.ts`, `layouts/owner/navigation/owner.navigation.ts`: chưa có badge | Badge = `totalItems` của `GET /api/bookings/pending-approval?pageSize=1`; tải lại khi nhận `PendingApprovalQueueChanged`, khi SignalR kết nối lại và khi tab được mở lại | Hai tab: khách đặt đơn cần duyệt ⇒ badge Manager tăng; duyệt xong ⇒ giảm |
| F11 | P3 | Gộp đồng hồ đếm ngược (V12) | Ba bản tự viết: `booking-result/BookingResultPage.tsx` (khoảng 140–175), `booking-history/BookingCard.tsx` (36–46), `booking-approval/shared/components/PendingApprovalTable.tsx` | Một hook dùng chung đọc `expiresAt` / `approvalExpiresAt` qua `parseBackendDateVN`, có callback khi về 0 (dùng cho F12) | Ba màn dùng chung hook, unit test hàm tính giây còn lại |
| F12 | P3 | Đếm ngược về 0 không tải lại đơn; đơn miễn cọc hiện "Cọc phải trả 0 đ" | `BookingResultPage.tsx`: về 0 chỉ hiện câu "Đơn sẽ tự động hủy", không tải lại nên trạng thái cũ còn tới khi đổi tab. `shared/utils/bookingStatus.ts` `getStaffDepositSummary`: đơn `CONFIRMED` cọc 0 % (TADSS (a′), Quản lý duyệt 0 %) có `depositSource` ⇒ hiện "Cọc phải trả 0 đ" | Về 0 ⇒ tải lại đơn sau vài giây (job hủy chạy theo chu kỳ, tải lại thêm một lần nếu vẫn `PENDING`). Cọc 0 ⇒ "Không thu cọc, thu toàn bộ tại quầy" | Unit test `getStaffDepositSummary` với cọc 0 |
| F13 | P3 | BE chuyển về `/payment/error` khi callback VNPay lỗi, FE không có trang này (404) | BE `Controllers/PaymentController.cs` (khoảng dòng 138); FE chỉ có `app/(customer)/payment/result` | Thêm trang `app/(customer)/payment/error` ("Không đọc được kết quả thanh toán, vui lòng xem Lịch sử đặt sân") | Mở `/payment/error` thấy trang, có nút về lịch sử |
| F14 | P3 | Duyệt xong khách nhận hai toast cùng lúc | `features/notifications/NotificationDispatcher.tsx` (176–198) toast cho khách; `BookingResultPage.tsx` (117–123) toast thêm lần nữa | Trang kết quả chỉ tải lại đơn, không toast (dispatcher đã toast) | Duyệt một đơn: khách thấy một toast |
| F15 | P3 | Lọc theo mã đơn không gửi lên BE; mã chết | `src/api/booking.api.ts` `appendBookingListParams`: có `query.bookingCode` trong type nhưng không gửi (BE `BookingListQuery.BookingCode` có hỗ trợ). `customer/components/shared/BookingForm.tsx` + `customer/hooks/useCreateBooking.ts` không màn nào dùng | Gửi `bookingCode`; xóa `BookingForm`, `useCreateBooking` và export của chúng | Tìm theo mã đơn ở màn quản lý ra đúng đơn; `tsc` đạt sau khi xóa |
| F16 | P2 | MSW (V10) | `package.json` chưa có MSW | Cài MSW, handler chép từ ví dụ JSON của `DEPOSIT_APPROVAL_API` và Mục 7; đủ ca Mục 6.1 (kể cả 409 mới của `retry-payment`); bật bằng biến môi trường riêng, mặc định tắt, bản build production không nạp MSW | `npm run dev` với biến bật chạy được mọi màn Phase 6 không cần BE |
| F17 | P2 | Playwright E2E-01…14 (V11, Gate M6) | Chưa có | Kịch bản ở `E2E_TEST_SPECIFICATION` Mục 5, chạy trên MSW (F16); lệnh `npm run test:e2e` và bước CI trên mock | 14 kịch bản đạt trên CI |
| F18 | **P1 (cuối)** | Phát hành lên Vercel (V14) | `master` FE vẫn `426e680` (31/10): production chưa có màn Phase 6, bản sửa C1 và lỗi giờ; production trỏ vào BE Phase 6 thì đơn `CONFIRMED` không có `paymentUrl` mở ra trang hỏng | Xong F1…F8 ⇒ người giữ repo tạo pull request `develop` → `master` (CI đạt mới triển khai) | Vercel production chạy bản mới, đặt một đơn thử qua ngrok |
| F19 | **P1** | Hiển thị các hạn thời gian chưa đúng / thiếu (người dùng thấy "30 phút" khi thử 30/11) | Hạn thật (BE `appsettings.json` `BookingPayment`, `TadssConfig`; TADSS `Tadss:Approval`): đặt xong phải trả cọc **10 phút** (thanh toán lại kéo tối đa **15 phút** từ lúc đặt); **chờ Quản lý duyệt 30 phút** (`approvalExpiresAt`, TADSS `Approval:WindowMinutes`); sau khi duyệt phải trả cọc **15 phút**, không quá giờ chơi (`ApprovedPaymentWindowMinutes`); link VNPay hết trước hạn thanh toán **2 phút**; thanh toán thất bại rút hạn còn tối đa **5 phút**. FE không ghi cứng số phút nào, mọi đồng hồ đọc `expiresAt` / `approvalExpiresAt` của BE (đúng). Chỗ sai / thiếu: (a) `BookingResultPage.tsx` khi hạn duyệt về 0 hiện "Đang chờ xử lý..." trong khi BE sẽ hủy đơn `APPROVAL_EXPIRED` (khách chưa bị trừ tiền); (b) `BookingDetailDrawer.tsx` (403–410) và `court/staff/components/BookingDetailModal.tsx` (300–305) vẫn hiện "Thời hạn duyệt cọc" sau khi đơn đã được duyệt / từ chối (mục hiện theo `approvalReasons`), dễ đọc nhầm thành hạn trả cọc; (c) hai màn nhân viên **không hiện hạn thanh toán** (`expiresAt`) của đơn `PENDING`; (d) lịch sử đặt sân của khách (`BookingCard`, `BookingDetailModal`) không hiện hạn chờ duyệt của đơn `PENDING_APPROVAL` | (a) về 0 ⇒ câu "Đã hết thời gian duyệt, đơn sẽ được hủy và bạn không bị trừ tiền" + tải lại đơn (cùng F12); (b) "Thời hạn duyệt cọc" chỉ hiện khi `PENDING_APPROVAL`, sau đó đổi thành "Kết quả duyệt" (không kèm giờ hạn); (c) đơn `PENDING` hiện "Hạn thanh toán cọc: {expiresAt}"; (d) đơn `PENDING_APPROVAL` hiện "Chờ chi nhánh duyệt đến {approvalExpiresAt}" (dùng hook đếm ngược F11). Mọi giờ đọc qua `parseBackendDateVN` / `formatDateTime` | Unit test hàm chọn nhãn / câu theo trạng thái và thời điểm (dưới 4 múi giờ); thử tay một đơn chờ duyệt: màn khách và màn nhân viên hiện đúng hạn 30 phút, duyệt xong hiện hạn trả cọc 15 phút |

### 4.2. Thứ tự

1. **Sửa sai (P1):** F1 (BE trước, rồi FE) ⇒ F2 ⇒ F3, F5, F6 (thanh toán lại) ⇒ F19 (hạn thời gian) ⇒ F4 ⇒ F7, F8.
2. **Test cho phần đã có và vừa sửa:** F9 cùng test của từng việc ở bước 1.
3. **Tính năng còn thiếu:** F10, F11 + F12, F13, F14, F15.
4. **Gate M6 và phát hành:** F16 (làm sớm, song song từ bước 2 vì F17 cần nó) ⇒ F17 ⇒ F18.

### 4.3. Quy ước khi sửa

- Logic (chọn nhãn, tính tiền, chọn cách xử lý theo `code`) viết thành **hàm thuần** trong `utils/` của feature, component và hook chỉ gọi; mỗi hàm có unit test.
- Unit test đặt ở `src/tests/`, phản chiếu cây `src/` (ví dụ `src/features/booking/shared/utils/bookingStatus.ts` ⇒ `src/tests/features/booking/shared/utils/bookingStatus.test.ts`), viết bằng `node:test` + `node:assert/strict` như ba file có sẵn. Hàm có ngày giờ bọc trong `describeEachTimeZone` (chạy dưới 4 múi giờ máy) và cố định "bây giờ" bằng `atInstant` (`src/tests/clock.ts`). Bộ chạy `src/tests/run.mjs` tự tìm mọi `*.test.ts`.
- Mọi chuỗi giờ BE trả đọc qua `src/shared/utils/date.ts` (`parseBackendDate`, `parseBackendDateVN`, `formatDate`, `formatDateTime`); "hôm nay" và cộng trừ ngày dùng `getTodayVN`, `toDateKeyVN`, `addDaysToDateKey`. Không `new Date(chuỗiBE)`, không `toISOString().split("T")[0]`.
- Rẽ nhánh theo `code` (và `errors` khi `VALIDATION_ERROR`), không dò chữ trong `message`.
- Gói mới chỉ thêm khi cần (MSW, Playwright); ghim phiên bản, commit `package-lock.json` một lần cùng commit thêm gói, không chạy lại `npm install` làm lockfile đổi lung tung.
- Trước khi push, chạy đủ (CI chạy đúng bốn lệnh này):

```bash
npm run lint
npx tsc --noEmit -p .
npm test          # unit test node:test ở src/tests/
npm run build
```

## 5. Đã xong (đừng làm lại)

Mã A-xx là tên việc ở bản 31/10 của file này (tra lại trong lịch sử git nếu cần chi tiết); lỗi C-, N-, R-, T- là mã ở spec Phase 6.

| Việc | Nội dung | Ở đâu |
| :--- | :--- | :--- |
| A1–A5, A31 | Type Phase 6: `PENDING_APPROVAL = 10`, 11 trường cọc / hủy của `BookingDto`, `OnlineBookingResponse` 12 khóa dùng chung cho `retry-payment`, `PaymentConfirmationDto`, time grid `RESERVED` | `booking/shared/types/booking.types.ts`, `payment.types.ts` |
| A6, A30 | API và hàng chờ duyệt, hộp thoại duyệt / từ chối (tỷ lệ 4 chữ số thập phân, lý do theo code point, 503 thử lại đúng nội dung, 409 đóng hộp thoại) | `src/api/booking-approval.api.ts`, `features/booking-approval/` |
| A7 (một phần) | Hằng 3 sự kiện mới; hàng chờ và trang kết quả tự nghe | `src/lib/signalr-events.ts`; phần toast chung còn ở V8 |
| A8, A23, A20 | Lỗi giờ T-7, T-8: "hôm nay" theo giờ VN, thay 22 chỗ `toISOString().split("T")[0]`, đọc chuỗi BE ở panel AI, `ChatPanel`, ngày gán quản lý, phiên đăng nhập, ô chọn khuyến mãi, dashboard; `CourtTrack` khóa slot đã qua theo giờ VN, tính lại mỗi 30 giây | `src/shared/utils/date.ts`, `dateFormatter.ts`, `CourtTrack.tsx` |
| A11 (C1), A22, A21 | Không mở `paymentUrl` vô điều kiện; trang kết quả đặt sân rẽ nhánh `PENDING` / `CONFIRMED` / `PENDING_APPROVAL`; câu ở bước xác nhận | `useBookingSubmit.ts`, `booking-result/BookingResultPage.tsx` |
| A12 (N-36) | Trang kết quả thanh toán rẽ nhánh theo `bookingStatus`, hỏi lại đơn khi IPN chưa về, câu theo `responseCode` | `customer/components/shared/PaymentResult.tsx` |
| A13, A14 (T-4) | Ai hủy được, ẩn nút hủy từ giờ bắt đầu theo giờ VN, nhãn `PENDING_APPROVAL` | `customer/utils/bookingStatus.ts`, `shared/utils/bookingStatus.ts`, `bookingRules.ts` |
| A16, A26, A27 | Lịch sử / chi tiết của khách hiện cọc, lý do và người hủy đúng mã BE; trang hủy bằng link dùng `refundAmount` BE trả, bắt `BOOKING_ALREADY_STARTED`; màu và lọc `PENDING_APPROVAL` | `booking-history/`, `app/booking/cancel/page.tsx`, `BookingScheduleView.tsx`, `BookingFilters.tsx` |
| A17, A18, A28 (một phần) | Ngăn chi tiết nhân viên có mức cọc, lý do cần duyệt, mục hủy; lọc "Chờ duyệt cọc" | phần còn lại ở V2, V3 |
| A9 | Một biến `NEXT_PUBLIC_API_BASE_URL` cho REST và SignalR | `.env.example`, `signalr-client.ts` |
| Unit test (FE-12, phần hàm giờ) | 184 ca `node:test`, mỗi ca chạy dưới 4 múi giờ máy (UTC−5…UTC+14): `date.test.ts`, `dateFormatter.test.ts`, `bookingStatus.test.ts`; bước "Unit test" của CI. Phía BE `BookingDateTimeRoundTripTests` gửi request đúng dạng FE qua PostgreSQL rồi đọc lại, khóa định dạng ngày giờ hai bên | `src/tests/` |

## 6. Cách chạy

### 6.1. Trên MSW (cho F16, F17; không cần BE)

Handler trả đúng ví dụ của DEPOSIT_APPROVAL_API, mỗi ca biên một response. Ca bắt buộc: đơn `PENDING` có link, `CONFIRMED` cọc 0 đ, `PENDING_APPROVAL`; `BOOKING_REJECTED`; đơn bị job hủy; đơn đã hủy với mỗi `cancelSource` (`CUSTOMER`, `LINK`, `STAFF` có và không có `cancelledByName`, `SYSTEM`); đơn hủy cũ `cancelReason = null`; cùng một đơn `STAFF` trả cho endpoint nhân viên (có tên) và endpoint khách (tên `null`); `confirm` thành công mà đơn `CANCELLED_PENDING_REFUND`; `PENDING` vài giây rồi `PAID_ONLINE`; thất bại mã `24` và `79`; 503 `TADSS_UNAVAILABLE` rồi 200; một đơn `depositRate = 0.3` (P6-59: bản deploy giảm cọc giờ thấp điểm cho khách Bronze / Silver sạch lịch sử); một đơn `depositRate = 0.0715` (V3); `VALIDATION_ERROR` có `errors.Courts` (V6).

### 6.2. Với BE thật (khi cần thử nối)

Cần người giữ BE gửi riêng (không qua repo, không qua chat nhóm công khai) hai file bí mật: `SmashCourt-BE/appsettings.Development.json` và `SmashCourt-BE/.env` (khóa VNPay sandbox, `NGROK_AUTHTOKEN`).

```bash
# Trong SmashCourt-BE (cần Docker Desktop)
docker compose -f docker-compose.yml -f docker-compose.mailpit.yml up -d --build
#   BE:       http://localhost:8080   (Swagger /swagger)
#   Mailpit:  http://localhost:8025   (mọi email BE gửi: OTP đăng ký, đã duyệt cọc, hết hạn...)
#   ngrok:    http://localhost:4040   (URL công khai cho VNPay gọi về)
docker compose -f docker-compose.yml -f docker-compose.mailpit.yml down   # tắt
```

| Việc | Đặt thế nào |
| :--- | :--- |
| FE trỏ tới BE | `.env` của FE: `NEXT_PUBLIC_API_BASE_URL=http://localhost:8080` (BE chạy Docker) hoặc `http://localhost:5179` (`dotnet run`). Một biến cho cả REST lẫn SignalR hub |
| Cổng FE | Phải là `3000`: CORS của BE chỉ cho `http://localhost:3000` và tên miền Vercel |
| VNPay quay về FE local | `FrontendBaseUrl` của BE = `http://localhost:3000`. VNPay gọi URL ngrok của BE; lần đầu ngrok hiện trang cảnh báo, bấm "Visit Site"; BE chuyển tiếp tới `FrontendBaseUrl/payment/result?vnp_...` |
| Thẻ thử VNPay sandbox | Lấy ở trang hướng dẫn sandbox của VNPay (NCB); không ghi số thẻ hay OTP vào repo |
| Rate limit của BE | Đăng nhập 5 lần/phút/IP, đăng ký và xác thực 10 lần/phút/IP, đặt sân 20 lần/phút/người. Playwright trên BE thật dùng lại phiên đăng nhập |
| Cờ TADSS | BE chạy local: cờ `TadssConfig:EnableTadssDecision` **tắt** (mặc định), BE luôn cọc 100 %, không có đơn chờ duyệt; đừng tự bật. Bản deploy: cờ **bật** (P6-56), có đủ `PENDING` / `CONFIRMED` / `PENDING_APPROVAL` / `BOOKING_REJECTED` (với dữ liệu thử, khoảng 40 % lần đặt bị từ chối ⇒ không phải ca hiếm). Muốn thử trên bản deploy thì hỏi người giữ BE |

## 7. Hợp đồng chính xác (đọc thẳng từ mã BE `develop`, 08/11, thêm P6-61 ngày 20/11)

Bảng dưới lấy từ mã C# (enum, DTO, controller, service), không chép từ tài liệu; lệch với DEPOSIT_APPROVAL_API thì theo mục này và báo để sửa tài liệu. Viết type FE theo đúng tên khóa (camelCase), khóa `null` vẫn có mặt.

### Quy ước JSON

| Thứ | Dạng trên dây | Ghi chú |
| :--- | :--- | :--- |
| Tên khóa | camelCase | `JsonNamingPolicy.CamelCase` |
| Enum trong DTO | **chuỗi tên** (`"PENDING_APPROVAL"`) | DTO khai trường `string`; BE **không** bật `JsonStringEnumConverter` toàn cục. Số (`10`) chỉ dùng khi FE gửi bộ lọc `status` lên query |
| `DateTime` (REST) | `"dd/MM/yyyy HH:mm:ss"` giờ VN, không offset | `VietnamDateTimeConverter`; đọc bằng `parseBackendDate` / `parseBackendDateVN` |
| Ngày đặt `bookingDate` | `BookingDto`, `CancelTokenInfoDto`: **`"dd/MM/yyyy 07:00:00"`**; `PendingApprovalBookingDto`: `"yyyy-MM-dd"` | BE dựng `DateOnly.ToDateTime(00:00)` (Kind không xác định), converter coi là UTC rồi cộng +7 ⇒ phần giờ luôn `07:00:00`, vô nghĩa. **Chỉ lấy phần ngày**, ghép với `startTime` của sân để ra mốc `+07:00`; không đưa cả chuỗi vào `parseBackendDateVN` để làm giờ chơi. `PendingApprovalBookingDto.bookingDate` là `DateOnly` nên ra `yyyy-MM-dd` |
| `TimeSpan` | `"HH:mm:ss"` | `startTime`, `endTime` |
| Thời gian trong SignalR | ISO 8601 UTC (`"…Z"`) | `AddSignalR()` dùng JSON mặc định, không qua converter giờ VN |
| Envelope | `{ success, code, message, data, errors }` | `errors`: từ điển khóa PascalCase (`DepositRate`, `Reason`) ⇒ mảng câu |

### Giá trị enum (thứ tự số đúng như C#)

| Enum | Giá trị |
| :--- | :--- |
| `BookingStatus` | `PENDING`=0, `CONFIRMED`=1, `PAID_ONLINE`=2, `IN_PROGRESS`=3, `PENDING_PAYMENT`=4, `COMPLETED`=5, `CANCELLED`=6, `CANCELLED_PENDING_REFUND`=7, `CANCELLED_REFUNDED`=8, `NO_SHOW`=9, `PENDING_APPROVAL`=10 |
| `DepositSource` | `TADSS`, `MANAGER`, `FULL_PAYMENT_FALLBACK` |
| `CancelReason` (`BookingCancelReason`) | `PAYMENT_EXPIRED`, `APPROVAL_EXPIRED`, `APPROVAL_REJECTED`, `POLICY_REJECTED`, `CUSTOMER_CANCELLED`, `STAFF_CANCELLED`, `SYSTEM_CLEANUP` |
| `CancelSource` (`CancelSourceEnum`) | `LINK`, `STAFF`, `SYSTEM`, `CUSTOMER` |
| `paymentStatus` (`InvoicePaymentStatus`) | `UNPAID`, `PARTIALLY_PAID`, `PAID`, `REFUNDED`, `EXPIRED` |
| `source` | `ONLINE`, `WALK_IN` |
| Time grid `status` | `AVAILABLE`, `LOCKED`, `RESERVED`, `IN_USE` (`PENDING`, `PENDING_APPROVAL` ⇒ `LOCKED`; `CONFIRMED`, `PAID_ONLINE` ⇒ `RESERVED`) |

### DTO (khóa đủ)

| DTO BE ⇒ type FE | Khóa |
| :--- | :--- |
| `BookingDto` (11 khóa mới) | `depositRate` number\|null, `depositAmount` number\|null, `remainingAmount` number\|null, `depositSource` string\|null, `approvalExpiresAt` string\|null, `approvalReasonCode` string\|null, `approvalReasons` string[]\|null, `cancelReason` string\|null, `cancelSource` string\|null, `cancelledByName` string\|null (chỉ endpoint nhân viên có giá trị), `cancelledAt` string\|null. Khóa cũ giữ nguyên (`expiresAt`, `refundAmount`, `paymentStatus`…) |
| `OnlineBookingResponse` (cả `POST /api/bookings/online` lẫn `retry-payment`) | `bookingId`, `bookingCode`, `status`, `paymentUrl`\|null, `expiresAt`\|null, `paymentLinkExpiresAt`\|null, `finalTotal`, `depositRate`\|null, `depositAmount`\|null, `remainingAmount`\|null, `depositSource`\|null, `approvalExpiresAt`\|null |
| `VnPayReturnResult` ⇒ `PaymentConfirmationDto` | `isSuccess`, `message`, `bookingId` **string**\|null, `bookingCode`\|null, `transactionRef`\|null, `amount`\|null, `responseCode`\|null, `bookingStatus`\|null |
| `CancelTokenInfoDto` | `bookingId`, `branchName`, `courtNames` string[], `bookingDate`, `startTime`, `endTime`, `refundAmount`, `refundPercent`, `status` (FE đang khớp) |
| `PagedResult<T>` | `items`, `page`, `pageSize`, `totalItems`, `totalPages`, `hasNext`, `hasPrev` (FE đã có `PagedResult<T>` ở `court/shared/types/court.types.ts`, nên chuyển lên `src/shared/types` khi dùng chung) |
| `PendingApprovalBookingDto` | `bookingId`, `bookingCode`, `branchId`, `branchName`, `customerId`\|null, `customerName`, `customerPhone`\|null, `isGuest`, `loyaltyTierName`\|null, `bookingDate` (`yyyy-MM-dd`), `startTime`, `endTime`, `courts` (`{ courtId, courtName }[]`), `finalTotal`, `approvalReasonCode`\|null, `approvalReasons` string[], `approvalExpiresAt`, `createdAt`, `note`\|null |
| `ApproveBookingDto` (gửi) | `depositRate` number (0…1, tối đa 4 chữ số thập phân), `reason` string |
| `RejectBookingDto` (gửi) | `reason` string |
| `BookingApprovalResultDto` | `bookingId`, `bookingCode`, `approvalResult` (`APPROVED` \| `REJECTED`), `status`, `finalTotal`, `depositRate`\|null, `depositAmount`\|null, `remainingAmount`\|null, `depositSource`\|null, `expiresAt`\|null, `resolvedBy`\|null, `resolvedAt`\|null |
| SignalR `BookingPendingApproval` | `bookingId`, `bookingCode`, `branchId`, `branchName`, `customerName`, `courtIds`, `status`, `approvalExpiresAt`\|null, `message`, `timestamp` |
| SignalR `BookingApprovalResolved` | `bookingId`, `bookingCode`, `branchId`, `approvalResult`, `status`, `message`, `timestamp` |
| SignalR `PendingApprovalQueueChanged` | `branchId`, `bookingId`, `change` (`ADDED` \| `REMOVED`), `reason` (`NEW` \| `APPROVED` \| `REJECTED` \| `EXPIRED` \| `CANCELLED`), `timestamp` |
| SignalR `BookingCreated` / `BookingCancelled` / `BookingExpired` (có sẵn, `BookingNotificationDto`) | `bookingId`, `customerId`, `customerName`, `branchId`, `branchName`, `courtIds`, `status` (nay là trạng thái cuối: `PENDING` / `PENDING_APPROVAL` / `CONFIRMED`), `message`, `timestamp`. Không mang trường cọc / hủy ⇒ tải lại đơn |

### Endpoint của luồng cọc và mã lỗi thật

| Endpoint | Thành công | Lỗi FE phải rẽ nhánh (`HTTP code`) |
| :--- | :--- | :--- |
| `POST /api/bookings/online` (CUSTOMER, giới hạn 20 lần/phút) | **201**, `OnlineBookingResponse`; `message` theo `status` | 400 `BOOKING_REJECTED` (đơn vẫn có trong lịch sử, `POLICY_REJECTED`); 400 `SLOT_UNAVAILABLE`, 400 `SLOT_UNAVAILABLE_NOTIFY_REGISTERED` (đã tự đăng ký báo khi trống); 400 `BAD_REQUEST` (khung giờ đã bắt đầu, khuyến mãi không hợp lệ…, hiện `message`); 400 `VALIDATION_ERROR` (P6-61: mốc giờ không theo bước 30 phút hoặc một lượt dài quá 12 giờ, câu ở `errors.Courts`, `message` chung chung); 409 `CONFLICT` (đơn vừa bị nhân viên xử lý ⇒ mở lịch sử); 401/403 không envelope ⇒ đăng nhập; 429 ⇒ chờ rồi thử lại |
| `POST /api/me/bookings/{id}/retry-payment` | 200, `OnlineBookingResponse` | 400 `PAYMENT_HOLD_EXPIRED` (hai câu); 400 `BAD_REQUEST` (không còn `PENDING` / quá hạn thanh toán); 409 `CONFLICT` (đơn vừa đổi trạng thái; từ P6-68 cũng khi đơn còn đang chờ quyết định cọc, hóa đơn chưa có mức cọc: câu "Đơn đang được xử lý, vui lòng tải lại sau ít giây", FE xử lý như 409 cũ: tải lại đơn); 404 `NOT_FOUND`; 403 `FORBIDDEN` |
| `POST /api/payments/vnpay/confirm` | 200, `VnPayReturnResult` (kể cả khi `isSuccess = false`) | Rẽ nhánh theo `bookingStatus` + `responseCode`, không theo HTTP |
| `GET /api/me/bookings/{id}` | 200, `BookingDto` (`cancelledByName` luôn `null`) | 404 |
| `POST /api/me/bookings/{id}/cancel` | 200, không `data` | 400 `BOOKING_ALREADY_STARTED`; 400 `BAD_REQUEST` (trạng thái không hủy được); 403 `ACCOUNT_LOCKED` |
| `GET /api/bookings/cancel/{token}` (không cần đăng nhập) | 200, `CancelTokenInfoDto` | 404 `NOT_FOUND` (link sai hoặc hết hạn); 403 `ACCOUNT_LOCKED` |
| `POST /api/bookings/cancel/{token}` | 200, không `data` | 400 `BOOKING_ALREADY_STARTED`; 400 `BAD_REQUEST` (link đã dùng, hết hạn, trạng thái không hủy được); 404; 403 `ACCOUNT_LOCKED` |
| `GET /api/bookings/pending-approval?branchId=&page=&pageSize=` (OWNER, BRANCH_MANAGER) | 200, `PagedResult<PendingApprovalBookingDto>`; `pageSize` 1…50 | 403 `FORBIDDEN` (Manager truyền chi nhánh khác) |
| `POST /api/bookings/{bookingId}/approve` | 200, `BookingApprovalResultDto`; `message` theo kết quả | 400 `VALIDATION_ERROR` + `errors.DepositRate` / `errors.Reason`; 403 `FORBIDDEN`; 404 `NOT_FOUND`; 409 `BOOKING_NOT_PENDING_APPROVAL`, `APPROVAL_ALREADY_RESOLVED`, `APPROVAL_EXPIRED`, `APPROVAL_DECISION_NOT_FOUND`; 503 `TADSS_UNAVAILABLE` (thử lại đúng nội dung); 500 `INTERNAL_ERROR` |
| `POST /api/bookings/{bookingId}/reject` | 200, `BookingApprovalResultDto` | Như approve, `errors` chỉ có `Reason` |
| `POST /api/bookings/{id}/check-in` | 200 | 400 `BAD_REQUEST` ("Quá sớm để check-in", "Đã quá thời gian check-in", hoặc trạng thái không check-in được, gồm `NO_SHOW`); 409 `CONFLICT` ("Đơn đã được xử lý bởi người khác") |
| `POST /api/bookings/{id}/cancel` (nhân viên) | 200 | 400 `BAD_REQUEST` (trạng thái không hủy được) |

### Công thức phải giống BE

| Việc | Công thức BE | Cách viết ở FE |
| :--- | :--- | :--- |
| Tỷ lệ cọc hợp lệ | `0 ≤ rate ≤ 1`, đúng tối đa 4 chữ số thập phân (`DepositApprovalRules.IsValidRate`) | Nhập % tối đa 2 chữ số thập phân; đổi bằng số nguyên: `basisPoints = Math.round(percent * 100)`, gửi `depositRate = basisPoints / 10000` |
| Lý do | 5…500 **code point**, không chỉ khoảng trắng (`IsValidReason`) | Đếm bằng `[...reason].length` (không dùng `reason.length`: emoji tính 2), `reason.trim() !== ""` |
| Số tiền cọc khi duyệt | `Math.Round(finalTotal × rate, 0, AwayFromZero)` (`BookingApprovalService`) | `Math.round(finalTotal * basisPoints / 10000)` (số dương nên làm tròn nửa lên trùng `AwayFromZero`; nhân số nguyên trước để tránh lỗi số thực) |
| Giờ đặt hợp lệ (P6-61, cả online lẫn tại quầy) | `startTime`, `endTime` chia hết cho 30 phút; `endTime − startTime` ≤ 12 giờ (`CourtSlotDto.IsOnSlotStep`, `IsWithinMaxDuration`) | Lưới giờ chỉ cho chọn ô 30 phút (đã đúng); giới hạn 12 giờ mỗi lượt (V6) |
| Mức tối thiểu khi duyệt | Số tiền > 0 mà < `MinOnlinePaymentAmount` (cấu hình, hiện 5.000 đ) ⇒ 400, `errors.DepositRate` = "Số tiền cọc tối thiểu 5.000 đ, hoặc chọn 0 %" | Báo trước bằng hằng 5.000, vẫn hiện lỗi BE nếu cấu hình khác |
| % hoàn khi hủy | Mốc có `hoursBefore` **lớn nhất** ≤ số giờ còn tới giờ chơi (giờ VN); đã qua giờ chơi ⇒ 0 (`CancellationPolicy.RefundPercent`). `GET /api/cancel-policies` trả sắp giảm dần | Tự sắp hoặc lọc lấy max, không dựa vào thứ tự mảng |
| Tiền hoàn | Mỗi Payment `SUCCESS`: `round((amount − refundedAmount) × % / 100)`, nửa đồng làm tròn lên (P6-62, `MoneyHelper.RoundVnd`), cộng lại (`QuoteRefund`) | Xem trước ≈ `Math.round(sốĐãTrả × % / 100)` với số đã trả ở V4; có thể lệch 1 đ do BE làm tròn theo từng Payment; số thật là số BE ghi |
| Làm tròn tiền, giá nhập (P6-62) | Mọi số tiền là số đồng nguyên; mọi chỗ đổi phần trăm / tỷ lệ ra tiền (tiền sân theo tỷ lệ khung giờ, giảm giá hạng, khuyến mãi, cọc, hoàn) làm tròn về đồng, nửa đồng làm tròn lên (`MoneyHelper.RoundVnd`). Giá sân (`slots[i].weekdayPrice`, `weekendPrice`) và giá dịch vụ (`defaultPrice`, `price`) có phần lẻ ⇒ 400 `VALIDATION_ERROR`, câu "… phải là số đồng nguyên" ở khóa của trường (VD `errors["Slots[1].WeekdayPrice"]`) | Tính trước bằng `Math.round` (số dương nên trùng BE); số tiền hiển thị lấy từ BE (`finalTotal`, `depositAmount`, `remainingAmount`, `/api/prices/calculate`). Ô nhập giá chỉ nhận số nguyên (`step="1"`), lỗi BE hiện theo khóa `errors` |
| Đã tới giờ chơi | `now ≥ bookingDate + startTime sớm nhất` theo giờ VN (`CancellationPolicy.HasStarted`) | Mốc `+07:00` từ `bookingDate` và `startTime` của sân đầu tiên |
| Còn phải thu khi check-out | `finalTotal hiện tại − tổng Payment SUCCESS` (không âm), bằng `remainingAmount` | Hiện `remainingAmount`, không tự trừ |

### Ai được hủy (BE `BookingCancellationService`)

| Ai | Trạng thái hủy được | Giờ |
| :--- | :--- | :--- |
| Khách trong app | `PENDING`, `PENDING_APPROVAL`, `CONFIRMED`, `PAID_ONLINE` | Trước giờ bắt đầu |
| Link trong email | `CONFIRMED`, `PAID_ONLINE` | Trước giờ bắt đầu |
| Nhân viên / Manager / Owner | `PENDING`, `PENDING_APPROVAL`, `CONFIRMED`, `PAID_ONLINE` | Cả sau giờ bắt đầu |

## 8. Bẫy đã gặp (đọc trước khi code)

| # | Bẫy | Làm đúng | Nguồn |
| :---: | :--- | :--- | :--- |
| # | Bẫy | Làm đúng | Nguồn |
| :---: | :--- | :--- | :--- |
| 1 | **C1:** FE hiện gán `window.location.href = paymentUrl` vô điều kiện (đã sửa trên `develop`, chưa lên Vercel: F18) trong khi `paymentUrl` có thể `null` (đơn `CONFIRMED`, đơn chờ duyệt). Xảy ra **ngay cả khi cờ TADSS tắt** (đơn dưới 5.000 đ, đơn giảm 100 %) | Rẽ nhánh theo `status`; chuyển tới trang kết quả đặt sân. **Ràng buộc triển khai:** BE Phase 6 chưa được lên môi trường dùng chung có FE thật trước khi bản sửa C1 lên trước | Spec 8.2 (ghi chú 6A-2, P6-17) |
| 2 | Trang kết quả thanh toán tin `isSuccess` | `isSuccess` chỉ là kết quả cổng. Rẽ nhánh theo `bookingStatus` của response `confirm`; `PENDING` + `isSuccess = true` thì hỏi lại chi tiết đơn mỗi 2–3 giây tới 60 giây rồi báo "chưa nhận được xác nhận", **không** báo thất bại; thất bại thì chọn câu theo `responseCode` | Spec 8.2 (N-36); API 3.6 |
| 3 | Quay về từ VNPay là tải trang mới: access token (giữ trong bộ nhớ) mất, `RoleGuard` đá sang đăng nhập | `/payment/result` khôi phục phiên bằng refresh cookie trước khi guard quyết định; nếu vẫn phải đăng nhập thì giữ nguyên query `vnp_*` để quay lại đúng trang | Spec 8.2 (ghi chú sandbox 28/10) |
| 4 | Mở lại link VNPay cũ | BE không lưu URL; link hết hạn trước `expiresAt` 2 phút (`paymentLinkExpiresAt`), quá hạn VNPay hiện trang lỗi riêng và **không quay về FE**. Quá `paymentLinkExpiresAt` thì gọi `retry-payment` lấy link mới; tải lại đơn khi tab FE được focus lại (`visibilitychange`) | Spec 8.2 (6A-6, P6-27); API 3.3 |
| 5 | Đồng hồ đếm ngược tự tính từ giờ tạo đơn | Luôn đọc `expiresAt` / `approvalExpiresAt` từ BE (hạn bị rút còn 5 phút sau thanh toán thất bại, được gia hạn khi `retry-payment`) | Spec 8.2 |
| 6 | "Hôm nay" theo UTC (`new Date().toISOString()`): 00:00–06:59 giờ VN ra ngày hôm trước | `getTodayVN()` theo `Asia/Ho_Chi_Minh`; cộng/trừ ngày trên chuỗi `yyyy-MM-dd`; gửi ngày lên BE dạng `yyyy-MM-dd`, không gửi lại chuỗi `dd/MM/yyyy` | Spec 8.1 (T-7, T-13) |
| 7 | `new Date("05/10/2026 07:00:00")` hiểu là 10/05 (kiểu Mỹ) | Chuỗi giờ BE trả chỉ đọc qua `parseBackendDate` / `formatDateTime` trong `src/shared/utils/date.ts`; đồng hồ đếm ngược dùng `+07:00`, không phụ thuộc múi giờ máy | Spec 8.1 (T-8, R-6) |
| 8 | Xử lý lỗi bằng cách dò chuỗi `message` | Rẽ nhánh theo `code` (envelope `{ success, code, message, data, errors }`). `PAYMENT_HOLD_EXPIRED` có hai câu (hết hạn giữ chỗ / còn dưới 3 phút), cùng một mã | API Mục 5; spec 8.2 (6A-6) |
| 9 | Tự suy "ai hủy" từ `cancelReason`, hoặc hiện tên nhân viên cho khách | Đọc `cancelSource` (`CUSTOMER`, `LINK`, `STAFF`, `SYSTEM`); màn nhân viên hiện tên ở `cancelledByName` (`null` mà `STAFF` thì "Nhân viên"); màn khách chỉ hiện "Bạn đã hủy" / "Chi nhánh đã hủy" / "Hệ thống tự hủy" (BE luôn trả tên `null` cho khách). Đơn hủy trước Phase 6 có `cancelSource` nhưng `cancelReason` là `null`. `cancelReason` chỉ dùng cho nhãn lý do. Thời điểm hủy đọc từ `cancelledAt` (giờ VN, qua `parseBackendDate`), cả khách và nhân viên. SignalR `BookingCancelled` không mang các trường này: tải lại đơn | Spec 8.2, 8.4 (P6-31); API 2.2 |
| 10 | Đồng hồ chờ duyệt về 0 thì tự hiện "đã hủy" | Job hủy trong vòng 1 phút sau hạn: hiện "Đã hết thời gian chờ duyệt. Đơn sẽ được hủy tự động và bạn không bị trừ tiền." (không hiện "đang chờ xử lý"), tải lại đơn ngay lúc về 0 và khi nhận `BookingExpired` / `BookingCancelled` của đơn đó, rồi thêm tối đa 2 lần sau 30 giây và 70 giây (job hủy của BE chạy mỗi phút) | Spec 8.2 (6A-5) |
| 11 | Giả định `NEED_APPROVAL` luôn vào hàng chờ | Hạn duyệt đã qua lúc BE nhận ⇒ BE trả `PENDING` cọc 100 % (`FULL_PAYMENT_FALLBACK`). Luôn rẽ nhánh theo `status` | Spec 8.2 (P6-24) |
| 12 | Hộp thoại duyệt gặp 503 rồi người dùng sửa nội dung trước khi thử lại | Giữ hộp thoại, nút "Thử lại" gửi lại **đúng** nội dung cũ; 409 `APPROVAL_EXPIRED` ⇒ đóng hộp thoại, tải lại hàng chờ | Spec 8.3 |
| 13 | Nút hủy của khách vẫn hiện khi đã tới giờ chơi | Ẩn từ giờ bắt đầu (tính bằng `+07:00`); BE trả `BOOKING_ALREADY_STARTED` nếu vẫn gọi | Spec 8.2 (P6-23) |
| 14 | Xem trước tiền hoàn tính trên `finalTotal` | Tính trên số đã trả (`depositAmount` khi `PAID_ONLINE`, đơn online cũ `depositAmount = null` thì `finalTotal`; 0 khi chưa trả) | Spec 8.2; V4 |
| 15 | Hiện `depositAmount` là "đã cọc" cho đơn chưa trả | `remainingAmount = finalTotal − depositAmount` kể cả khi chưa trả; "đã cọc" chỉ khi `paymentStatus` khác `UNPAID` | API 2.2; V3 |
| 16 | Sửa type FE theo trí nhớ hoặc theo response một lần gọi | Theo danh sách khóa ở API 2.2 / 3.1 / 3.6 (khóa `null` vẫn có mặt); test `HttpDepositDtoJsonTests` của BE khóa đúng danh sách này | API 2.2, 3.1, 3.6; FE-03 |
| 17 | Lấy cả chuỗi `bookingDate` (`"dd/MM/yyyy 07:00:00"`) làm thời điểm, hoặc so `bookingDate` với "hôm nay" theo giờ máy | Phần giờ `07:00:00` là sản phẩm phụ của converter, không phải giờ chơi: chỉ lấy `dd/MM/yyyy`, ghép `startTime` (`HH:mm:ss`) thành mốc `+07:00`; so ngày bằng `getTodayVN()` | Mục 7 (quy ước JSON) |
| 18 | Gửi `depositRate = percent / 100` bằng số thực rồi tin BE làm tròn | BE **từ chối** (không làm tròn) tỷ lệ quá 4 chữ số thập phân: nhập 7,15 % thì `7.15 / 100` trong JS là `0.07150000000000001` (57,7 % ⇒ `0.5770000000000001`) ⇒ 400 `VALIDATION_ERROR`. Đổi qua số nguyên như 4.5: `Math.round(7.15 * 100) / 10000` = `0.0715` (đã thử bằng Node 08/11) | Mục 7 (công thức) |
| 19 | Đếm độ dài lý do bằng `reason.length` | BE đếm code point (emoji tính 1, `reason.length` tính 2) ⇒ dùng `[...reason].length` | Mục 7 (công thức) |
| 20 | Cho kéo chọn giờ dài tùy ý, hoặc gửi mốc lẻ (VD 18:15) khi tự dựng request | BE từ chối 400 `VALIDATION_ERROR` (P6-61), câu ở `errors.Courts`. Giới hạn 12 giờ ở lưới giờ, mốc luôn lấy từ ô 30 phút; hiện câu trong `errors` | Mục 7; V6 |
| 21 | Hiện tỷ lệ cọc bằng `Math.round(depositRate * 100)` | Tỷ lệ có tới 4 chữ số thập phân (Manager nhập 7,15 % ⇒ `0.0715`): làm tròn tới số nguyên ra "7%", lệch với số tiền. Hiện tối đa 2 chữ số thập phân | Mục 7; V3 |
| 22 | Đọc mã lỗi hay giá trị enum theo trí nhớ (`PAYMENT_TIMEOUT`, `MANUAL`, `BOOKING_ALREADY_NO_SHOW`…) | Chỉ dùng mã có trong `SmashCourt-BE/Common/ErrorCodes.cs` và enum ở Mục 7; gõ tham số bằng type union để `tsc` bắt mã sai | V2, V7 |

## 9. CI/CD của FE

- `.github/workflows/ci.yml`: `npm ci` ⇒ `lint` ⇒ `npx tsc --noEmit -p .` ⇒ **`npm test`** (unit test `node:test`, từ 21/11) ⇒ `build` cho mọi push / pull request vào `master`, `develop`. V11 thêm bước Playwright trên mock.
- **Chỉ push `master`** (CI đạt) mới triển khai lên Vercel production (job `deploy-production`); `develop` chỉ chạy CI.
- Việc của chủ repo FE (một lần, kiểm lại trước V14): Environment `production` trong Settings › Environments có secrets `VERCEL_TOKEN`, `VERCEL_ORG_ID`, `VERCEL_PROJECT_ID`; trong Vercel tắt tự triển khai theo Git (Project Settings › Git) để chỉ còn đường qua CI. Chưa đặt secrets thì push `master` vẫn chạy CI, riêng bước triển khai báo lỗi.
- Biến `NEXT_PUBLIC_API_BASE_URL` (địa chỉ gốc BE, không có `/api`) của bản production khai trong Vercel (Project Settings › Environment Variables), không lấy từ file `.env` trên máy.
- FE trên Vercel gọi BE qua ngrok gói miễn phí: mọi request phải có header `ngrok-skip-browser-warning: true` (V1).
- Chạy local: một file `.env` duy nhất, khối BE local đang bật, khối ngrok để dạng comment, tự đổi tay.

## 10. Hỏi ai, sửa ở đâu

- Hợp đồng API thiếu hoặc mơ hồ: hỏi người giữ BE; nếu phải đổi, sửa DEPOSIT_APPROVAL_API và code BE trước rồi FE theo sau (không tự đoán trường).
- Quyết định nghiệp vụ mới trong lúc làm FE: ghi vào spec Phase 6 (mã P6-xx kế tiếp) để hai bên cùng thấy.
- Lỗi BE phát hiện khi làm FE: báo kèm request/response (không kèm token, mật khẩu, khóa VNPay).
- Xong một việc ở Mục 4: đánh dấu trong commit message (`fix(booking): ... (V4)`) để người giữ BE cập nhật bảng.
