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
| 4 | [`docs/research/E2E_TEST_SPECIFICATION.md`](../docs/research/E2E_TEST_SPECIFICATION.md) | Mục 2.2 (E-STAGING; MSW ở Mục 2.1 đã bỏ, P6-69), Mục 5 (E2E-01…25) | Kịch bản Playwright (việc F17) |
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

**Tiến độ 02/12/2026:** nhóm 1 đã commit (BE `f57004e`, FE `f8c0f3c`) và thử tự động T1…T13 (Mục 4.4). Sau lượt thử, trên cây làm việc FE (chưa commit): **F20 xong** (hook dùng toast chung; bỏ 5 toast "… thành công" của hook vì BE đã gửi sự kiện SignalR cho nhóm chi nhánh ở check-in, check-out / thu tiền, hủy, hoàn tiền và `NotificationDispatcher` đã toast câu có mã đơn; giữ toast sẽ ra hai toast cho một thao tác, nên khi thành công màn hình giữ y như trước, chỉ thêm toast lỗi); **làm tròn tiền xem trước khớp BE (P6-62)**: thêm `src/shared/utils/money.ts` (`roundVnd` = `MoneyHelper.RoundVnd`, nửa đồng ra xa số 0; `percentOf` tính phần trăm bằng phần vạn nguyên vì phần trăm của BE là `numeric(5,2)`, tránh lỗi số thực của JS ở mốc nửa đồng, VD `10500 × 4,1 %` JS ra 430, BE ra 431), dùng ở giảm giá hạng (`useDiscountCalculation`, `useLoyaltyAndPromotions`, `WalkInBookingWorkspace`), khuyến mãi (`promotion.api.ts` `calculateDiscountAmount`, cùng thứ tự với `PromotionHelper`: tính ⇒ áp trần ⇒ kẹp `[0, số tiền]` ⇒ làm tròn), tiền hoàn xem trước (`calculateRefundInfo`); nhãn % cọc của khách (trang kết quả, chi tiết lịch sử) dùng `formatDepositPercent` nên tỷ lệ lẻ hiện "7.15%" thay vì "7%". Test: `src/tests/shared/utils/money.test.ts` (bộ số lấy từ test BE `MoneyHelperTests`, `CancellationPolicyTests`, `PromotionHelperTests` + ba ca số thực) và ca `calculateRefundInfo` trong `bookingStatus.test.ts`; `npm test` 410/410, `tsc`, lint 0 lỗi, build đạt; thử lại T6, T6b và ca mới T14 trên trình duyệt đều đạt (Mục 4.4). Còn lại: F9…F18, F21, F22.

**Tiến độ 03/12/2026:** **mọi việc tính năng FE đã xong** (trên cây làm việc FE, chưa commit): F9 (unit test `formatDepositPercent`, `getStaffDepositSummary`, `getPaidAmountForRefund`), F10 (badge số đơn chờ duyệt trên menu Quản lý / Chủ, hook `usePendingApprovalCount`, tối đa "99+"), F11 (hook đếm ngược dùng chung `useSecondsRemaining` cho trang kết quả, thẻ / chi tiết lịch sử, hàng chờ duyệt), F13 (trang `/payment/error`), F14 (trang kết quả không toast nữa, chỉ tải lại; toast do `NotificationDispatcher`), F15 (bỏ `BookingForm`, `useCreateBooking` không còn ai dùng; gửi `bookingCode` khi lọc), F21 (ô tìm kiếm đồng bộ với prop chỉ khi prop đổi), F22 (`authRefresh` của RoleGuard / trang chủ dùng chung lời gọi refresh một-lần của `apiClient`). F12 đã xong cùng F19 (nhóm 1). F16 bỏ theo P6-69 (02/12): không dựng MSW; F17 (Playwright E2E-01…E2E-25 trên E-STAGING) là việc test còn lại, không còn chặn Gate M6. Kiểm: `tsc` đạt, `npm test` 427/427, lint 0 lỗi, `npm run build` đạt; thử trên trình duyệt (Mục 4.4, bảng nhóm 2) đều đạt. Còn lại: F17 (test) và F18 (phát hành).

**Phát hiện khi thử F22 (BE, có từ trước, chưa sửa):** `/api/auth/refresh` giới hạn 10 lần / phút **theo IP** (`[EnableRateLimiting("sensitive")]`, lúc refresh chưa có token nên không chia theo người dùng). Nhiều nhân viên sau cùng một NAT, hoặc bấm F5 liên tục, có thể nhận 429 và bị đẩy về trang đăng nhập. Lượt thử tự động gặp đúng lỗi này (mọi tab chung 127.0.0.1) nên phải giãn nhịp tải lại. Không thuộc phạm vi FE; cần quyết định riêng nếu muốn đổi (ví dụ chia theo cookie refresh).

Số dòng tại `c391291`, có thể xê dịch. **P1** = người dùng thấy sai hoặc sai tiền, làm trước; **P2** = điều kiện Gate M6 / phát hành; **P3** = nên làm trước feature freeze 06/12.

### 4.1. Bảng việc (28 việc; F20…F22 thêm 02/12 sau lượt thử 4.4; F23…F26 thêm 05/12 sau E2E nhóm B; F27, F28 thêm 05/12 sau E2E nhóm C; 05/12 còn F17, F18)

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
| F9 | P2 — **xong 03/12** | Unit test cho phần đã làm (V3, V4, V5) | Chưa có file test nào cho `getStaffDepositSummary`, `formatDepositPercent` (`shared/utils/bookingStatus.ts`), `getPaidAmountForRefund`, `calculateRefundInfo` (`customer/utils/bookingStatus.ts`), `resolveRetryPaymentError` | Ca: `UNPAID` / `PARTIALLY_PAID` / `PAID`, `FULL_PAYMENT_FALLBACK`, tỷ lệ `0.0715` ⇒ "7.15%"; chính sách không theo thứ tự, mốc biên, chưa trả tiền, giờ VN (`describeEachTimeZone`); mỗi `code` của retry một ca | `npm test` có các ca mới, chạy dưới 4 múi giờ |
| F10 | P2 — **xong 03/12** | Badge số đơn chờ duyệt trên menu (V9) | `layouts/manager/navigation/manager.navigation.ts`, `layouts/owner/navigation/owner.navigation.ts`: chưa có badge | Badge = `totalItems` của `GET /api/bookings/pending-approval?pageSize=1`; tải lại khi nhận `PendingApprovalQueueChanged`, khi SignalR kết nối lại và khi tab được mở lại | Hai tab: khách đặt đơn cần duyệt ⇒ badge Manager tăng; duyệt xong ⇒ giảm |
| F11 | P3 — **xong 03/12** | Gộp đồng hồ đếm ngược (V12) | Ba bản tự viết: `booking-result/BookingResultPage.tsx` (khoảng 140–175), `booking-history/BookingCard.tsx` (36–46), `booking-approval/shared/components/PendingApprovalTable.tsx` | Một hook dùng chung đọc `expiresAt` / `approvalExpiresAt` qua `parseBackendDateVN`, có callback khi về 0 (dùng cho F12) | Ba màn dùng chung hook, unit test hàm tính giây còn lại |
| F12 | P3 — **xong 01–02/12 cùng F19** | Đếm ngược về 0 không tải lại đơn; đơn miễn cọc hiện "Cọc phải trả 0 đ" | `BookingResultPage.tsx`: về 0 chỉ hiện câu "Đơn sẽ tự động hủy", không tải lại nên trạng thái cũ còn tới khi đổi tab. `shared/utils/bookingStatus.ts` `getStaffDepositSummary`: đơn `CONFIRMED` cọc 0 % (TADSS (a′), Quản lý duyệt 0 %) có `depositSource` ⇒ hiện "Cọc phải trả 0 đ" | Về 0 ⇒ tải lại đơn sau vài giây (job hủy chạy theo chu kỳ, tải lại thêm một lần nếu vẫn `PENDING`). Cọc 0 ⇒ "Không thu cọc, thu toàn bộ tại quầy" | Unit test `getStaffDepositSummary` với cọc 0 |
| F13 | P3 — **xong 03/12** | BE chuyển về `/payment/error` khi callback VNPay lỗi, FE không có trang này (404) | BE `Controllers/PaymentController.cs` (khoảng dòng 138); FE chỉ có `app/(customer)/payment/result` | Thêm trang `app/(customer)/payment/error` ("Không đọc được kết quả thanh toán, vui lòng xem Lịch sử đặt sân") | Mở `/payment/error` thấy trang, có nút về lịch sử |
| F14 | P3 — **xong 03/12** | Duyệt xong khách nhận hai toast cùng lúc | `features/notifications/NotificationDispatcher.tsx` (176–198) toast cho khách; `BookingResultPage.tsx` (117–123) toast thêm lần nữa | Trang kết quả chỉ tải lại đơn, không toast (dispatcher đã toast) | Duyệt một đơn: khách thấy một toast |
| F15 | P3 — **xong 03/12** | Lọc theo mã đơn không gửi lên BE; mã chết | `src/api/booking.api.ts` `appendBookingListParams`: có `query.bookingCode` trong type nhưng không gửi (BE `BookingListQuery.BookingCode` có hỗ trợ). `customer/components/shared/BookingForm.tsx` + `customer/hooks/useCreateBooking.ts` không màn nào dùng | Gửi `bookingCode`; xóa `BookingForm`, `useCreateBooking` và export của chúng | Tìm theo mã đơn ở màn quản lý ra đúng đơn; `tsc` đạt sau khi xóa |
| F16 | P2 — **bỏ 02/12 (P6-69)** | MSW (V10) | `package.json` chưa có MSW | Cài MSW, handler chép từ ví dụ JSON của `DEPOSIT_APPROVAL_API` và Mục 7; đủ ca Mục 6.1 (kể cả 409 mới của `retry-payment`); bật bằng biến môi trường riêng, mặc định tắt, bản build production không nạp MSW | `npm run dev` với biến bật chạy được mọi màn Phase 6 không cần BE |
| F17 | P2 — **việc test còn lại, Phase 7 (T7.3)** | Playwright E2E-01…E2E-25 (V11; từ 02/12, P6-69, không còn là điều kiện Gate M6) | Chưa có | Kịch bản ở `E2E_TEST_SPECIFICATION` Mục 5 (E2E-15…E2E-25 thêm 02/12); môi trường và cách chạy theo P6-70 (03/12): FE production Vercel + bản deploy, IPN giả có chữ ký, không MSW; plan [PHASE6_PLAN_6B-F17_PLAYWRIGHT_E2E.md](PHASE6_PLAN_6B-F17_PLAYWRIGHT_E2E.md); lệnh `npm run test:e2e` | 14 kịch bản đạt trên CI |
| F18 | **P1 (cuối)** | Phát hành lên Vercel (V14) | `master` FE vẫn `426e680` (31/10): production chưa có màn Phase 6, bản sửa C1 và lỗi giờ; production trỏ vào BE Phase 6 thì đơn `CONFIRMED` không có `paymentUrl` mở ra trang hỏng | Xong F1…F8 ⇒ người giữ repo tạo pull request `develop` → `master` (CI đạt mới triển khai) | Vercel production chạy bản mới, đặt một đơn thử qua ngrok |
| F19 | **P1** | Hiển thị các hạn thời gian chưa đúng / thiếu (người dùng thấy "30 phút" khi thử 30/11) | Hạn thật (BE `appsettings.json` `BookingPayment`, `TadssConfig`; TADSS `Tadss:Approval`): đặt xong phải trả cọc **10 phút** (thanh toán lại kéo tối đa **15 phút** từ lúc đặt); **chờ Quản lý duyệt 30 phút** (`approvalExpiresAt`, TADSS `Approval:WindowMinutes`); sau khi duyệt phải trả cọc **15 phút**, không quá giờ chơi (`ApprovedPaymentWindowMinutes`); link VNPay hết trước hạn thanh toán **2 phút**; thanh toán thất bại rút hạn còn tối đa **5 phút**. FE không ghi cứng số phút nào, mọi đồng hồ đọc `expiresAt` / `approvalExpiresAt` của BE (đúng). Chỗ sai / thiếu: (a) `BookingResultPage.tsx` khi hạn duyệt về 0 hiện "Đang chờ xử lý..." trong khi BE sẽ hủy đơn `APPROVAL_EXPIRED` (khách chưa bị trừ tiền); (b) `BookingDetailDrawer.tsx` (403–410) và `court/staff/components/BookingDetailModal.tsx` (300–305) vẫn hiện "Thời hạn duyệt cọc" sau khi đơn đã được duyệt / từ chối (mục hiện theo `approvalReasons`), dễ đọc nhầm thành hạn trả cọc; (c) hai màn nhân viên **không hiện hạn thanh toán** (`expiresAt`) của đơn `PENDING`; (d) lịch sử đặt sân của khách (`BookingCard`, `BookingDetailModal`) không hiện hạn chờ duyệt của đơn `PENDING_APPROVAL` | (a) về 0 ⇒ câu "Đã hết thời gian duyệt, đơn sẽ được hủy và bạn không bị trừ tiền" + tải lại đơn (cùng F12); (b) "Thời hạn duyệt cọc" chỉ hiện khi `PENDING_APPROVAL`, sau đó đổi thành "Kết quả duyệt" (không kèm giờ hạn); (c) đơn `PENDING` hiện "Hạn thanh toán cọc: {expiresAt}"; (d) đơn `PENDING_APPROVAL` hiện "Chờ chi nhánh duyệt đến {approvalExpiresAt}" (dùng hook đếm ngược F11). Mọi giờ đọc qua `parseBackendDateVN` / `formatDateTime` | Unit test hàm chọn nhãn / câu theo trạng thái và thời điểm (dưới 4 múi giờ); thử tay một đơn chờ duyệt: màn khách và màn nhân viên hiện đúng hạn 30 phút, duyệt xong hiện hạn trả cọc 15 phút |
| F20 | **P1** (phần còn thiếu của F4) — **xong 02/12** | Toast của màn đặt sân nhân viên không bao giờ hiện | `shared/hooks/useBookingManagement.ts` (32): `useToast()` cục bộ, trả `toast` ra ngoài nhưng `shared/pages/BookingManagementBase.tsx` (105–125) không lấy và không vẽ. Mọi toast của hook (câu lỗi BE của F4, "Hủy đơn đặt thành công", "Xác nhận hoàn tiền thành công"…) bị mất; phần tải lại của F4 vẫn chạy | Hook gọi `useGlobalToast()` (trang đã dùng) thay cho `useToast()`, giữ tông `warning` của `resolveStaffActionError`; không toast khi thành công (toast SignalR đã có, tránh hai toast) | Thử lại T6, T6b ở 4.4: tab 2 thấy toast đúng câu BE ("Không thể hủy đơn ở trạng thái này", "Đơn không ở trạng thái chờ hoàn tiền") |
| F21 | P2 — **xong 03/12** | Ô tìm kiếm ở "Đặt sân của tôi" (khách) không nhận chữ | `customer/components/booking-history/BookingFilters.tsx` (69–78): effect đồng bộ ô với `activeFilters.customerKeyword` chạy sau mỗi phím gõ (phụ thuộc cả `searchValue`) nên đặt ô về giá trị cũ trước khi debounce 400 ms đẩy lên; lọc qua URL `?search=` vẫn chạy | Effect chỉ chạy khi giá trị prop đổi (so với giá trị prop lần trước bằng `useRef`), không phụ thuộc `searchValue` | Gõ mã đơn vào ô ⇒ danh sách lọc đúng đơn |
| F22 | P2 — **xong 03/12** | F5 ở màn nhân viên / chủ / quản lý có lúc đẩy về trang đăng nhập | `features/auth/components/RoleGuard.tsx` (58) gọi `authRefresh()` riêng, không dùng chung lời gọi `refreshAccessToken` một-lần của `api/core/apiClient.ts` (100–122). Khi tải lại trang, hai lời gọi `/api/auth/refresh` cùng một refresh token chạy song song, BE xoay token nên lời gọi sau nhận 401 `TOKEN_INVALID` (thấy 02/12 với `npm run dev`; React StrictMode chạy effect hai lần; bản production chưa kiểm) | RoleGuard dùng chung lời gọi refresh một-lần với `apiClient` (xuất hàm hoặc chuyển vào `api/core`) | Tải lại `/staff/bookings` nhiều lần liền không bị đăng xuất; BE log không có `TOKEN_INVALID` |
| F23 | **P1** — **xong 05/12** (P6-75) | Mạng chập chờn lúc tải lại trang (F5, mở tab mới) thì bị đăng xuất dù phiên còn hạn | `features/auth/components/RoleGuard.tsx` (70–74): mọi lỗi khi refresh rơi vào một `catch` xóa phiên + về `/auth/login`; `api/core/apiClient.ts` `refreshAccessToken`, `authProtectedFetch`, `api/upload.api.ts` (bản refresh riêng, chạy song song với bản chung) và `layouts/customer/components/HomeGateClient.tsx` cũng xóa phiên với mọi lỗi. Thấy ở E2E nhóm B 04/12 khi Wi-Fi rớt | `isSessionEndedError` (`api/core/apiError.ts`): chỉ 401 của BE là hết phiên (BE trả 401 cho mọi ca: không có / hết hạn / thu hồi refresh token, tài khoản khóa hoặc không còn); lỗi mạng, 429, 5xx giữ phiên. RoleGuard hiện "Không kết nối được máy chủ" + nút "Thử lại", tự thử lại khi trình duyệt báo có mạng; `upload.api.ts` dùng chung `refreshAccessToken` | Unit test `src/tests/api/core/apiError.test.ts` (12 ca); thử trên bản build (refresh giả lỗi mạng ⇒ màn thử lại, phiên còn; bấm "Thử lại" / có mạng lại ⇒ vào trang; refresh 401 ⇒ về đăng nhập, phiên bị xóa) |
| F24 | P2 — **xong 05/12** (P6-75) | Tải đầy đủ đường dẫn của vai trò khác (VD nhân viên dán link `/manager/booking-approvals`) thì bị đăng xuất | `RoleGuard.tsx` (62–63): sau refresh, sai vai trò ⇒ `throw` ⇒ `catch` xóa phiên + `/auth/login`; nhánh còn token trong bộ nhớ (45–48) lại về `/` — hai nhánh xử lý khác nhau | Sai vai trò sau refresh ⇒ về `/` như nhánh còn token, không xóa phiên; trang chủ tự chuyển tới trang của vai trò. Quyền vẫn do BE chặn (403, E2E-08) | Thử trên bản build: nhân viên mở `/manager/booking-approvals` ⇒ về `/staff`, phiên còn. Sau khi phát hành (F18) siết E2E-08 chỉ nhận `/` |
| F25 | P3 — **xong 05/12** | Nhãn của `Input` / `Textarea` dùng chung không gắn với ô (bấm nhãn không vào ô, trình đọc màn hình không đọc tên ô, test không tìm theo nhãn được) | `shared/components/ui/Input.tsx`, `Textarea.tsx`: `<label>` không có `htmlFor`, ô không có `id` | `useId()` (giữ `id` truyền vào nếu có) + `htmlFor`; ô lý do của `ConfirmationDialog` cũng gắn nhãn | Thử trên bản build: `getByLabel` tìm và nhập được ô "Tên chương trình" (Input), "Mô tả (tùy chọn)" (Textarea) |
| F26 | P3 — **xong 05/12** | Hộp thoại dùng chung không được nhận là hộp thoại | `shared/components/ui/Modal.tsx`, `ConfirmationDialog.tsx`: chỉ là `div`, thiếu `role`, `aria-modal`, tên | `Modal`: `role="dialog"`, `aria-modal="true"`, `aria-labelledby` trỏ tiêu đề; `ConfirmationDialog`: `role="alertdialog"` tương tự | Thử trên bản build: `getByRole("dialog", { name: "Tạo khuyến mãi mới" })` tìm được, `aria-modal="true"` |
| F27 | **P1 (tiền)** — **xong 05/12** (P6-76) | Hộp hủy của khách báo sai số tiền hoàn khi hủy còn 2–12 giờ trước giờ chơi (E2E-16: còn 2,7 giờ, đã cọc 45.000 đ, FE báo "Không được hoàn tiền", BE sẽ hoàn 50 % = 22.500 đ) | `api/cancel-policy.api.ts` `fetchCancelPolicies` gọi `fetch` thẳng, thiếu header `ngrok-skip-browser-warning` mà client chung (`api/core/apiClient.ts` `authFetch`) tự gắn ⇒ ngrok trả trang cảnh báo HTML không có CORS, trình duyệt chặn; `customer/hooks/useCancelPolicies.ts` khi lỗi tự điền bốn mốc viết cứng (24 h 100 %, 12 h 50 %, 6 h 25 %, 0 h 0 %) khác chính sách thật (24 h 100 %, 2 h 50 %, 0 h 0 %). Trang chính sách hủy của Staff, Manager, Owner và trang xem trước cho khách cũng không tải được trên production | `fetchCancelPolicies` đi qua `authFetch` (có header ngrok, cùng cách đọc envelope và lỗi như mọi API khác); bỏ mốc viết cứng, lỗi ⇒ danh sách rỗng ⇒ màn hủy hiện câu có sẵn "Không thể tải chính sách hoàn tiền để xem trước…" | Unit test `src/tests/api/cancel-policy.api.test.ts` (4 ca: header ngrok, sắp mốc, lỗi không tự điền, rỗng); thử trên FE local trỏ BE qua ngrok: hộp hủy đơn còn 2,7 giờ hiện 50 % / 22.500 đ, chặn API ⇒ câu không xem trước được, ba trang chính sách Staff / Manager / Owner hiện đủ 3 mốc, không còn lỗi CORS; chạy lại E2E-16 sau F18 |
| F28 | P2 — **xong 05/12** (P6-77) | Nút "Xác nhận đến" không tự hiện khi tới giờ check-in nếu nhân viên mở đơn từ trước (E2E-09 lượt 3 nhóm C: mở 13:32, giờ chơi 14:00, tới 13:45 vẫn không có nút); quá cửa sổ nút vẫn còn | `shared/utils/bookingRules.ts` `canCheckIn` dùng `new Date()` lúc vẽ; `shared/components/management/BookingDetailDrawer.tsx`, `BookingTableView.tsx` không vẽ lại theo giờ | `canCheckIn(booking, now)`; hook `shared/hooks/useNow.ts` (30 giây) cho ngăn chi tiết và cột thao tác của bảng | Unit test `src/tests/features/booking/shared/utils/bookingRules.test.ts` (13 ca × 4 múi giờ: mốc 13:44:59 / 13:45:00 / 14:15:00 / 14:15:01, trạng thái, đơn không sân); thử trên FE local với đồng hồ giả: mở đơn trước cửa sổ không có nút, tua tới mở cửa sổ + 31 giây nút tự hiện ở ngăn và bảng (không tải lại trang), tua qua đóng cửa sổ nút tự ẩn |

### 4.2. Thứ tự

1. **Sửa sai (P1):** F1 (BE trước, rồi FE) ⇒ F2 ⇒ F3, F5, F6 (thanh toán lại) ⇒ F19 (hạn thời gian) ⇒ F4 ⇒ F7, F8.
2. **Test cho phần đã có và vừa sửa:** F9 cùng test của từng việc ở bước 1.
3. **Tính năng còn thiếu:** F10, F11 + F12, F13, F14, F15.
4. **Gate M6 và phát hành:** ~~F16~~ (bỏ, P6-69) ⇒ F18 (PR `develop` → `master`, Vercel production) ⇒ F17 (Playwright trên E-STAGING, Phase 7).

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

### 4.4. Kịch bản thử tay nhóm 1 (F1…F8, F19; ghi 01/12/2026)

Thử trên FE chạy local (`npm run dev`, `NEXT_PUBLIC_API_BASE_URL` trỏ BE **đã có `pendingRefundAmount`**: BE chạy local từ `develop` sau commit, hoặc bản deploy sau khi CD đưa BE mới lên). FE chạy trên BE cũ thì T1 hiện lại số sai (cách tính cũ). Cần: một tài khoản khách, một nhân viên và một Quản lý cùng chi nhánh; VNPay sandbox (IPN phải tới được BE, tức BE qua ngrok, như khi thử luồng cọc trên deploy); cờ TADSS bật cho các ca chờ duyệt. "Hai tab" = hai cửa sổ ẩn danh khác nhau đăng nhập cùng hoặc khác tài khoản.

Rút ngắn chờ (chỉ trên DB thử, không làm trên `main`): hạn duyệt `UPDATE bookings SET approval_expires_at = now() + interval '1 minute' WHERE booking_code = '<mã>';` hạn trả cọc `UPDATE invoices SET expires_at = now() + interval '1 minute' FROM bookings b WHERE b.id = invoices.booking_id AND b.booking_code = '<mã>';` (và `slot_locks.expires_at` cùng giá trị). Job hủy của BE chạy mỗi phút.

| # | Việc | Chuẩn bị | Thao tác | Đúng khi thấy |
| :---: | :---: | :--- | :--- | :--- |
| T1 | F1 | Đơn đã trả cọc bằng link **mới**, còn link **cũ** chưa trả (đặt sân ⇒ ở trang kết quả mở link VNPay nhưng chưa trả ⇒ vào Lịch sử bấm "Thanh toán lại" lấy link mới ⇒ trả link mới) | Nhân viên hủy đơn ⇒ vào "Chờ hoàn tiền" xác nhận ⇒ quay lại tab VNPay của **link cũ** trả nốt (IPN về sau khi đã hoàn) ⇒ mở lại "Chờ hoàn tiền" | Đơn hiện lại với **"Cần hoàn" = khoản mới** (không phải tổng hai khoản) và dòng "Đã hoàn trước đó" = khoản cũ; hộp xác nhận ghi "Xác nhận đã hoàn {khoản mới} bằng tiền mặt…"; chi tiết đơn phía khách tách "Đã hoàn" / "Đang chờ hoàn tại chi nhánh" |
| T1b | F1 (ca thường) | Đơn đã trả cọc | Nhân viên hủy ⇒ "Chờ hoàn tiền" ⇒ Xác nhận | Trước xác nhận: "Cần hoàn" = số hoàn theo chính sách, không có dòng "Đã hoàn trước đó". Sau xác nhận: đơn rời danh sách; chi tiết nhân viên "Số tiền hoàn lại", khách thấy "Đã hoàn" |
| T2 | F2 | Đơn đã trả cọc, giờ chơi còn xa | Khách mở chi tiết đơn ⇒ Hủy (xem hộp xác nhận) ⇒ hủy xong mở lại chi tiết | Cả hai chỗ ghi "Vui lòng đến chi nhánh {tên chi nhánh} để nhận tiền hoàn bằng tiền mặt."; **không** còn "3-5 ngày làm việc" |
| T3 | F3 | Đơn vừa đặt, đang ở trang kết quả, còn `PENDING` | Mở tab 2 (cùng khách) ⇒ Lịch sử ⇒ hủy đơn đó ⇒ quay về tab 1 bấm "Thanh toán cọc ngay" | Toast "Trạng thái đơn đã thay đổi…", trang hiện đơn đã hủy; **không** mở VNPay bằng link cũ |
| T3b | F3 | Như T3 nhưng không hủy | Bấm "Thanh toán cọc ngay" lần 1 (mở VNPay, bấm Hủy giao dịch để quay về) ⇒ bấm lại | Lần sau BE cấp link mới (URL VNPay đổi `vnp_TxnRef`) khi link cũ còn dưới 60 giây hoặc đơn đã có lần thất bại; không kẹt ở trang lỗi VNPay |
| T4 | F5 | Đơn `PENDING`, mở chi tiết ở tab 1 (đừng đóng) | Tab 2 trả cọc thành công ⇒ tab 1 bấm "Thanh toán lại" | Toast hiện **câu của BE** "Chỉ có thể thanh toán lại cho đơn đang chờ thanh toán", chi tiết tự tải lại thành "Đã thanh toán"; **không** bảo "hết hạn, vui lòng đặt lại" |
| T4b | F5 (trang kết quả VNPay) | Trả cọc thất bại (bấm "Hủy giao dịch" ở VNPay) ⇒ đang ở trang "Thanh toán thất bại" | Tab 2 trả cọc thành công bằng Lịch sử ⇒ tab 1 bấm "Thanh toán lại" | Toast câu của BE rồi tự chuyển sang trang kết quả đơn (hiện đã thanh toán), không đứng mãi ở trang thất bại |
| T5 | F6 | Như T4, nhưng thay vì trả tiền thì tab 2 **hủy** đơn | Tab 1 bấm "Thanh toán lại" | Toast câu của BE, chi tiết và danh sách tự tải lại thành đã hủy; mở một đơn khác không còn thấy thông báo lỗi của đơn trước |
| T6 | F4 | Hai tab nhân viên cùng mở một đơn `CONFIRMED` / `PAID_ONLINE` | Tab 1 hủy ⇒ tab 2 (chưa tải lại) bấm Hủy | Tab 2 thấy toast **câu của BE** (VD "Không thể hủy đơn ở trạng thái này" / "Đơn đã được xử lý bởi người khác"), danh sách và chi tiết tự cập nhật thành đã hủy; không còn câu chung "Hủy đơn đặt thất bại" |
| T6b | F4 (xác nhận hoàn) | Một đơn chờ hoàn; hai tab nhân viên mở "Chờ hoàn tiền" | Tab 1 xác nhận ⇒ tab 2 xác nhận cùng đơn | Tab 2 thấy câu của BE, đơn biến khỏi danh sách tab 2; không có dấu hiệu "thành công" giả |
| T7 | F7 | Có các đơn hủy do: khách, nhân viên, hết hạn thanh toán, Quản lý từ chối, hết hạn duyệt | Mở chi tiết từng đơn bằng tài khoản **nhân viên**, rồi bằng tài khoản **khách** (đơn của khách đó) | Nhân viên: "Khách hủy", "Nhân viên hủy", "Hết hạn thanh toán", "Quản lý từ chối", "Hết hạn duyệt (Quản lý chưa duyệt kịp)" — **không** có chữ "bạn". Khách vẫn thấy câu cũ ("Bạn đã hủy", "Chi nhánh chưa xác nhận kịp, bạn chưa bị trừ tiền"…) |
| T8 | F8 | — | Không có màn hình (hàm `withRetry` chưa được gọi ở đâu) | Chỉ kiểm bằng unit test (`npm test`) |
| T9 | F19 (b), (c) | Đặt một đơn ra **chờ duyệt** | Nhân viên mở chi tiết đơn ⇒ Quản lý duyệt 30 % ⇒ nhân viên mở lại chi tiết | Trước duyệt: có "Thời hạn duyệt cọc" (~30 phút sau lúc đặt). Sau duyệt: **mất** dòng hạn duyệt, xuất hiện "Hạn thanh toán cọc" (~15 phút sau lúc duyệt). Đơn đặt xong trả cọc ngay: nhân viên thấy "Hạn thanh toán cọc" (~10 phút) |
| T10 | F19 (d) | Đơn chờ duyệt | Khách vào Lịch sử: xem thẻ đơn và chi tiết | Khối "Đang chờ chi nhánh duyệt": "Chờ chi nhánh duyệt mức cọc, hạn {giờ}; bạn chưa bị trừ tiền"; chi tiết có nút Hủy đơn |
| T11 | F19 (a) | Đơn chờ duyệt, rút hạn duyệt còn 1 phút (SQL ở trên) | Khách mở trang kết quả của đơn (`/bookings/result?bookingId=…`) và chờ | Đồng hồ về 0 ⇒ câu "Đã hết thời gian chờ duyệt. Đơn sẽ được hủy tự động và bạn không bị trừ tiền." (không còn "Đang chờ xử lý..."); trong khoảng **≤ 70 giây** trang tự chuyển sang đã hủy, lý do hết hạn duyệt (không cần bấm F5) |
| T11b | F19 (a) | Đơn chờ trả cọc, rút hạn trả cọc còn 1 phút | Ở trang kết quả, chờ | Về 0 ⇒ "Thời gian thanh toán cọc đã hết…", trong ≤ 70 giây tự chuyển sang đã hủy |
| T12 | F19 (a2) | Đơn chờ duyệt, rút hạn duyệt còn 1 phút | Quản lý mở hàng chờ duyệt và chờ | Ô đếm ngược về 0 ⇒ "Đã hết hạn duyệt" (không còn "Đang chờ xử lý..."); sau khi job hủy, đơn biến khỏi hàng chờ (trang tự tải lại, tối đa ~1 phút) |
| T13 | F19 (e) | Đơn chờ duyệt | Quản lý duyệt **0 %** ⇒ nhân viên mở chi tiết | Mục cọc hiện "Không thu cọc, thu toàn bộ tại quầy", **không** hiện "Cọc phải trả 0 đ" |
| T14 | Làm tròn / nhãn % (P6-62, thêm 02/12) | Đơn chờ duyệt | Quản lý duyệt **7,15 %** ⇒ khách mở trang kết quả đơn và chi tiết trong Lịch sử | Cả hai chỗ ghi "Tiền cọc (7.15%)" (không phải "7%"), số tiền cọc trùng `depositAmount` của BE |

Ghi kết quả từng ca (đạt / không đạt, ảnh nếu lỗi) vào bảng này hoặc `TADSS-Runtime/tests/manual-results.yaml` nếu cần đưa lên dashboard "Kiểm thử". Ca không đạt ⇒ ghi lại bước, tài khoản, mã đơn để sửa.

**Kết quả chạy 02/12/2026 (Claude, tự động):** FE local (`develop` `f8c0f3c`, `npm run dev`) + BE local (`develop` `f57004e`, cờ TADSS bật, SMTP trỏ cổng chết nên không gửi thư) + TADSS local, DB Neon tadss-dev, chi nhánh SmashCourt Thủ Đức; trình duyệt Chrome điều khiển bằng Playwright (Python, ngoài repo); thanh toán giả bằng IPN và trang quay về có chữ ký đúng (thay trang VNPay, như `SignedIpnQuery` của test BE), đơn chờ duyệt bằng 2 sân VIP × 3 giờ (≥ 2 triệu), Quản lý duyệt bằng tài khoản OWNER thử (mọi chi nhánh đã có Quản lý). Bốn tài khoản thử `fetest-*@smashcourt.test` đã khóa (`INACTIVE`) và mọi đơn thử đã đóng (hủy / hoàn xong, không còn giữ sân) sau lượt chạy.

| # | Kết quả | Ghi chú |
| :---: | :---: | :--- |
| T1 | Đạt | "Cần hoàn" = khoản mới, "Đã hoàn trước đó" = khoản cũ, hộp xác nhận ghi đúng số; khách thấy tách "Đã hoàn" / "Đang chờ hoàn tại chi nhánh" |
| T1b | Đạt | |
| T2 | Đạt | Hộp xác nhận và chi tiết sau hủy: "Vui lòng đến chi nhánh SmashCourt Thủ Đức để nhận tiền hoàn bằng tiền mặt." |
| T3 | Đạt | Toast "Trạng thái đơn đã thay đổi…", không mở VNPay |
| T3b | Đạt | Lần sau `vnp_TxnRef` đổi; trang quay về của mã 24 ghi "Bạn đã hủy giao dịch" |
| T4 | Đạt | Câu BE, chi tiết và thẻ trong danh sách thành "Đã cọc" |
| T4b | Đạt | Câu BE rồi tự sang `/bookings/result` |
| T5 | Đạt | Mở đơn khác không còn lỗi cũ |
| T6 | Đạt (lượt lại 02/12 tối, sau F20) | Lượt đầu không đạt một phần: BE trả 400 "Không thể hủy đơn ở trạng thái này", tab 2 tự cập nhật nhưng **không có toast nào** (F20). Lượt lại: tab 2 hiện toast đúng câu BE, không còn "Hủy đơn đặt thất bại", chi tiết tự thành chờ hoàn; tab 1 đúng một toast ("Booking #… đã được yêu cầu hủy" của SignalR) |
| T6b | Đạt (lượt lại 02/12 tối, sau F20) | Lượt đầu không đạt một phần: BE trả 400 "Đơn không ở trạng thái chờ hoàn tiền", đơn biến khỏi danh sách tab 2 nhưng **không có toast câu BE** (F20). Lượt lại: tab 1 đúng một toast ("Hoàn tiền thành công cho booking #… - Số tiền: …" của SignalR); tab 2 hiện toast "Đơn không ở trạng thái chờ hoàn tiền", không có toast thành công giả (toast "Hoàn tiền thành công cho booking…" ở tab 2 là thông báo SignalR về thao tác của tab 1) |
| T7 | Đạt | Đủ 5 lý do ở cả hai phía |
| T8 | Đạt | `npm test` 370/370 |
| T9 | Đạt | Trước duyệt "Thời hạn duyệt cọc"; sau duyệt 30 % chỉ còn "Hạn thanh toán cọc" |
| T10 | Đạt | |
| T11 | Đạt | Về 0 hiện câu hết thời gian chờ duyệt; job hủy sau 31 giây, trang đổi ngay (SignalR) sang "Đơn đặt sân đã bị hủy — Chi nhánh chưa xác nhận kịp, bạn chưa bị trừ tiền" |
| T11b | Đạt | Job sau 19 giây, trang đổi ngay |
| T12 | Đạt | "Đã hết hạn duyệt", đơn rời hàng chờ 9 giây sau khi về 0 |
| T13 | Đạt | |
| T14 | Đạt (02/12 tối) | Duyệt 7,15 % đơn 2.160.000 đ: trang kết quả và chi tiết lịch sử ghi "Tiền cọc (7.15%)", 154.440 đ như BE |

Lỗi mới lộ ra khi chạy (ngoài phạm vi nhóm 1, đã đưa vào bảng 4.1): F20 (toast màn nhân viên, đã sửa và thử lại đạt), F21 (ô tìm kiếm lịch sử khách), F22 (F5 bị đăng xuất). Cần thử tay thêm với VNPay sandbox thật: T1, T3b, T4b (lượt tự động thay trang VNPay bằng lời báo giả).

**Kết quả thử nhóm 2 (Claude, tự động, đêm 02/12 sang 03/12):** cùng môi trường như trên, FE là cây làm việc sau nhóm 2.

| Việc | Kết quả | Ghi chú |
| :---: | :---: | :--- |
| F10 | Đạt | Đặt đơn chờ duyệt ⇒ badge "Duyệt cọc" trên menu tăng 1 → 2 không cần tải lại trang; từ chối ⇒ về 1 |
| F13 | Đạt | `/payment/error` hiện "Chưa đọc được kết quả thanh toán"; hai nút tới `/bookings/new` và `/bookings` |
| F14 | Đạt | Duyệt xong khách thấy đúng một toast ("Booking #… đã được duyệt. Vui lòng thanh toán tiền cọc."); trang tự sang chờ thanh toán cọc |
| F21 | Đạt | Gõ mã đơn: ô giữ nguyên chữ, danh sách còn đúng đơn đó; xóa ô ⇒ danh sách đầy lại |
| F21b (03/12) | Đạt | Hai lỗi có từ trước, cùng luồng tìm kiếm, sửa 03/12: (1) bấm nút xóa bộ lọc (X) sau khi tìm từng lọc lại theo từ cũ rồi mới xóa (`BookingFilters` đẩy từ khóa cũ còn trong debounce lên bộ lọc), nay chỉ đẩy khi chữ trong ô đổi; (2) `BookingHistoryList` ghi URL bằng khóa `customerKeyword` nhưng chỉ đọc `search` ⇒ F5 sau khi tìm mất từ khóa, link `?search=` bị xóa từ khóa ngay sau lần tải đầu, nay đọc cả hai. Thử ba đường (gõ, mở bằng `?search=`, F5 sau khi gõ): lọc đúng, sau khi xóa không còn lời gọi nào kèm từ cũ, ô vẫn trống |
| F22 | Đạt | Nhân viên, Chủ, Quản lý: tải lại 5 lần liền vẫn ở trang, mỗi lần đúng một lời gọi `/api/auth/refresh` (200) |
| Hồi quy | Đạt | Chạy lại T2…T6, T6b, T9…T14 sau nhóm 2: đều đạt; T6, T6b mỗi tab đúng một toast. T11b chờ trang về 0 thật (đồng hồ DB Neon lệch máy vài giây) |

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

> **Bỏ 02/12/2026 (P6-69):** không dựng MSW; danh sách ca dưới đây dùng làm dữ liệu cần dựng trên E-STAGING cho F17.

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
| Tiền hoàn | Mỗi Payment `SUCCESS`: `round((amount − refundedAmount) × % / 100)`, nửa đồng làm tròn lên (P6-62, `MoneyHelper.RoundVnd`), cộng lại (`QuoteRefund`) | Xem trước = `roundVnd(percentOf(sốĐãTrả, %))` (`src/shared/utils/money.ts`, từ 02/12) với số đã trả ở V4; chỉ lệch khi đơn có nhiều Payment thành công (BE làm tròn từng Payment rồi cộng); số thật là số BE ghi |
| Làm tròn tiền, giá nhập (P6-62) | Mọi số tiền là số đồng nguyên; mọi chỗ đổi phần trăm / tỷ lệ ra tiền (tiền sân theo tỷ lệ khung giờ, giảm giá hạng, khuyến mãi, cọc, hoàn) làm tròn về đồng, nửa đồng làm tròn lên (`MoneyHelper.RoundVnd`). Giá sân (`slots[i].weekdayPrice`, `weekendPrice`) và giá dịch vụ (`defaultPrice`, `price`) có phần lẻ ⇒ 400 `VALIDATION_ERROR`, câu "… phải là số đồng nguyên" ở khóa của trường (VD `errors["Slots[1].WeekdayPrice"]`) | Tính trước bằng `roundVnd` + `percentOf` ở `src/shared/utils/money.ts` (từ 02/12; `Math.round(x * % / 100)` cũ lệch 1 đ ở mốc nửa đồng vì số thực JS, VD 10.500 × 4,1 %); số tiền hiển thị lấy từ BE (`finalTotal`, `depositAmount`, `remainingAmount`, `/api/prices/calculate`). Ô nhập giá chỉ nhận số nguyên (`step="1"`), lỗi BE hiện theo khóa `errors` |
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
