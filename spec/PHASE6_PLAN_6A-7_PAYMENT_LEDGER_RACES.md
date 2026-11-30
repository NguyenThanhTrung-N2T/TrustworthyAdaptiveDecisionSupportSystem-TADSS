# Gói 6A-7: Bốn lỗi đua làm lệch sổ tiền (L1, L2, L3, L3b) và luật sổ cái trong SC6

**Mục tiêu:** sau gói này, không còn thứ tự request nào làm BE **thu tiền mà không ghi khoản hoàn**, **hoàn thiếu**, **bỏ sót khoản hoàn** hay **ghi đè trạng thái thanh toán**; bộ kiểm SC6 (sau mỗi test HTTP, lượt staging, job 10 phút trên bản deploy) bắt được cả bốn lỗi nếu chúng quay lại.

**Phạm vi:** chỉ `SmashCourt-BE` (mã, test, **một cột DB mới** `bookings.cancel_refund_percent` kèm script cho Neon và DB bản deploy) và tài liệu ở `TADSS-Runtime` (spec, methodology, bản dump schema). **TADSS không đổi mã. FE không đổi mã** (mục 0.5). Quyết định: P6-68 ở [`PHASE6_DESIGN_SPEC.md`](PHASE6_DESIGN_SPEC.md).

**Nguồn:** bốn lỗi do phép thử G1 của phần phân tích đề tài khóa luận tìm ra ([`KHOA_LUAN_PHAN_TICH_DE_TAI.md`](../docs/planning/KHOA_LUAN_PHAN_TICH_DE_TAI.md) Mục 1.1). Đã đọc lại mã `develop` `398595d` ngày 29/11: **cả bốn vẫn còn**, nguyên nhân đúng như tài liệu đó. Bằng chứng chạy thật cũ (`%TEMP%\kl_bang_chung\`: test tái hiện, bản vá thử) **đã mất** (file bị xóa 22:56 ngày 28/11, chỉ còn thư mục rỗng) nên test tái hiện viết lại trong gói này.

**Test (danh mục, thêm vào methodology ở Task 11):** BE-IT-28 (L1, gồm chốt chặn ở repository), BE-IT-29 (L2), BE-IT-30 (L3), BE-IT-31 (L3b và hàm ghi mới), BE-IT-32 (tỷ lệ hoàn ghi lúc hủy, D7), BE-UT-15 (luật sổ cái SC6-8…SC6-15).

**Nhánh:** đề xuất `SmashCourt-BE` `fix/phase-6-ledger-races` tách từ `develop` (người dùng tạo); `TADSS-Runtime` `develop` (tài liệu).

**Trạng thái:** **xong và đã phát hành 30/11/2026** (BE `023699a`); code, test, tài liệu xong 30/11/2026 (mục Kết quả ở cuối; còn Task 12, 13 do người dùng). Plan bản 3 (30/11/2026): **người dùng đã duyệt D1…D7** (D3 tám điều, SC6-13 tính cả khoản hoàn đang chờ; D6 thêm role DB chỉ đọc; D7 chọn lưu tỷ lệ hoàn lúc hủy thay cho tính lại theo chính sách hiện hành). Bắt đầu từ test tái hiện L1 ⇒ L2 ⇒ L3 ⇒ L3b. Không cắt test hay bước kiểm dữ liệu để kịp ước lượng.

Bản 2 (30/11/2026): sửa theo bản review ngoài ngày 30/11 (mục 0.7). Review đồng ý D1, D2, D4, D5, D6 và hướng sửa L1…L3b; yêu cầu sửa D3 (luật sổ cái) cùng Task 8–10. Bản 2 viết lại D3 (thêm luật về **số tiền**, từ 4 thành 8 điều), thêm D7 (hoàn 0 % kiểm thế nào), làm chặt hàm ghi tiền hoàn và phạm vi kiểm dữ liệu deploy. **Chờ người dùng duyệt D3 (bản mới) và D7** trước khi chạy.

**Cách đọc mỗi task:** *Vấn đề* (chuyện gì xảy ra, theo từng bước thời gian) ⇒ *Giải pháp* ⇒ *Vì sao* (kèm phương án đã cân nhắc) ⇒ *Ảnh hưởng* (luồng nào đổi, luồng nào không) ⇒ *Kiểm* (test nào, đỏ trước khi sửa, xanh sau khi sửa).

---

## 0. Rà soát

### 0.1. Thuật ngữ dùng trong plan

| Từ | Nghĩa |
| :--- | :--- |
| Giao dịch 1, giao dịch 2 | Đặt online chạy hai transaction: (1) tạo đơn `PENDING`, hóa đơn **chưa có mức cọc**, slot lock; (2) sau khi TADSS trả lời, ghi mức cọc và tạo Payment + link VNPay (hoặc chuyển `PENDING_APPROVAL`, `CONFIRMED`, hủy). Giữa hai transaction là lúc BE chờ TADSS (khoảng 0,4 s, tối đa khoảng 1,6 s khi TADSS chậm: `TimeoutMs` 800 ms, thử lại một lần) |
| Link cũ, link mới | Mỗi lần "Thanh toán lại" (`retry-payment`) tạo một Payment mới và đánh `FAILED` Payment `PENDING` cũ, nhưng **khách vẫn trả được link cũ** tới khi link hết hạn ở VNPay (P6-27). Khi đó IPN của link cũ về sau và BE vẫn ghi nhận tiền (`TryMarkSuccessAsync` nhận mọi trạng thái khác `SUCCESS`) |
| Khóa dòng booking | `IBookingRepository.LockAsync` (`SELECT … FOR UPDATE`) hoặc câu cập nhật có điều kiện đầu tiên trên dòng booking. Quy ước BE: mọi luồng chạm đơn khóa dòng này **trước** Payment / Refund, nên hai luồng cùng đơn chạy nối tiếp |
| Đọc lại sau khóa | Đọc bằng `AsNoTracking` / projection **sau khi đã khóa**; đọc trước khóa hoặc đọc có track có thể trả dữ liệu cũ (CLAUDE.md của BE, N-38…N-42) |

### 0.2. Mã đã đọc (dòng tại `398595d`)

| Chỗ | Hiện trạng | Đúng / sai |
| :--- | :--- | :--- |
| `PaymentResultService.ApplySuccessAsync` (dòng 141–191) | Khóa booking **trước** khi ghi Payment `SUCCESS`; đơn đã hủy ⇒ tạo Refund 100 % và đưa về `CANCELLED_PENDING_REFUND`; đơn đã trả bằng link khác ⇒ "trả thêm", **không đổi trạng thái đơn** | Đúng, giữ nguyên |
| `BookingCancellationService.ExpireAsync` (job hết hạn, dòng 177–233) | Khóa rồi kiểm lại hạn; đơn chờ mà có Payment `SUCCESS` ⇒ bỏ qua và log Error mỗi lượt | Đúng, giữ nguyên (trạng thái đó là dữ liệu hỏng, gói này chặn nguồn gây ra nó: L1) |
| `BookingCancellationService.CancelAsync` (dòng 254–310), dùng cho khách, link email, nhân viên | **Tính tiền hoàn trước khi vào transaction và trước khi khóa** (dòng 261) | Sai: L2 |
| `PaymentService.RetryPaymentAsync` (dòng 54–140) | Chỉ kiểm `PENDING`, số tiền `DepositAmount ?? FinalTotal` (dòng 94) | Sai: L1 |
| `BookingRepository.ExtendPaymentWindowAsync` (dòng 1215) | Điều kiện chỉ `status = PENDING` | Sai: L1 |
| `BookingService.ConfirmRefundAsync` (dòng 1481–1540) | Đọc khoản hoàn `PENDING` **trước** transaction (dòng 1498); ghi Refund và Payment bằng `Update(entity)` (dòng 1520–1523) | Sai: L3, L3b |
| `BookingService` dòng 871, 1289, 1419, 1954 (cũng `Update(entity)`) | 1289, 1419 đọc hóa đơn **sau khóa** (N-39…N-42); 871, 1954 là đơn tại quầy vừa tạo, không có IPN | Đúng, **không sửa** (lỗi thật mới sửa) |
| `BookingInvariantRules` (SC6-1…SC6-7, PHU-2) | Không có điều nào về khớp thu và hoàn | Thiếu: thêm SC6-8…SC6-15 |

### 0.3. Quyết định đề xuất (chờ duyệt)

| # | Câu hỏi | Đề xuất | Phương án khác đã cân nhắc |
| :---: | :--- | :--- | :--- |
| **D1** | "Thanh toán lại" khi hóa đơn **chưa có mức cọc** | **Chặn**: 409 `CONFLICT` "Đơn đang được xử lý, vui lòng tải lại sau ít giây". Chặn ở cả service (kiểm trước) lẫn câu cập nhật có điều kiện (không lọt khi đua). Lý do: ngoài giao dịch 1 chỉ có lệnh **duyệt** đưa đơn về `PENDING` và lệnh đó ghi luôn mức cọc `MANAGER` (`BookingRepository` dòng 1088, 1103), nên "`PENDING` chưa có mức cọc" chỉ là (a) đang giữa hai giao dịch, hoặc (b) giao dịch 2 lỗi. Spec đã coi (b) là đơn dở dang do BE: Job-01 hủy `SYSTEM_CLEANUP`, không tính lỗi cho khách (spec 4.2, bảng lý do hủy). Chặn là đúng thiết kế đó | (i) Thu 100 % như hiện tại: chính là L1. (ii) `retry-payment` tự ghi mức cọc 100 % rồi giao dịch 2 thua: đổi kết quả của đơn khi TADSS vừa trả `NEED_APPROVAL` / `REJECTED`, sai nghiệp vụ |
| **D2** | Đơn online cũ (trước Phase 6) không có mức cọc | Bỏ nhánh `?? FinalTotal`: hiện **không thể còn** đơn `PENDING` online trước Phase 6 (hạn giữ chỗ tối đa 15 phút). Hai unit test đang khóa nhánh này (`PaymentServiceRetryDepositTests.BookingBeforePhase6_WithoutDeposit_ChargesTheTotal`, `PaymentServiceTests.Retry_OldBookingWithoutDeposit_ChargesTheTotalWithNewLink`) đổi thành "chưa có mức cọc ⇒ 409, không tạo Payment" | Giữ nhánh: giữ lại đúng đường của L1 |
| **D3** | Luật sổ cái của SC6 | **Đã duyệt (bản 3).** 8 điều, đối chiếu theo từng Payment bằng `PaymentId` (Task 9): về **trạng thái** SC6-8 khoản thu của đơn hủy thiếu khoản hoàn, SC6-9 đơn đã hoàn xong còn khoản hoàn chờ, SC6-10 đơn chưa xác nhận đã có tiền về, SC6-11 khoản hoàn trỏ tới Payment không `SUCCESS`, SC6-14 đơn chờ hoàn không còn khoản hoàn chờ; về **số tiền** SC6-12 `refunded_amount` khác tổng khoản hoàn `COMPLETED`, SC6-13 tổng **nghĩa vụ hoàn** (khoản `PENDING` + `COMPLETED`) hoặc `refunded_amount` vượt số đã thu, SC6-15 số tiền khoản hoàn khác đúng công thức BE dùng lúc tạo. SC6-12 và SC6-13 không thay nhau: SC6-12 đối chiếu số đã hoàn xong, SC6-13 chặn nghĩa vụ hoàn vượt thu kể cả khi chưa khoản nào xong (VD thu 200.000, hai khoản chờ 120.000 + 100.000). Ba đại lượng không trộn nghĩa: `Payment.Amount` (đã thu), `Refund.Amount` (khoản hoàn đã tạo), `Payment.RefundedAmount` (chỉ cộng khi nhân viên xác nhận hoàn xong) | Bản 1 chỉ có 4 điều về trạng thái: không bắt được hoàn thiếu hay hoàn vượt (review 30/11). Một điều "tổng thu trên đơn hủy = tổng hoàn": sai với hoàn một phần (50 %, 0 %) nên không dùng |
| **D4** | `PaymentRepository.UpdateAsync`, `RefundRepository.UpdateAsync` | **Gỡ** (chỉ `ConfirmRefundAsync` gọi), thay bằng hàm ghi đúng cột; không để lại cách ghi nguyên đối tượng trên Payment / Refund | Giữ hàm, chỉ đổi chỗ gọi: dễ có người dùng lại |
| **D5** | Thứ tự trong `CancelAsync` | Khóa booking **trước tiên** trong transaction, rồi mới đọc lại Payment, tính tiền hoàn, chọn trạng thái mới; câu cập nhật có điều kiện vẫn dùng trạng thái đã đọc lúc đầu (đơn đổi trạng thái ⇒ vẫn 409 như hiện tại) | Dùng trạng thái đọc lại sau khóa: đổi hành vi 409 đang có test khóa, không cần |
| **D6** | Dữ liệu cũ trên bản deploy có thể vi phạm luật mới | **Đã duyệt.** Kiểm **hai lần** bằng lượt kiểm staging trên DB bản deploy: trước deploy (Task 12) và ngay sau deploy (Task 13). Quét **toàn bộ lịch sử** (`SC6_FROM_UTC` = ngày bắt đầu dữ liệu) vì đơn hủy cũ có tiền chưa hoàn vẫn là nợ thật. Hai lớp chỉ đọc: (1) **role PostgreSQL riêng `sc6_audit` chỉ có `CONNECT` + `USAGE` + `SELECT`** (không phải owner, không phải superuser; người dùng tạo bằng lệnh ở Task 12); (2) phiên đặt `default_transaction_read_only=on`. Có vi phạm thì báo người dùng xử lý dữ liệu, **không** nới luật | Chỉ kiểm 30 ngày: bỏ sót đơn hủy lâu còn tiền chưa hoàn. Chỉ dựa vào `default_transaction_read_only`: tài khoản owner vẫn tắt được trong phiên (review 30/11) |
| **D7** | Đơn hủy có khoản thu mà không có khoản hoàn (hoàn 0 %): làm sao chứng minh 0 % là đúng | **Đã duyệt: lưu tỷ lệ hoàn thực tế lúc hủy.** Cột mới `bookings.cancel_refund_percent numeric(5,2) NULL` (CHECK 0…100; chỉ có giá trị ở đơn đã hủy), ghi **trong cùng transaction** của `CancelAsync` bằng đúng `quote.Percent` đã dùng để tạo khoản hoàn (Task 4a). Là snapshot của lần hủy đã commit: đơn chỉ hủy một lần (câu cập nhật có điều kiện chỉ đi từ trạng thái chưa hủy), không chỗ nào ghi đè. Chỉ `CancelAsync` (khách, link email, nhân viên) tính tiền hoàn theo chính sách nên chỉ đường này ghi cột; hủy do hệ thống / Manager / TADSS (hết hạn, từ chối) không tính theo chính sách và luôn hoàn 100 % nếu tiền về sau, nên để `NULL` và SC6-8 xét theo lý do hủy. SC6 đọc cột này, **không** đọc lại `cancel_policies`. Đơn hủy trước khi có cột (khách / nhân viên hủy, `NULL`) mà có khoản thu không khoản hoàn ⇒ **không kết luận được** (`INCONCLUSIVE`, không bao giờ tính là đạt; lượt kiểm staging có mục này thì trạng thái `INCONCLUSIVE`) | (i) Cho qua theo lý do hủy (bản 1): không chứng minh được. (ii) Tính lại theo chính sách hiện hành (bản 2): `cancel_policies` không có lịch sử và xóa được nên chỉ là kiểm hồi cứu có điều kiện, có thể báo nhầm hoặc bỏ sót (review 30/11). (iii) Tạo khoản hoàn 0 đ cho đơn hoàn 0 %: đổi màn hoàn tiền và trạng thái đơn, thay đổi nghiệp vụ |

### 0.4. Ngoài phạm vi

- Các chỗ `Update(entity)` không thuộc luồng tiền (giá, chi nhánh, điểm thành viên…): không phải lỗi đã chứng minh.
- Bộ lập lịch kiểm thử, oracle tổng quát, tác tử AI: phần của khóa luận, không làm ở Phase 6.
- R08 (lưới giờ SignalR lộ tên khách), chatbot nói sai chính sách hoàn tiền, Gemini thử lại khi hết hạn mức: việc riêng (nhóm D), làm sau.

### 0.5. Ảnh hưởng tới logic hiện có

| Luồng | Đổi gì | Vì sao không phá logic đúng |
| :--- | :--- | :--- |
| Đặt online (giao dịch 1, 2) | Không đổi | Chỉ `retry-payment` thêm điều kiện; giao dịch 2 vẫn là bên duy nhất ghi mức cọc lần đầu |
| `retry-payment` sau khi có mức cọc (TADSS, dự phòng 100 %, Manager duyệt) | Không đổi | Điều kiện mới luôn đúng ở các đơn này |
| `retry-payment` trong khoảng giữa hai giao dịch / đơn dở dang | 200 (thu 100 %) ⇒ **409** | FE đã xử lý 409 của `retry-payment` (tải lại đơn: handoff V5, `resolveRetryPaymentError`) ⇒ không đổi mã FE; sửa DEPOSIT_APPROVAL_API và handoff Mục 7 (Task 11) |
| Hủy (khách, link, nhân viên) | Thứ tự trong transaction: khóa ⇒ đọc lại Payment ⇒ tính hoàn; ghi thêm `cancel_refund_percent` cùng câu cập nhật hủy | Thêm một lần khóa dòng **trước** câu cập nhật vốn đã khóa cùng dòng ⇒ cùng thứ tự "booking trước Payment" với IPN, không sinh deadlock. Kết quả khác chỉ khi có IPN chen vào (chính là L2). Xem trước tiền hoàn (`GetCancelTokenInfo`) giữ nguyên |
| Job hết hạn thanh toán / duyệt | Không đổi | Đã khóa rồi kiểm lại |
| IPN thành công / thất bại | Không đổi | Đã khóa booking trước |
| Xác nhận hoàn tiền | Đọc khoản hoàn sau câu khóa; ghi bằng câu đúng cột | Số tiền, điểm thành viên, email tính trên danh sách đọc sau khóa (đủ khoản); IPN về sau xác nhận vẫn đưa đơn về `CANCELLED_PENDING_REFUND` như hiện tại (`MarkPendingRefundAsync` nhận `CANCELLED_REFUNDED`) |
| Báo cáo doanh thu (`ReportRepository` dòng 2015), trạng thái hóa đơn | Không đổi công thức | `refunded_amount` vẫn tăng đúng số hoàn, nay bằng câu cộng dồn trong DB |
| SC6 | Thêm 8 điều (SC6-8…15) | Chạy sau mỗi test HTTP: test nào đỏ vì điều mới phải xem là **lỗi thật** hay luật sai, không thêm `SkipInvariantCheckReason` cho qua. Đã tìm: chưa test HTTP nào cố ý để đơn chờ có tiền về (ca đó chỉ ở unit test, không chạy SC6). Dashboard "Lỗi dữ liệu đang có" và email lấy tên điều qua `InvariantRules.Titles` ⇒ tự có |
| TADSS | Không đổi | Không luồng nào ở đây gọi TADSS; job outcome đọc `cancel_reason` / `checked_in_at`, không đổi. Bản dump schema ở TADSS-Runtime cập nhật thêm một cột; truy vấn xuất dữ liệu đánh giá (`tools/evidence/sql/export_smashcourt_bookings.sql`) không đọc cột này, `verify-export.sh` chạy lại để chắc |
| DB | Thêm cột `bookings.cancel_refund_percent` | Cột cho phép `NULL`, không đổi dữ liệu cũ, không index; script chạy lại được (`ADD COLUMN IF NOT EXISTS`). **Phải áp lên DB trước khi image BE mới chạy** (BE mới ghi cột này khi hủy) |

### 0.6. Việc người dùng làm

1. ✅ Đã duyệt D1…D7 (30/11).
2. Tạo nhánh BE (đề xuất `fix/phase-6-ledger-races`).
3. Áp script `phase6_6a7_cancel_refund_percent.sql` lên Neon `tadss-dev` và DB bản deploy **trước** khi deploy BE mới (Task 4a, 13).
4. Task 12: tạo role chỉ đọc `sc6_audit` trên DB bản deploy (lệnh ở Task 12, mật khẩu do người dùng đặt, không qua chat), rồi cho phép chạy lượt kiểm SC6 trước và sau deploy (chuỗi kết nối đặt bằng biến môi trường lúc chạy, không ghi vào file).
5. Review, commit, push; CI deploy.

### 0.7. Bản review ngoài (30/11) và cách xử lý

Mỗi ý đã đối chiếu với mã `398595d` trước khi nhận.

| # | Ý review | Kiểm trên mã | Xử lý |
| :---: | :--- | :--- | :--- |
| R1 | SC6-8 chỉ bắt "thiếu khoản hoàn", không bắt hoàn thiếu (có khoản hoàn nhưng sai tiền) | Đúng. `Refund` có lưu `RefundPercent`; `refunded_amount` chỉ được `ConfirmRefundAsync` cộng (dòng 1522, nơi duy nhất) | Thêm SC6-12, SC6-13, SC6-15 (D3) |
| R2 | Không được cho qua chỉ vì lý do hủy là khách / nhân viên | Đúng một phần: khách được hoàn 50 % / 100 % thì đơn là `CANCELLED_PENDING_REFUND`, bản 1 đã buộc có khoản hoàn; `CANCELLED` chỉ khi tiền hoàn tính ra 0. Nhưng đúng là chưa chứng minh được 0 % đó; chính sách hủy không có lịch sử (`cancel_policies` chỉ `updated_at`, `DeleteAsync` có) | D7 (bản 3, người dùng chốt sau review lần 2): lưu tỷ lệ hoàn lúc hủy vào `bookings.cancel_refund_percent`; đơn cũ không có cột ⇒ `INCONCLUSIVE` |
| R3 | Phải kiểm theo từng Payment | Bản 1 đã viết theo từng Payment ("có Payment `SUCCESS` không có Refund nào") nhưng câu dễ đọc nhầm | Viết lại Task 9: mọi điều đối chiếu bằng `PaymentId` |
| R4 | Thiếu chiều ngược của SC6-9 (đơn chờ hoàn mà không còn khoản hoàn chờ) | Đúng; mã bảo đảm điều đó (đơn chỉ thành `CANCELLED_PENDING_REFUND` khi vừa tạo khoản hoàn > 0; xác nhận hoàn xong mọi khoản và đổi trạng thái trong cùng transaction) | Thêm SC6-14 |
| R5 | Test HTTP của L1 không chạm chốt chặn ở repository (service trả 409 trước) | Đúng | Task 2 thêm test hai phiên DB cho `ExtendPaymentWindowAsync` |
| R6 | Nêu rõ "số dòng bị ảnh hưởng khác 1 thì rollback" | Mã đã ném 409 khi câu cập nhật có điều kiện trả 0 dòng, cả ở hủy (`won`) lẫn xác nhận hoàn; ném trong `TransactionScope` là rollback | Ghi rõ ở Task 4, Task 7; hàm ghi mới cũng kiểm số dòng |
| R7 | Hàm cộng tiền hoàn cần điều kiện bảo vệ | Hợp lý | Task 7: chỉ cộng khi Payment `SUCCESS` và không vượt `amount`, đúng 1 dòng, không thì ném |
| R8 | Một Payment nhiều khoản hoàn | Luồng hiện tại tạo nhiều nhất một khoản hoàn mỗi Payment (đơn chỉ hủy một lần; IPN lần hai cùng Payment là "đã ghi nhận"), nhưng hàm ghi không được dựa vào điều đó | Task 7 cộng từng khoản, test một Payment hai khoản |
| R9 | Rà mọi chỗ ghi Payment / Refund | Đã rà, mục 0.8 | Đưa vào bảng kiểm trước khi merge |
| R10 | Snapshot thiếu `Refund.Amount` | Đúng | Task 8 thêm `Amount`, `RefundPercent` |
| R11 | Kiểm dữ liệu deploy 30 ngày là không đủ | Đúng; lượt kiểm staging lọc theo `created_at` / `updated_at` trong khoảng | D6: quét toàn bộ lịch sử (chỉ đổi `SC6_FROM_UTC`, không đổi mã), phiên chỉ đọc |
| R12 | Instance cũ còn chạy code lỗi trong lúc deploy | Không xảy ra: compose deploy đặt `container_name: smashcourt-be` cố định nên mỗi lúc chỉ có một container BE; CD tạo lại container (bản cũ dừng trước khi bản mới nhận request) | Task 13 kiểm lại revision của container sau deploy |
| R13 | Kiểm dữ liệu hai lần (trước, sau deploy) | Hợp lý: giữa lần kiểm đầu và lúc deploy, mã cũ vẫn chạy | D6, Task 12, 13 |
| R14 | L2 phải khẳng định từng khoản hoàn đúng `PaymentId` và số tiền, không chỉ tổng | Đúng | Task 3 |
| R15 | L3b: kiểm cột khác không đổi, cộng dồn nhiều lần | Đúng | Task 6, Task 7 |

### 0.8. Bảng kiểm: mọi chỗ ghi Payment / Refund đều khóa booking trước

Lập luận "không deadlock, không bỏ sót" của L2, L3 cần **mọi** chỗ ghi tuân thủ. Đã rà (`grep` các lệnh ghi Payment / Refund ở `Services`, `Jobs`, `Repositories`):

| Chỗ ghi | Khóa booking bằng | Đúng thứ tự |
| :--- | :--- | :--- |
| IPN thành công / thất bại (`PaymentResultService` dòng 110, 145, 157, 170) | `LockAsync` đầu transaction | ✅ |
| Thanh toán lại (`PaymentService` dòng 113–114) | `ExtendPaymentWindowAsync` (câu cập nhật dòng booking) | ✅ |
| Giao dịch 2 của đặt online (`BookingService` dòng 689) | `ApplyPaymentRequiredAsync` (câu cập nhật dòng booking) | ✅ |
| Hủy (`BookingCancellationService` dòng 281, 284) | Câu cập nhật dòng booking; sau gói này `LockAsync` đầu transaction | ✅ (L2 là lỗi đọc trước khóa, không phải lỗi thứ tự ghi) |
| Job hết hạn (`BookingCancellationService` dòng 223) | `LockAsync` | ✅ |
| Check-out (`BookingService` dòng 1115) | `UpdateWithStatusCheckAsync` (dòng 1088) | ✅ |
| Đơn tại quầy trả ngay (`BookingService` dòng 873) | Đơn vừa tạo trong cùng transaction, chưa ai thấy | ✅ |
| Xác nhận hoàn (`BookingService` dòng 1520–1523) | `UpdateWithStatusCheckAsync` | Thứ tự ghi đúng; **đọc** khoản hoàn trước khóa (L3), ghi nguyên đối tượng (L3b): sửa ở Task 7 |

Không có job nền hay màn thủ công nào khác ghi Payment / Refund. Thêm chỗ ghi mới sau này phải giữ thứ tự này (ghi vào CLAUDE.md của BE ở Task 11).

---

## Phần A — L1: "Thanh toán lại" trong khoảng giữa hai giao dịch

### Task 1 — Test tái hiện L1 (BE-IT-28), phải đỏ trên mã hiện tại

**Vấn đề (theo thời gian):**

| t | Đặt online (request 1) | Khách (request 2, tab khác hoặc bấm lại) |
| :---: | :--- | :--- |
| 0 | Giao dịch 1 commit: đơn `PENDING`, hóa đơn chưa có mức cọc, `expires_at` +10' | |
| 0–1,6 s | Đang chờ TADSS | `retry-payment`: đơn `PENDING` ⇒ qua mọi kiểm; số tiền = `FinalTotal` (100 %); tạo Payment + link |
| sau | TADSS trả `NEED_APPROVAL` ⇒ giao dịch 2: `PENDING ⇒ PENDING_APPROVAL` (không biết đã có Payment) | Trả link ⇒ IPN: đơn không còn `PENDING`, không phải đơn hủy ⇒ "trả thêm", Payment `SUCCESS` |
| sau nữa | (a) Manager **từ chối** ⇒ `RejectByManagerAsync` hủy `APPROVAL_REJECTED`, **không tạo Refund** ⇒ tiền thu mà không ai biết phải hoàn. (b) Không ai duyệt ⇒ job hết hạn duyệt thấy Payment `SUCCESS` ⇒ bỏ qua mỗi lượt ⇒ **đơn kẹt mãi, giữ sân** | |

**Cách dựng (HTTP test, PostgreSQL thật):** `TadssStub` trả `NEED_APPROVAL` có độ trễ 1,5 s (`WithDelay`), nâng `TadssConfig:TimeoutMs` cho test lên 5 000 (`SetSetting`) để không rơi vào dự phòng; gửi `POST /api/bookings/online` không chờ; đợi tới khi đơn có trong DB ở `PENDING` (đọc thẳng DB, hạn chờ 5 s); gọi `retry-payment` của cùng khách; đợi request 1 xong.

**Khẳng định (đúng sau khi sửa, đỏ trên mã hiện tại):** `retry-payment` trả **409 `CONFLICT`**; hóa đơn **không có Payment nào**; request 1 vẫn trả 201 `PENDING_APPROVAL` như không có gì xen vào; slot lock gia hạn tới hạn duyệt. **Ca đối chứng (phải xanh cả trước và sau):** cùng kịch bản nhưng TADSS trả `APPROVED` 30 % và `retry-payment` gọi **sau** khi request 1 xong ⇒ 200, số tiền = cọc 30 %, link mới.

Ghi lại log đỏ (số tiền 100 %, Payment tạo ra) vào mục Kết quả trước khi sửa.

### Task 2 — Sửa L1

**Giải pháp:**

1. `BookingRepository.ExtendPaymentWindowAsync`: điều kiện của câu cập nhật dòng booking thêm "hóa đơn của đơn đã có `deposit_source`" (`b.Status == PENDING && _context.Invoices.Any(i => i.BookingId == b.Id && i.DepositSource != null)`); không thỏa ⇒ `false` (như đơn vừa đổi trạng thái). Comment một dòng: chưa có mức cọc nghĩa là giao dịch 2 chưa chạy hoặc đã lỗi.
2. `PaymentService.RetryPaymentAsync`: sau kiểm `PENDING`, nếu `invoice.DepositSource == null` ⇒ 409 `CONFLICT` "Đơn đang được xử lý, vui lòng tải lại sau ít giây" (kiểm sớm cho câu báo rõ; câu cập nhật ở bước 1 là chốt chặn thật khi đua). Bỏ `?? invoice.FinalTotal` (D2): số tiền = `invoice.DepositAmount ?? throw new InvalidOperationException(...)` (đã có `DepositSource` thì phải có `DepositAmount`; thiếu là dữ liệu hỏng, không đoán số tiền; không dùng toán tử `!`).

**Vì sao điều kiện ở câu cập nhật vẫn đúng khi đua:** giao dịch 2 cập nhật dòng booking rồi hóa đơn trong cùng transaction; `retry-payment` cập nhật dòng booking (chờ khóa nếu giao dịch 2 đang giữ). Ở Read Committed, khi được khóa, PostgreSQL kiểm lại điều kiện trên **dòng booking mới**, còn truy vấn con trên hóa đơn có thể vẫn thấy bản cũ (chưa có mức cọc) ⇒ trả `false` ⇒ 409. Sai lệch chỉ có thể theo hướng **từ chối nhầm** (khách bấm lại sau ít giây là được), không bao giờ theo hướng tạo Payment khi chưa có mức cọc.

**Ảnh hưởng:** mục 0.5 dòng 1–3. Hai unit test của D2 đổi khẳng định.

**Kiểm (mỗi lớp chặn một test riêng, vì test HTTP chỉ chạm lớp service):**

| Test | Chứng minh |
| :--- | :--- |
| Unit `RetryPaymentAsync` | Chưa có mức cọc ⇒ 409 `CONFLICT`, không gọi `ExtendPaymentWindowAsync`, không tạo Payment; có `DepositSource` mà thiếu `DepositAmount` ⇒ `InvalidOperationException` |
| Integration `ExtendPaymentWindowAsync` (tuần tự) | `PENDING` chưa có mức cọc ⇒ `false`, `expires_at` và slot lock không đổi; `PENDING` có mức cọc ⇒ `true`, gia hạn đúng; không `PENDING` ⇒ `false` (giữ) |
| Integration `ExtendPaymentWindowAsync` (hai phiên DB, đua thật) | Phiên A mở transaction, chạy `ApplyPaymentRequiredAsync` (giao dịch 2) nhưng chưa commit; phiên B gọi `ExtendPaymentWindowAsync` (đứng chờ khóa, kiểm bằng `pg_blocking_pids`). (a) A commit ⇒ B trả `false` hoặc `true`, nhưng **nếu `true` thì hóa đơn đã có mức cọc** (không khẳng định cách PostgreSQL đánh giá lại truy vấn con, chỉ khẳng định bất biến); (b) A rollback ⇒ B trả `false`. Không ca nào tạo được hạn mới trên hóa đơn chưa có mức cọc |
| HTTP BE-IT-28 (Task 1) | Hành vi bên ngoài: 409, không Payment, đơn vẫn đi tiếp đúng nhánh |

---

## Phần B — L2: IPN của link cũ về đúng lúc đang hủy

### Task 3 — Test tái hiện L2 (BE-IT-29)

**Vấn đề (theo thời gian):** đơn đã trả cọc 200.000 đ bằng link mới (P2 `SUCCESS`, đơn `PAID_ONLINE`); link cũ P1 đã `FAILED` trong DB nhưng khách vẫn trả được ở VNPay.

| t | Khách hủy (trước giờ chơi, hoàn 100 %) | IPN của P1 (200.000 đ) |
| :---: | :--- | :--- |
| 1 | Nạp đơn, **tính tiền hoàn trên Payment đã nạp: chỉ P2** ⇒ hoàn 200.000 đ | |
| 2 | | Khóa booking, P1 ⇒ `SUCCESS`, đơn vẫn `PAID_ONLINE` ⇒ "trả thêm", commit |
| 3 | Vào transaction, câu cập nhật `PAID_ONLINE ⇒ CANCELLED_PENDING_REFUND` **thắng** (trạng thái không đổi) ⇒ tạo Refund cho P2 | |

Kết quả: thu 400.000 đ, chỉ hoàn 200.000 đ; P1 không có khoản hoàn. Comment ở dòng 260 ("câu cập nhật chỉ thắng khi trạng thái chưa đổi nên số tiền vẫn đúng") sai vì "trả thêm" không đổi trạng thái.

**Cách dựng:** đơn `PAID_ONLINE` có P2 `SUCCESS`, P1 `FAILED` (đặt, thanh toán lại, trả link mới qua IPN ký thật). `BookingRowLockGate.HoldAsync(bookingId)`; gửi IPN của P1 ⇒ `WaitForBlockedAsync(1)`; gửi lệnh hủy của khách ⇒ `WaitForBlockedAsync(2)` (mã hiện tại: lệnh hủy đã tính tiền hoàn rồi mới chờ ở câu cập nhật); nhả khóa (IPN xếp trước nên chạy trước).

**Khẳng định:** đơn `CANCELLED_PENDING_REFUND`; **đúng hai** Refund `PENDING`, **mỗi Payment một khoản**: khoản của P1 có `payment_id = P1`, 200.000 đ, `refund_percent` 100; khoản của P2 có `payment_id = P2`, 200.000 đ, 100 (khẳng định từng khoản, không chỉ tổng, để bắt lỗi gán nhầm Payment); email hủy ghi 400.000 đ; SC6 sạch. Mã hiện tại: một Refund 200.000 đ ⇒ đỏ (và SC6-8 báo khi Task 9 đã có). **Ca đối chứng:** hủy khi không có IPN nào xen vào ⇒ một Refund cho P2 (giữ như cũ); hoàn 50 % (hủy trong mốc 50 %) có IPN xen vào ⇒ hai Refund, mỗi khoản 50 % làm tròn theo `MoneyHelper.RoundVnd`.

### Task 4 — Sửa L2

**Giải pháp (`BookingCancellationService.CancelAsync`):** trong transaction, theo thứ tự:

1. `await _bookingRepo.LockAsync(booking.Id)` (mới, đầu tiên);
2. tiêu token hủy (như cũ);
3. đọc lại Payment `SUCCESS` của hóa đơn bằng `IPaymentRepository.GetSuccessfulByInvoiceAsync` (đã có, `AsNoTracking`); tính `quote` bằng `CancellationPolicy.QuoteRefund(policies, playStartUtc, now, payments)` và `newStatus` từ `quote.Amount`;
4. câu cập nhật có điều kiện với `previousStatus` đọc lúc đầu (D5, giữ 409 khi đơn đổi trạng thái), ghi thêm `cancel_refund_percent = quote.Percent` trong **cùng câu** (tham số mới `refundPercent` của `CancelWithStatusCheckAsync`, mặc định `null` để job hết hạn giữ nguyên; Task 4a);
5. phần còn lại như cũ; điều kiện trả lượt khuyến mãi dùng danh sách Payment vừa đọc (`POSTPAID || payments.Any()`), không dùng `booking.Invoice.Payments` đã nạp trước khóa. Tách `ShouldReleasePromotionUse` thành bản nhận `(PaymentTiming, IReadOnlyCollection<Payment>)` để dùng được danh sách mới (giữ hàm thuần ở `Services/Cancellation/CancellationPolicy`).

Sửa comment dòng 260 cho đúng ("tiền hoàn tính sau khi khóa vì IPN trả thêm không đổi trạng thái đơn").

**Số dòng bị ảnh hưởng:** câu cập nhật có điều kiện ở bước 4 trả 0 dòng (đơn đã đổi trạng thái) ⇒ ném 409 như hiện tại; ném bên trong `TransactionScope` ⇒ rollback cả việc tiêu token, không Refund nào được tạo.

**Vì sao không deadlock:** IPN, thanh toán lại, check-out, job đều khóa booking trước Payment (bảng kiểm 0.8); lệnh hủy nay cũng vậy (trước đây câu cập nhật dòng booking cũng là lệnh khóa đầu tiên, nên thứ tự không đổi, chỉ sớm hơn).

**Ảnh hưởng:** mục 0.5 dòng "Hủy". Unit test của `BookingCancellationService` đang dựng Payment qua `booking.Invoice.Payments` ⇒ thêm `Setup` cho `GetSuccessfulByInvoiceAsync` (cùng dữ liệu), khẳng định giữ nguyên.

**Kiểm:** BE-IT-29 xanh; toàn bộ test hủy hiện có (`CancellationFlowTests`, `PaymentCancellationTestBase` và các lớp con, `ConcurrencyRegressionTests`) xanh không sửa khẳng định.

### Task 4a — Ghi tỷ lệ hoàn lúc hủy (D7, BE-IT-32)

**Vấn đề:** đơn khách / nhân viên hủy được hoàn 0 % thì không có khoản hoàn nào, nên sau này không có dữ liệu chứng minh 0 % là đúng; `cancel_policies` không lưu lịch sử và xóa được.

**Giải pháp:**

1. Script `SmashCourt-BE/docs/database/phase6_6a7_cancel_refund_percent.sql` theo mẫu các script Phase 6 (đầu file: mục đích, nơi áp, cách chạy, kiểm sau khi áp bằng `schema_snapshot.py`, rollback): `ALTER TABLE public.bookings ADD COLUMN IF NOT EXISTS cancel_refund_percent numeric(5,2)`; `CONSTRAINT chk_bookings_cancel_refund_percent CHECK (cancel_refund_percent IS NULL OR (cancel_refund_percent >= 0 AND cancel_refund_percent <= 100 AND status IN ('CANCELLED','CANCELLED_PENDING_REFUND','CANCELLED_REFUNDED')))` (thêm ràng buộc qua khối `DO` kiểm tồn tại để chạy lại được). Rollback: bỏ ràng buộc rồi bỏ cột.
2. Cập nhật bản dump chuẩn `TADSS-Runtime/docs/database/schema_smashcourt.sql` và bản sao `SmashCourt-BE.Tests/TestData/Database/schema_smashcourt.sql` cùng nội dung (`SchemaCopySyncTests`); sau khi người dùng áp lên `tadss-dev`, kiểm bằng `python tools/database/schema_snapshot.py --target tadss-dev` ⇒ khớp bản trong repo.
3. Entity `Booking.CancelRefundPercent` (`decimal?`), ánh xạ cột trong `SmashCourtContext` theo cách các cột `cancel_*` hiện có.
4. `IBookingRepository.CancelWithStatusCheckAsync` thêm tham số `decimal? refundPercent = null`, ghi cột trong cùng `ExecuteUpdate`; `CancelAsync` truyền `quote.Percent`; job hết hạn, từ chối của Manager, TADSS từ chối không đổi (cột `NULL`).
5. Không đưa cột ra DTO (FE không cần; hợp đồng API không đổi).

**Kiểm (BE-IT-32, HTTP trên PostgreSQL thật):** khách hủy ở mốc hoàn **100 %**, **50 %**, **0 %** (sau giờ chơi hoặc mốc 0 %) ⇒ cột bằng đúng % và khớp `refund_percent` của mọi khoản hoàn tạo lúc hủy (0 % ⇒ không khoản hoàn); nhân viên hủy ⇒ ghi %; link email hủy ⇒ ghi %; job hết hạn thanh toán, hết hạn duyệt, Manager từ chối, TADSS từ chối ⇒ `NULL`; **sửa chính sách hủy sau khi hủy** (đổi mốc 0 % thành 50 %) ⇒ cột của đơn đã hủy không đổi và SC6 không báo vi phạm (SC6 không đọc chính sách); ràng buộc DB: ghi 101 hoặc ghi cho đơn chưa hủy ⇒ PostgreSQL từ chối.

---

## Phần C — L3 và L3b: IPN về muộn đúng lúc xác nhận hoàn tiền

### Task 5 — Test tái hiện L3 (BE-IT-30)

**Vấn đề (theo thời gian):** đơn đã hủy `CANCELLED_PENDING_REFUND`, có R2 (khoản hoàn của P2) `PENDING`; link cũ P1 `FAILED` nhưng khách vẫn trả được.

| t | Nhân viên xác nhận hoàn | IPN của P1 |
| :---: | :--- | :--- |
| 1 | | Khóa booking (chờ) |
| 2 | Nạp đơn; **đọc khoản hoàn `PENDING`: chỉ R2**; vào transaction, chờ khóa | |
| 3 | | P1 ⇒ `SUCCESS`; đơn đã hủy ⇒ tạo R1 (100 %) `PENDING`; đơn vẫn `CANCELLED_PENDING_REFUND`; commit |
| 4 | Câu cập nhật `CANCELLED_PENDING_REFUND ⇒ CANCELLED_REFUNDED` thắng; hoàn tất **chỉ R2** | |

Kết quả: đơn `CANCELLED_REFUNDED` còn R1 `PENDING`; không màn nào xử lý được (màn hoàn tiền chỉ nhận đơn `CANCELLED_PENDING_REFUND`).

**Cách dựng:** `BookingRowLockGate`: giữ khóa; gửi IPN P1 ⇒ `WaitForBlockedAsync(1)`; gửi xác nhận hoàn ⇒ `WaitForBlockedAsync(2)`; nhả.

**Khẳng định:** đơn `CANCELLED_REFUNDED`; **cả R1, R2 `COMPLETED`**; `refunded_amount` của P1, P2 bằng đúng số hoàn; email xác nhận ghi tổng hai khoản; SC6 sạch. Mã hiện tại: R1 còn `PENDING` ⇒ đỏ. **Ca đối chứng:** IPN về **sau** khi xác nhận xong ⇒ đơn quay về `CANCELLED_PENDING_REFUND` với R1 `PENDING` (hành vi hiện có, giữ); hai nhân viên cùng xác nhận ⇒ một người 409 (giữ).

### Task 6 — Test tái hiện L3b (BE-IT-31)

**Vấn đề:** `ConfirmRefundAsync` nạp đơn kèm mọi Payment của hóa đơn (EF track, P1 đang `FAILED`). Nếu IPN của P1 commit (P1 ⇒ `SUCCESS`, tạo R1) **sau lần nạp đó nhưng trước lần đọc khoản hoàn**, lần đọc khoản hoàn trả R1 kèm **đúng đối tượng P1 đã track từ trước** (EF không ghi đè giá trị của đối tượng đang track). `refund.Payment.RefundedAmount += …; _context.Payments.Update(P1)` đánh dấu **mọi cột** là đã sửa ⇒ ghi `status = FAILED` đè lên `SUCCESS`. Sổ: P1 `FAILED` mà đã hoàn tiền; "thu 200.000, hoàn 400.000" trong khi thực tế đã thu 400.000.

**Cách dựng:** HTTP không dựng được thứ tự này (cả hai lần đọc đều trước khóa, không có chỗ để chặn), nên thử **cơ chế** ở mức repository trên PostgreSQL thật (lớp `Integration/`, hai `DbContext`): phiên A nạp Payment P1 (`FAILED`, track) như `GetByIdWithDetailsAsync`; phiên B đánh P1 `SUCCESS` và tạo R1; phiên A đọc khoản hoàn `PENDING` như `GetPendingByBookingIdAsync` (Include Payment ⇒ nhận P1 cũ) rồi ghi. **Hai ca:** ghi bằng `UpdateAsync` cũ ⇒ P1 về `FAILED` (ghi lại log đỏ, rồi ca này bị xóa cùng hàm ở Task 7); ghi bằng hàm mới của Task 7 ⇒ P1 vẫn `SUCCESS`, `refunded_amount` tăng đúng, **mọi cột khác của P1** (`amount`, `transaction_ref`, `paid_at`, `method`, `invoice_id`) giữ đúng giá trị phiên B đã ghi.

### Task 7 — Sửa L3 và L3b

**Giải pháp (`BookingService.ConfirmRefundAsync`):**

1. Giữ kiểm quyền, trạng thái như cũ (ngoài transaction, để báo lỗi sớm).
2. Trong transaction: câu cập nhật có điều kiện `CANCELLED_PENDING_REFUND ⇒ CANCELLED_REFUNDED` (như cũ, là lệnh khóa dòng booking; 0 dòng ⇒ 409 như hiện tại, chưa ghi gì) **rồi mới** đọc khoản hoàn `PENDING` bằng hàm mới `IRefundRepository.GetPendingForBookingAsync` (`AsNoTracking`, projection `Id, PaymentId, Amount, RefundPercent`). Rỗng ⇒ ném 404 như cũ (rollback, đơn giữ trạng thái).
3. Ghi bằng hai hàm mới, không qua entity:
   - `IRefundRepository.CompletePendingAsync(ids, processedBy, processedAt)`: `ExecuteUpdate` `status = COMPLETED, processed_by, processed_at` với điều kiện `id ∈ ids AND status = PENDING`; số dòng khác `ids.Count` ⇒ `InvalidOperationException` (dữ liệu đổi dưới khóa là lỗi lập trình);
   - `IPaymentRepository.AddRefundedAmountAsync(paymentId, amount, now)`: `ExecuteUpdate` `refunded_amount = refunded_amount + amount, updated_at = now` (cộng trong DB, không đọc rồi ghi) với điều kiện `id = paymentId AND status = SUCCESS AND refunded_amount + amount <= amount`; khác đúng 1 dòng ⇒ `InvalidOperationException` (rollback cả lần xác nhận). Gọi **từng khoản hoàn một** (không gom theo Payment rồi chọn một khoản), nên một Payment có hai khoản hoàn được cộng đủ cả hai.
4. Số tiền email, % trừ điểm lấy từ danh sách đọc ở bước 2.
5. Gỡ `IPaymentRepository.UpdateAsync`, `IRefundRepository.UpdateAsync` (D4).

**Vì sao đủ:** đọc khoản hoàn sau khi đã giữ khóa dòng booking ⇒ IPN nào commit trước đều đã có khoản hoàn trong danh sách (L3); IPN nào tới sau phải chờ, thấy đơn `CANCELLED_REFUNDED` và đưa về `CANCELLED_PENDING_REFUND` như hiện tại. Ghi đúng cột ⇒ không cột nào khác của Payment bị ghi lại từ bản cũ (L3b).

**Ảnh hưởng:** mục 0.5 dòng "Xác nhận hoàn tiền". Unit test `BookingServiceRefundTests` (mock `UpdateAsync`) đổi sang các hàm mới.

**Kiểm:** BE-IT-30, BE-IT-31 xanh; test hoàn tiền hiện có xanh; integration test của hai hàm mới (PostgreSQL thật):

| Hàm | Ca |
| :--- | :--- |
| `AddRefundedAmountAsync` | Một Payment một khoản 50.000 ⇒ 50.000; **một Payment hai khoản** 50.000 + 50.000 (hai lần gọi) ⇒ 100.000; cộng tới đúng `amount` ⇒ được; vượt `amount` 1 đ ⇒ ném, `refunded_amount` không đổi; Payment `FAILED` ⇒ ném; sau khi cộng, `status` và các cột khác không đổi |
| `CompletePendingAsync` | Mọi id `PENDING` ⇒ `COMPLETED`, có `processed_by`, `processed_at`; một id đã `COMPLETED` trong danh sách ⇒ ném, không dòng nào đổi (rollback); khoản hoàn của đơn khác không bị chạm |
| `ConfirmRefundAsync` (HTTP) | Đơn hai Payment, mỗi Payment một khoản ⇒ cả hai `COMPLETED`, `refunded_amount` từng Payment đúng, email ghi tổng; hai nhân viên cùng xác nhận ⇒ một 409, tiền chỉ cộng một lần |

---

## Phần D — Luật sổ cái trong SC6

### Task 8 — Dữ liệu cho luật mới

`Models/ViewModels/BookingInvariantSnapshot`, thêm ở **cuối** record, mặc định `null` (tham số của record chỉ nhận hằng làm giá trị mặc định; luật coi `null` là rỗng, nên test đang dựng snapshot không phải sửa):

| Kiểu mới | Cột | Dùng cho |
| :--- | :--- | :--- |
| `InvariantPaymentRow` | `BookingId, PaymentId, Status, Amount, RefundedAmount` | SC6-8, 10, 11, 12, 13, 15 |
| `InvariantRefundRow` | `BookingId, RefundId, PaymentId, Status, Amount, RefundPercent` | SC6-8, 9, 11, 12, 13, 14, 15 |

`InvariantBookingRow` thêm `CancelledAt`, `CancelRefundPercent` (D7). SC6 **không** đọc `cancel_policies`. `Repositories/BookingInvariantRepository.LoadInSnapshotAsync`: hai câu đọc mới chạy trong **cùng** transaction `REPEATABLE READ` chỉ đọc (một snapshot), lọc theo hóa đơn của các đơn trong phạm vi; Payment đọc **mọi trạng thái** (SC6-11 cần thấy Payment không `SUCCESS` có khoản hoàn).

### Task 9 — Tám điều sổ cái (BE-UT-15)

Quy ước chung: mọi điều **đối chiếu theo từng Payment** bằng `PaymentId` (một đơn có thể có nhiều Payment vì link cũ vẫn trả được); mô tả vi phạm nêu mã đơn, id Payment / khoản hoàn và số tiền. Ba đại lượng không trộn nghĩa: `Payment.Amount` (đã thu), `Refund.Amount` (khoản hoàn đã tạo, `PENDING` hoặc `COMPLETED`), `Payment.RefundedAmount` (chỉ cộng khi nhân viên xác nhận hoàn xong). "Đơn hủy" = `GetCancelledStatuses()`.

| Mã | Tên cho người vận hành (`InvariantRules.Titles`) | Vi phạm khi | Vì sao mã đúng thì không bao giờ vi phạm | Bắt lỗi |
| :--- | :--- | :--- | :--- | :--- |
| **SC6-8** | Đơn đã hủy có khoản thu chưa có khoản hoàn | Với **từng** Payment `SUCCESS` của đơn hủy **không có khoản hoàn nào**: (a) đơn `CANCELLED_PENDING_REFUND` / `CANCELLED_REFUNDED`; (b) đơn `CANCELLED` do hệ thống / Manager / TADSS (`APPROVAL_REJECTED`, `APPROVAL_EXPIRED`, `POLICY_REJECTED`, `PAYMENT_EXPIRED`, `SYSTEM_CLEANUP`); (c) đơn `CANCELLED` do khách / nhân viên mà `cancel_refund_percent` > 0 (D7). Đơn `CANCELLED` do khách / nhân viên có `cancel_refund_percent` `NULL` (hủy trước khi có cột) ⇒ **không kết luận được**, không phải đạt | Hủy tạo một khoản hoàn cho mỗi Payment `SUCCESS` khi % > 0; đơn hủy do hệ thống chỉ từ trạng thái chưa có tiền, tiền về sau thì IPN tạo khoản hoàn 100 % | L2, L1 (a) |
| **SC6-9** | Đơn đã hoàn xong còn khoản hoàn đang chờ | Đơn `CANCELLED_REFUNDED` có khoản hoàn `PENDING` | Xác nhận hoàn xong mọi khoản và đổi trạng thái trong cùng transaction; IPN về sau đưa đơn về `CANCELLED_PENDING_REFUND` | L3 |
| **SC6-10** | Đơn chưa xác nhận đã có tiền về | Đơn `PENDING` / `PENDING_APPROVAL` có Payment `SUCCESS` | IPN đổi trạng thái đơn cùng transaction với Payment `SUCCESS` | L1 (b) |
| **SC6-11** | Khoản hoàn trỏ tới khoản thu không thành công | Khoản hoàn (mọi trạng thái) mà Payment của nó không `SUCCESS` | Khoản hoàn chỉ tạo cho Payment `SUCCESS`; không luồng nào đưa Payment `SUCCESS` về trạng thái khác (`FailPending…` chỉ chạm `PENDING`) | L3b |
| **SC6-12** | Số đã hoàn của khoản thu khác tổng khoản hoàn đã xong | Với từng Payment: `RefundedAmount` khác tổng `Refund.Amount` của các khoản `COMPLETED` của Payment đó | `refunded_amount` khởi đầu 0 và chỉ `ConfirmRefundAsync` cộng, đúng bằng số của khoản vừa chuyển `COMPLETED` | L3b (cộng sai), mọi lỗi ghi tiền hoàn |
| **SC6-13** | Hoàn vượt số đã thu | Với từng Payment: `RefundedAmount` > `Amount`, **hoặc** tổng `Refund.Amount` (`PENDING` + `COMPLETED`) > `Amount` | Mỗi khoản hoàn ≤ phần chưa hoàn của Payment × % ≤ 100 % | Hoàn trùng, hoàn hai lần |
| **SC6-14** | Đơn chờ hoàn không còn khoản hoàn đang chờ | Đơn `CANCELLED_PENDING_REFUND` không có khoản hoàn `PENDING` nào | Đơn chỉ thành `CANCELLED_PENDING_REFUND` khi vừa tạo khoản hoàn > 0 (hủy có % > 0, hoặc IPN về sau hủy); xác nhận hoàn đổi trạng thái cùng lúc hoàn xong | Chiều ngược của SC6-9 |
| **SC6-15** | Số tiền khoản hoàn lệch tỷ lệ đã ghi | Với từng khoản hoàn: `Refund.Amount` khác **đúng** `MoneyHelper.RoundVnd(Payment.Amount × Refund.RefundPercent / 100)` (công thức BE dùng lúc tạo, gọi thẳng `MoneyHelper`, không tự viết cách làm tròn khác); khoản hoàn tạo lúc hủy (`created_at` = `cancelled_at` của đơn) có `refund_percent` khác `cancel_refund_percent` của đơn (khi cột có giá trị). **Không có dung sai chung:** khoản hoàn tạo trước khi P6-62 lên bản deploy (28/11) được so thêm với cách làm tròn cũ (`Math.Round` mặc định, làm tròn số chẵn: 16.666,5 ⇒ 16.666) và đạt nếu khớp đúng một trong hai; mốc là hằng ghi kèm lý do trong mã | Hủy tính `RoundVnd((Amount − RefundedAmount) × % / 100)` với `RefundedAmount` = 0 lúc hủy (đơn chỉ hủy một lần, hoàn chỉ xảy ra sau hủy); IPN về sau tạo đúng `Amount`, 100 % | Hoàn thiếu so với tỷ lệ đã chốt |

Thêm 8 mã vào `InvariantRules.DatabaseRules` (gauge có chuỗi 0 cho từng điều; dashboard "Lỗi dữ liệu đang có" và email lấy tên qua `Titles`, không phải sửa). Đơn hủy trước Phase 6 (`cancel_reason` null) không xét SC6-8 nhánh (b), (c) (SC6-6 đã báo riêng).

**Kết quả "không kết luận được":** `BookingInvariantRules` trả thêm danh sách mục không kết luận được (mã điều, đơn, lý do; hiện chỉ SC6-8 nhánh (c) với cột `NULL`), tách khỏi danh sách vi phạm. Lượt kiểm staging đưa chúng vào `InconclusiveChecks` sẵn có (có mục ⇒ trạng thái `INCONCLUSIVE`, không bao giờ `PASS`); job 10 phút trên bản deploy ghi một dòng Information đếm số mục (không gửi email: không phải vi phạm); bộ kiểm sau mỗi test HTTP coi mục không kết luận được là **lỗi** (đơn tạo trong test luôn phải có cột, thiếu là quên ghi).

**Bảng test BE-UT-15** (luật thuần trên snapshot dựng tay; mỗi ô là một ca):

| Điều | Ca vi phạm | Ca hợp lệ |
| :--- | :--- | :--- |
| SC6-8 | `CANCELLED_PENDING_REFUND`: P1 có khoản hoàn, **P2 `SUCCESS` không có** (báo P2, không báo P1); `CANCELLED_REFUNDED` một Payment không khoản hoàn; `CANCELLED` + `APPROVAL_REJECTED` có Payment `SUCCESS` không khoản hoàn; `CANCELLED` + `PAYMENT_EXPIRED` như vậy; `CANCELLED` + `CUSTOMER_CANCELLED`, `cancel_refund_percent` 50, Payment `SUCCESS` không khoản hoàn; như vậy với 100 | Mọi Payment `SUCCESS` có khoản hoàn (`PENDING` hoặc `COMPLETED`); `CANCELLED` + `CUSTOMER_CANCELLED`, `cancel_refund_percent` 0, không khoản hoàn; `CANCELLED` + `STAFF_CANCELLED`, 0; `CANCELLED` + khách hủy, % 100 nhưng **không có Payment `SUCCESS`** (đơn chưa trả: hoàn 0 đ là đúng); đơn hủy chỉ có Payment `FAILED` / `PENDING`; `cancel_reason` null. **Không kết luận được:** `CANCELLED` + khách hủy, cột `NULL`, có Payment `SUCCESS` không khoản hoàn (không nằm trong vi phạm, nằm trong danh sách không kết luận) |
| SC6-9 | `CANCELLED_REFUNDED` có một khoản `PENDING` | Mọi khoản `COMPLETED` |
| SC6-10 | `PENDING` có Payment `SUCCESS`; `PENDING_APPROVAL` có Payment `SUCCESS` | `PENDING` có Payment `PENDING` / `FAILED`; `PAID_ONLINE` có Payment `SUCCESS` |
| SC6-11 | Khoản `PENDING` trỏ Payment `FAILED`; khoản `COMPLETED` trỏ Payment `PENDING` | Khoản trỏ Payment `SUCCESS` |
| SC6-12 | `RefundedAmount` 200.000, khoản `COMPLETED` 100.000; `RefundedAmount` 0 mà có khoản `COMPLETED` 50.000; **một Payment hai khoản `COMPLETED`** 50.000 + 50.000 mà `RefundedAmount` 50.000 | `RefundedAmount` bằng tổng khoản `COMPLETED` (một khoản, hai khoản); khoản `PENDING` không tính vào |
| SC6-13 | `RefundedAmount` 200.001 trên `Amount` 200.000; hai khoản 150.000 + 100.000 trên `Amount` 200.000 | Tổng khoản bằng `Amount` (hoàn 100 %) |
| SC6-14 | `CANCELLED_PENDING_REFUND`, mọi khoản `COMPLETED`; `CANCELLED_PENDING_REFUND` không có khoản nào | Có ít nhất một khoản `PENDING` |
| SC6-15 | Payment 200.000, 50 %, khoản 99.000; Payment 6.077, 50 %, khoản **3.038 tạo sau mốc P6-62** (chỉ đúng với cách cũ); khoản 3.040 (lệch 1 đ so với mọi cách); khoản tạo lúc hủy có 50 % trong khi `cancel_refund_percent` của đơn là 100 | Đúng `RoundVnd` (6.077 × 50 % ⇒ 3.039); khoản 3.038 tạo **trước** mốc P6-62 (khớp cách làm tròn cũ); khoản IPN về sau 100 % (`created_at` khác `cancelled_at`, không so với cột) |
| Chung | Mỗi điều có tên trong `Titles`; vi phạm mang mã đơn; kết quả sắp tất định (test sẵn có của `BookingInvariantJobTests` tự phủ khi thêm mã vào `DatabaseRules`) | |

### Task 10 — Chứng minh luật bắt được lỗi, rồi chạy trên toàn bộ test HTTP

1. **Luật bắt được lỗi thật (trên mã cũ):** (với SC6-8 nhánh (c), mã cũ chưa ghi cột nên đơn khách hủy trong test là `NULL` ⇒ bộ kiểm HTTP báo "không kết luận được", đúng như thiết kế.) trước khi sửa (hoặc stash phần sửa), chạy BE-IT-29 và BE-IT-30 với SC6 mới: phải báo đúng điều (L2 ⇒ SC6-8 cho P1; L3 ⇒ SC6-9). L3b: chạy cơ chế của BE-IT-31 với hàm ghi cũ rồi chạy SC6 trên đơn đó ⇒ SC6-11 (Payment `FAILED` có khoản hoàn). Đây là bằng chứng luật bắt được lỗi, không chỉ test viết tay bắt được.
2. **Dữ liệu dựng trên PostgreSQL thật** (integration test của `BookingInvariantRepository` cùng luật, không chỉ snapshot dựng trong bộ nhớ): đơn nhiều Payment; Payment nhiều khoản hoàn; khoản hoàn sai số tiền; `CANCELLED_PENDING_REFUND` không còn khoản chờ; `RefundedAmount` khác tổng khoản `COMPLETED`. Khẳng định câu đọc mới lấy đủ dòng và đúng `PaymentId`.
3. **Toàn bộ suite** (unit + integration + HTTP): test HTTP nào đỏ vì SC6-8…15 ⇒ xem dữ liệu, kết luận **lỗi thật** (sửa theo "lỗi thật mới sửa", ghi vào spec) hay **luật sai** (sửa luật, ghi lý do vào P6-68); không thêm `SkipInvariantCheckReason` cho qua.

---

## Phần E — Tài liệu, kiểm dữ liệu deploy, phát hành

### Task 11 — Tài liệu

- `PHASE6_DESIGN_SPEC.md`: P6-68 chuyển sang "đã làm", ghi file và test; sửa giả định sai ở 7.6 bước 4 ("trong khoảng giữa hai transaction chỉ nhân viên hủy chạm được đơn `PENDING` chưa có Payment" ⇒ khách cũng chạm được qua `retry-payment`, nay bị chặn bằng điều kiện mức cọc); bảng N- / R- ghi L1…L3b; mục SC6 thêm SC6-8…15.
- `SmashCourt-BE/docs/api/DEPOSIT_APPROVAL_API.md`: `retry-payment` thêm trường hợp 409 "đơn đang được xử lý"; `PHASE6_FE_HANDOFF.md` Mục 7 dòng `retry-payment` cùng nội dung (FE không đổi mã).
- Methodology: thêm BE-IT-28…31, BE-UT-15 (mô tả, điều kiện đạt); chạy `python perf/board.py catalog` rồi `python perf/board.py check` (bài học 07/11: quên sinh catalog ⇒ CI Testboard đỏ); `python tools/docs/check_docs.py`.
- Bản dump schema (Task 4a) và `docs/database/` của BE: ghi script mới vào danh sách script Phase 6 ở CLAUDE.md của BE và của workspace; chạy `bash tools/evidence/sql/verify-export.sh` ở TADSS-Runtime (truy vấn xuất dữ liệu đánh giá vẫn chạy trên schema mới).
- `SmashCourt-BE/CLAUDE.md` mục "Luật đã chốt": thêm một dòng "tiền hoàn, khoản hoàn tính **sau khi khóa**; Payment / Refund chỉ ghi bằng câu đúng cột".

### Task 12 — Kiểm dữ liệu bản deploy trước khi phát hành (D6, lần 1)

Chạy lượt kiểm staging (`dotnet test --filter Category=Staging`) trên mã đã có luật mới, trỏ DB bản deploy:

- **Role chỉ đọc (người dùng tạo một lần, bằng tài khoản owner của DB deploy, mật khẩu tự đặt, không qua chat):**

  ```sql
  CREATE ROLE sc6_audit LOGIN PASSWORD '<đặt riêng>' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
  GRANT CONNECT ON DATABASE smashcourt TO sc6_audit;
  GRANT USAGE ON SCHEMA public TO sc6_audit;
  GRANT SELECT ON ALL TABLES IN SCHEMA public TO sc6_audit;
  ALTER ROLE sc6_audit SET default_transaction_read_only = on;
  ```

  Trước khi chạy lượt kiểm, xác nhận role đúng là chỉ đọc: `SELECT rolsuper, rolcreaterole, rolcreatedb FROM pg_roles WHERE rolname = 'sc6_audit'` ⇒ cả ba `false`; thử một lệnh ghi bằng role này (`UPDATE bookings SET updated_at = updated_at WHERE false`) ⇒ bị từ chối. Ghi kết quả vào mục Kết quả.
- `SC6_CONNECTION_STRING`: `smashcourt-postgres` qua `127.0.0.1:15432`, `Username=sc6_audit`, thêm `Options=-c default_transaction_read_only=on` (lớp thứ hai); đặt bằng biến môi trường lúc chạy, không ghi vào file.
- `SC6_FROM_UTC` = ngày bắt đầu dữ liệu (đơn sớm nhất), `SC6_TO_UTC` = bây giờ: quét **toàn bộ lịch sử**, vì đơn hủy lâu còn tiền chưa hoàn vẫn là nợ thật. Bảng nhỏ (vài trăm đơn) nên một lượt quét toàn bộ là đủ nhanh; không cần đổi mã phạm vi.
- `TADSS_BASE_URL`, `TADSS_API_KEY` như lượt staging thường (SC6-5).

Kết quả: danh sách vi phạm theo điều, mã đơn, id Payment / khoản hoàn, số tiền. Có vi phạm SC6-8…15 ⇒ báo người dùng, xử lý dữ liệu (hoàn tiền mặt tại chi nhánh rồi ghi nhận, hoặc sửa bản ghi theo lý do) **trước** khi deploy; không nới luật.

### Task 13 — Phát hành và kiểm lại sau deploy (D6, lần 2)

1. Build Release 0 warning; toàn bộ suite BE (unit + integration + HTTP, cần Docker) xanh; `grafana_cloud.py check` (dashboard không đổi; tên điều mới hiện qua nhãn `rule_name`).
2. **Áp script cột mới trước:** người dùng chạy `phase6_6a7_cancel_refund_percent.sql` lên Neon `tadss-dev` và DB bản deploy (`127.0.0.1:15432`, tài khoản owner); kiểm bằng `schema_snapshot.py`. Chưa áp mà BE mới đã chạy ⇒ lệnh hủy lỗi vì thiếu cột.
3. Người dùng commit, push; theo dõi CI và CD.
4. **Một instance:** compose deploy đặt `container_name: smashcourt-be` cố định nên không thể có hai container BE cùng nhận request; sau CD kiểm `docker inspect smashcourt-be` đúng revision mới, trạng thái `healthy`, và không còn container BE nào khác (`docker ps`).
5. **Kiểm lại ngay sau deploy:** chạy lại lượt kiểm của Task 12 (bắt dữ liệu sai do mã cũ tạo ra giữa lần kiểm 1 và lúc deploy). Sau đó xem lượt đầu của job kiểm tính đúng (`docker logs smashcourt-be 2>&1 | grep Invariant`) và panel "Lỗi dữ liệu đang có" trên Grafana Cloud.

---

## Thứ tự và ước lượng

| Bước | Task | Thời gian |
| :--- | :--- | :--- |
| 1 | Người dùng duyệt D1…D7, tạo nhánh | — |
| 2 | Task 1, 3, 5, 6: test tái hiện, chạy **đỏ** trên mã hiện tại, ghi log | ~1 ngày |
| 3 | Task 2, 4, 4a, 7: sửa kèm test repository (đua hai phiên, hàm ghi mới), cột tỷ lệ hoàn kèm script và dump schema, test cũ xanh | ~1,5 ngày |
| 4 | Task 8, 9, 10: 8 điều SC6 kèm bảng test, dữ liệu dựng trên PostgreSQL, chứng minh bắt được lỗi trên mã cũ, toàn bộ suite | ~1 ngày |
| 5 | Task 11, 12, 13: tài liệu, catalog, kiểm dữ liệu deploy hai lần, phát hành | ~0,5 ngày |
| | **Tổng** | **khoảng 4 ngày làm việc** (bản 1: 3; bản 2: 3,5 thêm 4 điều sổ cái và test repository; bản 3: 4 thêm cột tỷ lệ hoàn D7). Là mục tiêu, không cắt test hay bước kiểm dữ liệu để kịp |

Bước 2 đi trước bước 3 cho mọi lỗi: không sửa lỗi nào khi chưa có test đỏ đúng lý do.

---

## Kết quả

**30/11/2026 (BE `develop`, cây làm việc chưa commit; người dùng chưa tạo nhánh `fix/phase-6-ledger-races`).** Task 1–11 xong; Task 12, 13 (kiểm dữ liệu bản deploy hai lần, phát hành) chờ người dùng.

**Test tái hiện chạy đỏ trên mã chưa sửa (Task 1, 3, 5, 6):**

| Lỗi | Test | Kết quả đỏ |
| :--- | :--- | :--- |
| L1 | `RetryPaymentDuringDecisionTests` (2 ca đầu) | `retry-payment` trả **200**, link VNPay `vnp_Amount=20000000` (200.000 đ, 100 %), `depositAmount` null; đối chứng sau khi có mức cọc xanh |
| L2 | `CancelDuringLateIpnTests` (2 ca) | chỉ **1** khoản hoàn, kỳ vọng 2 (khoản thu của link cũ không có khoản hoàn) |
| L3 | `ConfirmRefundDuringLateIpnTests` | đơn `CANCELLED_REFUNDED` còn một khoản hoàn `PENDING` (kỳ vọng `COMPLETED`) |
| L3b | `PaymentLedgerWriteTests` (ca cơ chế với `UpdateAsync` cũ) | Payment đã `SUCCESS` bị ghi đè về **`FAILED`** |

**Sau khi sửa:** bốn nhóm trên xanh; toàn bộ suite BE (unit + integration + HTTP, Release, 0 warning) **3027 đạt, 0 lỗi, 1 bỏ qua có sẵn**; sau lượt rà soát (thêm 3 unit test thứ tự khóa / tỷ lệ hoàn của lệnh hủy và test SC6-11 cho L3b) chạy lại **3031 đạt, 0 lỗi, 1 bỏ qua**; `grafana_cloud.py check` OK; `board.py catalog` (199 mã) và `board.py check` OK; `check_docs.py` DOC-1…3 đạt; `verify-export.sh` đạt (truy vấn xuất dữ liệu đánh giá vẫn chạy trên schema mới).

**Khác với plan (đã ghi vào mã và test):**

1. *Task 2, đua hai phiên:* plan viết phiên thanh toán lại "đứng chờ khóa". Thực tế điều kiện "hóa đơn đã có mức cọc" nằm trong WHERE nên PostgreSQL không thấy dòng nào khớp (mức cọc của giao dịch 2 chưa commit) và trả `false` ngay, không chờ. Vẫn an toàn (chỉ từ chối nhầm, không bao giờ kéo hạn trên hóa đơn chưa có mức cọc); `ExtendPaymentWindowRaceTests` kiểm: A chưa commit ⇒ B `false`, sau khi A commit thì B thắng; A rollback ⇒ B vẫn `false`.
2. *Task 7, `CompletePendingAsync`:* test kiểm ném khi một id đã `COMPLETED`; việc rollback cả lần xác nhận nhờ ném trong `TransactionScope` của `ConfirmRefundAsync` (khóa bằng unit test `RefundAlreadyCompletedUnderTheLock_ThrowsAndSendsNoEmail`, không dựng riêng ca rollback trên DB).
3. *Task 8–10:* snapshot khoản hoàn thêm `CreatedAt` (SC6-15 cần so với `cancelled_at` và mốc làm tròn); mốc P6-62 lấy 29/11/2026 00:00 UTC (lên bản deploy trong ngày 28/11). Bằng chứng "luật bắt được lỗi" (Task 10 mục 1), làm đủ hai cách: (a) **trên mã cũ thật** (01/12 rạng sáng, bản chép tạm của BE ngoài cây làm việc, chỉ đưa hai chỗ sửa L2, L3 về logic cũ: tính hoàn trên `booking.Invoice.Payments` nạp trước khóa, đọc khoản hoàn trước transaction; SC6 mới giữ nguyên) chạy `CancelDuringLateIpnTests` và `ConfirmRefundDuringLateIpnTests`: bộ kiểm sau test báo `[SC6-8] … CANCELLED_PENDING_REFUND, Payment <id link cũ> (200000 đ) đã thu nhưng không có khoản hoàn nào` cho cả hai ca L2 (đúng Payment bị bỏ sót) và `[SC6-9] … CANCELLED_REFUNDED nhưng khoản hoàn <id> (Payment <id>, 200000 đ) vẫn PENDING` cho L3; bản chép đã xóa. L3b: test thường trực `PaymentLedgerWriteTests.OldWholeEntityWrite_IsCaughtBySc611` ghi kiểu cũ (`Update(entity)` trên Payment nạp lúc `FAILED`) rồi chạy SC6 ⇒ đúng một vi phạm SC6-11 nêu id Payment; (b) **trạng thái cuối** của từng lỗi dựng trên PostgreSQL thật (`BookingInvariantCheckerLedgerTests`: L2 ⇒ SC6-8, L3 ⇒ SC6-9, L3b ⇒ SC6-11, L1 ⇒ SC6-10).
4. Bộ dữ liệu test SC6 cũ có ba chỗ không thực tế bị luật mới bắt đúng: đơn `CANCELLED_PENDING_REFUND` không có khoản hoàn (SC6-14), `refunded_amount` không kèm khoản hoàn (SC6-12). Đã sửa dữ liệu test (`InvariantTestBase`, `BookingInvariantCheckerInvoiceTests`), không nới luật, không thêm `SkipInvariantCheckReason`.

**Script DB và Task 12 (30/11 tối, người dùng giao làm):**

- `phase6_6a7_cancel_refund_percent.sql` đã áp lên DB bản deploy (`docker exec` vào `smashcourt-postgres`, tài khoản owner) và Neon `tadss-dev` (chuỗi kết nối lấy từ `data/private/db-urls.env`, không in ra; không đụng `main`): cột `numeric(5,2)` cho phép NULL và `chk_bookings_cancel_refund_percent` có ở cả hai, dữ liệu cũ (253 / 243 đơn) không đổi. BE bản cũ đang chạy không bị ảnh hưởng (cột cho phép NULL).
- Role `sc6_audit` tạo trên DB deploy đúng lệnh ở Task 12 (mật khẩu ngẫu nhiên sinh trong shell, không in, không ghi file; mỗi lượt kiểm đặt lại mật khẩu mới bằng owner). Kiểm: `rolsuper`, `rolcreaterole`, `rolcreatedb` đều `false`, `rolconfig = {default_transaction_read_only=on}`; `UPDATE` bị từ chối "read-only transaction"; tự `SET default_transaction_read_only = off` trong phiên rồi `UPDATE` / `INSERT` vẫn bị từ chối "permission denied"; `SELECT` được.
- Lượt kiểm lần 1 (toàn lịch sử `2026-04-01` → lúc chạy, 253 đơn, 17 quyết định TADSS): **FAIL, 10 vi phạm, 3 không kết luận được**, toàn bộ là dữ liệu test Đồ án 1 (có cả trên `tadss-dev`, DB deploy được chép từ đó qua `seed-db.sh`): SC6-8 ở 9 đơn `BK-20260422-000002`…`000010` (VNPay `SUCCESS` cùng mốc 18:34:06, vài phút sau job Đồ án 1 hủy `PAYMENT_EXPIRED` mà không có khoản hoàn: thu tiền rồi hủy không ghi nợ hoàn); SC6-7 (luật cũ) ở `BK-20260526-000011` (nhân viên hủy, hóa đơn `PAID` nhưng Payment duy nhất còn `PENDING`); không kết luận được ở `BK-20260423-000013`, `BK-20260423-000016`, `BK-20260504-000062` (khách / nhân viên hủy trước khi có cột tỷ lệ hoàn, có khoản thu không khoản hoàn). Không quyết định mồ côi (bảng `tadss.decision_executions` ở database khác, phần chẩn đoán bỏ qua như E2E 3.6 đã ghi).
- **Người dùng chọn sửa sổ cho đúng** (không nới luật). Script tạm (mỗi đơn một transaction, có điều kiện nên chạy lại không ghi thêm; chạy lần hai: `INSERT 0 0`, `UPDATE 0`) áp lên DB deploy và `tadss-dev`: 9 đơn được tạo khoản hoàn 100 % `PENDING` đúng số đã thu và chuyển `CANCELLED → CANCELLED_PENDING_REFUND` (giữ `cancel_reason`), như `PaymentResultService` xử lý tiền về sau khi hủy; 9 khoản này hiện ở hàng "Chờ hoàn tiền"; đơn `BK-20260526-000011`: Payment `PENDING → FAILED`, hóa đơn `PAID → UNPAID` (thực thu 0 đ), như lệnh hủy hiện tại. Không đơn nào có quyết định TADSS (job outcome không đổi); truy vấn xuất dữ liệu đánh giá xếp 9 đơn theo `cancel_source = SYSTEM` (`payment_expired`) nên nhãn lịch sử không đổi, chỉ cột `status` thô trong file xuất đổi. 3 đơn không kết luận được để nguyên (không có dữ liệu chứng minh tỷ lệ hoàn lúc hủy, D7).
- Script sửa dữ liệu lưu thành `SmashCourt-BE/docs/database/phase6_6a7_fix_legacy_ledger.sql` (chạy lại trên DB deploy: `INSERT 0 0` ×9, `UPDATE 0` ×11, đúng là không ghi gì); thứ tự áp mọi script Phase 6 lên Neon `main`, cách sửa dữ liệu và kiểm dữ liệu toàn lịch sử ghi ở `PHASE6_DESIGN_SPEC.md` Mục 6.3. `tools/database/schema_snapshot.py` kiểm thêm cột và ràng buộc của 6A-7, bỏ qua dòng `pg_attver` Neon tự gắn (so `repo → tadss-dev`: giống nhau).
- Lượt kiểm lại sau khi sửa: **INCONCLUSIVE, 0 vi phạm**, 3 mục không kết luận được nêu trên, 17/17 quyết định có ở TADSS.

**Phát hành và Task 13 (30/11/2026 tối):** người dùng commit và push thẳng lên `develop`: BE `023699a`, TADSS-Runtime `aacdee1`. CI BE đạt cả ba job (test, image, deploy); CI TADSS-Runtime đạt mọi job (build và test, Docs, Testboard, Evaluation Tools, image, expose, observability, deploy). Sau CD: đúng một container `smashcourt-be`, image `sha-023699a`, nhãn revision `023699ad72ef…`, `healthy`. Lượt kiểm SC6 lần 2 trên DB bản deploy bằng `sc6_audit` (toàn lịch sử `2026-04-01` → 15:09 UTC, 253 đơn, 17 quyết định): **INCONCLUSIVE, 0 vi phạm**, chỉ còn 3 mục không kết luận được đã biết (D7). Job kiểm 10 phút của BE mới: `[Invariant] 11 đơn (24 giờ và đơn còn hiệu lực), không vi phạm` ở hai lượt đầu; log không có dòng `fail:` / `crit:`. **Gói 6A-7 xong.** Còn lại ngoài gói: đưa Phase 6 lên Neon `main` theo `PHASE6_DESIGN_SPEC.md` Mục 6.3 sau Phase 7.

**Việc còn lại cho người dùng (thứ tự):**

1. Review, commit trên BE `develop` (người dùng chốt 30/11 làm thẳng trên `develop`, không tách nhánh `fix/phase-6-ledger-races`).
2. ~~Áp script DB~~, ~~Task 12~~: đã làm (trên). Nhánh `main` của Neon (production) chưa áp script này, áp cùng đợt với các script Phase 6 khác.
3. Push, theo dõi CI/CD; Task 13: kiểm `docker inspect smashcourt-be` đúng revision, rồi chạy lại lượt kiểm (lần 2) và xem `docker logs smashcourt-be 2>&1 | grep Invariant`.
