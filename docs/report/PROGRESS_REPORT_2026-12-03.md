# BÁO CÁO TIẾN ĐỘ ĐỒ ÁN 2 — TADSS TÍCH HỢP VÀO SMASHCOURT

| | |
| :--- | :--- |
| **Tính đến** | 03/12/2026 — tuần 13/16 (Phase 7 — Integrate, 30/11 – 06/12) |
| **Kế hoạch gốc** | [MASTER_EXECUTION_PLAN.md](../planning/MASTER_EXECUTION_PLAN.md) bản v2.1: 16 tuần 07/09 – 26/12/2026, không pilot với người dùng thật |
| **Tài liệu chi tiết** | Quyết định và thiết kế Phase 6: [PHASE6_DESIGN_SPEC.md](../../spec/PHASE6_DESIGN_SPEC.md); kịch bản E2E từng bước: [E2E_TEST_SPECIFICATION.md](../research/E2E_TEST_SPECIFICATION.md); hiệu năng lần đo 1: [PERFORMANCE_REPORT.md](PERFORMANCE_REPORT.md); danh mục kiểm thử: [methodology](../research/EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md) |

## 1. Tóm tắt

- **Đã xong:**
  - nền tảng ra quyết định TADSS (Phase 1–5, Gate M5 đạt 18/10);
  - tích hợp đặt cọc vào backend SmashCourt;
  - đóng gói, CI/CD, giám sát và đo hiệu năng lần 1;
  - giao diện web cho toàn bộ luồng đặt cọc (xong tính năng 03/12).
- **Hiện tại:**
  - PR FE `develop` → `master` (#6) đã merge (`d66bb79`, rạng sáng 03/12); CI đạt (lint, kiểm kiểu, 427 unit test, build) và tự triển khai lên Vercel production `smashcourt-ai.vercel.app`, nên **người dùng đã thấy giao diện Phase 6**;
  - các luồng chính đã được chạy thử tự động trên trình duyệt ở máy local và **đều đạt** (Mục 4.3);
  - bước tiếp theo là chạy lại các luồng đó bằng Playwright **trên domain thật** (Vercel + bản deploy) và giữ minh chứng.
- **Tuần này:** dựng bộ kiểm thử đầu–cuối tự động bằng Playwright cho 25 kịch bản (Mục 4) và chạy nhóm smoke cho Gate M7.
- **Tuần 14–15:** chạy đủ 25 kịch bản E2E và **đo lại hiệu năng toàn hệ thống** trên bản mới nhất (Mục 5), rồi đánh giá chính thức.
- **So với kế hoạch:** Phase 6 dự kiến xong 29/11, giao diện xong 03/12 (**chậm 4 ngày**), phần chậm đã thu vào trong tuần Phase 7.

## 2. Mốc (Gate) theo kế hoạch

| Gate | Nội dung | Kế hoạch | Trạng thái |
| :--- | :--- | :--- | :--- |
| M1–M4 | Nền móng, Contract SDK, Runtime, Resilience & Audit | W01–W04 | ✅ Đạt (05/09 – 01/10) |
| M5 | TADSS hoàn chỉnh, sẵn sàng kiểm thử | W08 (01/11) | ✅ Đạt 18/10 (sớm 2 tuần), lượt đánh giá đầy đủ `EV-20261017-EVAL-full-r1` |
| M6 | BE và FE hoàn chỉnh | W12 (29/11) | ✅ **Đạt 03/12** (trễ 4 ngày): test BE đạt; FE không còn việc tính năng mở, CI đạt, bản mới đã lên production |
| M7 | Các luồng E2E chính chạy thông trên môi trường tích hợp | W13 (06/12) | ⏳ Luồng chính đã đạt ở local (Mục 4.3); đang dựng Playwright chạy trên domain, nhóm smoke (Mục 4.4) |
| M8 | Kiểm thử và đánh giá xong, đủ KPI SC1–SC8 | W15 (20/12) | Chưa tới |
| M9 | Sẵn sàng bảo vệ | W16 (26/12) | Chưa tới |

## 3. Kết quả đã đạt

### 3.1. TADSS (nền tảng ra quyết định)

- Contract v2 đóng băng (11/10), gồm 5 endpoint: ra quyết định, tra cứu, hàng chờ duyệt, ghi đè (Manager duyệt / từ chối), báo kết quả thực tế (outcome).
- Chịu lỗi: strategy lỗi hoặc quá thời gian ⇒ fallback cọc 100 %; audit ghi đồng bộ.
- Đánh giá Gate M5:
  - chạy được trên nền tảng khác: bộ dữ liệu khách sạn **118.674 đơn**, SC7 đạt, 0 lỗi contract;
  - chạy trên 215 booking SmashCourt ẩn danh (replay).

### 3.2. SmashCourt-BE (tích hợp cọc)

- Đặt sân online nhận mức cọc từ TADSS theo ba nhánh:
  - duyệt ngay (`APPROVED`);
  - chờ Quản lý duyệt kèm mức cọc (`NEED_APPROVAL`);
  - từ chối (`REJECTED`): khách nhiều lần giữ chỗ không trả.
- Mọi sự cố (TADSS lỗi, tắt cờ, không kịp duyệt) ⇒ cọc 100 %. Cờ tích hợp bật / tắt khi đang chạy, không phải khởi động lại.
- Job hết hạn thanh toán, job hết hạn duyệt, job báo outcome về TADSS; hoàn tiền bằng tiền mặt tại chi nhánh.
- Soát kỹ phần tiền, đã sửa:
  - bốn lỗi đua làm lệch sổ tiền (P6-68);
  - làm tròn tiền lẻ khi chia phần trăm (P6-62);
  - số tiền hoàn hiển thị cho nhân viên.
- Khoảng **3.050 test tự động** đạt (01/12), gồm integration test trên PostgreSQL thật và bộ kiểm bất biến dữ liệu đặt sân (SC6).

### 3.3. smashcourt-fe (giao diện)

- **Khách:** thấy mức cọc và phần còn lại; trang kết quả đặt sân / thanh toán; thanh toán lại; hủy đơn với số tiền hoàn xem trước khớp BE.
- **Quản lý / Chủ:** hàng chờ duyệt cọc theo chi nhánh; duyệt kèm mức cọc hoặc từ chối; số đơn chờ hiện trên menu.
- **Nhân viên:** check-in, check-out thu phần còn lại, xác nhận hoàn tiền.
- **Realtime:** trạng thái đơn và hàng chờ cập nhật qua SignalR, không phải tải lại trang.
- **Kiểm:** 427 unit test; thử tự động trên trình duyệt với BE và TADSS thật cho mọi chỗ đã sửa, đều đạt (chi tiết Mục 4.3).

### 3.4. Vận hành và hiệu năng (lần đo 1, 03/11 – 20/11)

- Image không chứa bí mật trên GHCR; CI/CD cho cả 4 repo; bản deploy trên máy nhóm (BE công khai qua ngrok, FE trên Vercel).
- Giám sát trên Grafana Cloud, có cảnh báo qua email.
- Diễn tập triển khai và quay về bản cũ đạt (20/11).

| Đo | Kết quả |
| :--- | :--- |
| Thời gian TADSS ra quyết định (SC1, ngưỡng p95 < 150 ms) | **Đạt**: p95 ≈ 15 ms, p99 ≈ 24 ms |
| Tải danh nghĩa 19 hành trình/giây, 15 phút × 3 (SP-01) | **Đạt** mọi SLO khi máy ở trạng thái bình thường |
| TADSS cộng thêm vào thời gian đặt sân (SP-06) | 15–30 ms ở p95 |
| TADSS sập / chậm / mất kết nối / tắt cờ dưới tải (SP-09) | **Đạt cả bốn**, không hỏng dữ liệu đặt sân; tắt cờ có hiệu lực sau 0,39 s |
| Điểm gãy (SP-05) | 48 hành trình/giây (250 % tải danh nghĩa), nút cổ chai CPU của BE |
| Chạy liên tục 90 phút (SP-04) | **Không đạt** luật bộ nhớ (+15,5 %, ngưỡng 10 %); độ trễ vẫn đạt, heap .NET không tăng |

Báo cáo chất lượng tổng hợp lần gần nhất (20/11):

- đã kiểm 165/193 phép kiểm: 160 đạt, 4 đạt có lưu ý, 1 không đạt (SP-04);
- 28 phép kiểm chưa chạy, trong đó 26 phép kiểm giao diện chờ đợt E2E.

### 3.5. Trạng thái CI/CD (kiểm sáng 03/12)

Mỗi repo: push lên nhánh chính ⇒ CI kiểm (build, test, quét) ⇒ CD tự triển khai bản mới (FE lên Vercel; BE, TADSS, AI lên máy deploy qua `cd.sh`, hỏng thì tự quay về bản trước).

| Repo | Lượt gần nhất | Kết quả | Bản đang chạy |
| :--- | :--- | :--- | :--- |
| smashcourt-fe | Merge PR #6 vào `master` (`d66bb79`) | ✅ CI đạt (427 unit test, build) ⇒ ✅ triển khai Vercel production | `smashcourt-ai.vercel.app` = `d66bb79` |
| SmashCourt-BE | `develop` `f57004e` (01/12) | ✅ CI + triển khai đạt | `sha-f57004e` |
| TADSS-Runtime | `develop` `692aa65` (02/12, chỉ sửa tài liệu) | ❌ đỏ do hai lỗi (giải thích bên dưới); mã TADSS không đổi nên bản đang chạy không bị ảnh hưởng | `sha-c8a91ec` |
| SmashCourt-AI | `master` (12/11) | ✅ đạt | `sha-298c683` |

Lượt TADSS đỏ do hai lỗi riêng biệt:

1. **Integration test:** máy CI của GitHub tải image `toxiproxy` từ GHCR bị đứt giữa chừng (`EOF`). Đây là lỗi mạng của hạ tầng CI, không phải lỗi mã: build và 2.002 unit test vẫn đạt; chạy lại là qua.
2. **Test của báo cáo chất lượng:** một test ghi cứng "26 phép kiểm giao diện chưa chạy". Khi thêm 11 kịch bản E2E-15…E2E-25 (P6-69), con số thành 37. **Đã sửa 03/12:** test đếm theo danh mục thật (269 test đạt). Bản sửa đi cùng lần commit tài liệu tới; lần đó CI chạy lại cả hai phần.

## 4. Kiểm thử đầu–cuối (E2E) — hạng mục chi tiết

### 4.1. Mục tiêu và môi trường

Kiểm thử thao tác thật trên trình duyệt, đi qua toàn bộ chuỗi FE → BE → TADSS → DB như người dùng, bằng Playwright.

| Thành phần | Cách làm (quyết định P6-70, 03/12) |
| :--- | :--- |
| Giao diện | Bản production trên Vercel (`smashcourt-ai.vercel.app`), đã có bản Phase 6 từ 03/12 (`d66bb79`) |
| BE, TADSS, AI | Bản deploy trên máy nhóm, đúng image đang phục vụ người dùng |
| Dữ liệu | PostgreSQL của bản deploy (chép từ nhánh thử `tadss-dev`); tài khoản và chi nhánh thử riêng, ngày chơi xa; khóa / ẩn sau mỗi đợt |
| Thanh toán | Thông báo IPN và trang quay về của VNPay **giả lập có chữ ký đúng khóa sandbox**: BE kiểm chữ ký, số tiền như với cổng thật; chạy lặp lại nhiều lần được (trả thật trên trang sandbox phải nhập thẻ / OTP) |
| Rút ngắn thời gian chờ | Hạn duyệt, hạn trả cọc, giờ chơi được dời bằng SQL trên DB thử để không phải chờ 10–30 phút thật |
| Kiểm dữ liệu | Sau mỗi nhóm kịch bản chạy bộ kiểm bất biến **SC6** trên đúng khoảng thời gian của nhóm: không trùng sân, không lệch tiền (tổng thu, tổng hoàn), trạng thái hợp lệ, quyết định TADSS khớp booking |
| Minh chứng | Video, trace Playwright, kết quả SC6 (JSON) vào Evidence Pack và dashboard Kiểm thử |

### 4.2. Danh mục 25 kịch bản

#### Luồng cọc cốt lõi

| Mã | Kịch bản | Đạt khi |
| :--- | :--- | :--- |
| E2E-01 | Khách đặt sân ⇒ TADSS duyệt ngay ⇒ trả cọc | Số cọc trên giao diện = BE = cổng thanh toán = bản ghi TADSS; đơn "đã cọc" |
| E2E-02 | Đơn cần duyệt ⇒ Quản lý duyệt kèm mức cọc ⇒ khách trả | Khi chờ không chuyển sang thanh toán; đúng một lần ghi đè của Quản lý; cọc = tỷ lệ đã nhập × tổng tiền |
| E2E-03 | Quản lý từ chối | Đơn hủy, khách thấy lý do; sân được nhả và đặt lại được |
| E2E-04 | Hết hạn duyệt | Đơn tự hủy, không bao giờ tự duyệt; duyệt sau hạn bị chặn |
| E2E-14 | Khách nhiều lần giữ chỗ không trả bị từ chối khi đặt | Báo từ chối rõ ràng, không tạo khoản thu, sân được nhả |

#### Chịu lỗi của tích hợp

| Mã | Kịch bản | Đạt khi |
| :--- | :--- | :--- |
| E2E-05 | Tắt cờ tích hợp khi đang chạy | Đơn mới cọc 100 %, không gọi TADSS; bật lại thì quay về luồng TADSS |
| E2E-06 | TADSS dừng hẳn | Khách vẫn đặt được (cọc 100 %), giao diện không báo lỗi; TADSS lên lại thì bình thường |
| E2E-11 | TADSS dừng đúng lúc Quản lý duyệt | Báo "thử lại", đơn vẫn chờ duyệt (không tự chuyển sang cọc 100 %); thử lại thành công đúng một lần |

#### Duyệt cọc và phân quyền

| Mã | Kịch bản | Đạt khi |
| :--- | :--- | :--- |
| E2E-07 | Hai người cùng duyệt một đơn | Một người thành công, người kia nhận thông báo xung đột; đúng một lần ghi đè |
| E2E-08 | Phạm vi chi nhánh | Quản lý chỉ thấy / duyệt đơn chi nhánh mình; Chủ thấy mọi chi nhánh |
| E2E-10 | Hàng chờ realtime | Đơn mới hiện ra, đơn đã xử lý biến mất không cần tải lại; mất kết nối thì tự bù lại |
| E2E-12 | Bấm duyệt lần hai ở tab cũ | Bị chặn, không gọi TADSS lần hai, kết quả lần đầu giữ nguyên |
| E2E-23 | Mức cọc lẻ (7,15 %) | Một số cọc và một số hoàn duy nhất ở mọi màn hình và trong DB |

#### Nghiệp vụ trọn vòng đời

| Mã | Kịch bản | Đạt khi |
| :--- | :--- | :--- |
| E2E-09 | Nhân viên check-out thu phần còn lại | Số thu = phần còn lại; hóa đơn đủ; outcome "hoàn tất" gửi TADSS |
| E2E-13 | Đặt tại quầy khi tích hợp đang bật | Không qua TADSS, không vào hàng chờ duyệt |
| E2E-15 | Trọn một buổi: giảm giá hạng + khuyến mãi có trần + cọc + dịch vụ + check-in / check-out | Mọi số tiền khớp nhau ở mọi màn hình và DB tới từng đồng; điểm thưởng cộng đúng |
| E2E-16 | Hủy theo từng mốc chính sách hoàn tiền | Số hoàn xem trước = BE = nhân viên xác nhận; đơn hoàn 0 % không vào hàng chờ hoàn |
| E2E-17 | Hai khách tranh một khung giờ | Không bao giờ trùng sân; giữ chỗ hết hạn thì nhả cho người sau; lưới giờ cập nhật realtime |
| E2E-18 | Thanh toán hỏng rồi thanh toán lại | Link mới, đúng một khoản thu, hạn giữ chỗ đúng quy tắc |
| E2E-19 | Tiền về muộn sau khi đơn đã hủy và đã hoàn | Chỉ hoàn thêm khoản mới, nhân viên không đưa thừa tiền |
| E2E-20 | Khách đã cọc nhưng không đến | Giữ cọc, outcome "không đến" gửi TADSS; đủ ngưỡng thì lần sau cần duyệt |
| E2E-21 | Bị từ chối online vẫn được đặt tại quầy | Online bị chặn với câu rõ ràng; tại quầy đặt được |
| E2E-22 | Đặt tại quầy cho khách thành viên có khuyến mãi | Giá tại quầy = BE = số thu khi check-out |
| E2E-24 | Giờ biên | Giá chia đúng khung cao điểm / thấp điểm; mốc giờ lẻ, lượt quá 12 giờ bị chặn; "ngày mai" đúng giờ VN ở máy khác múi giờ |
| E2E-25 | Một ca làm của chi nhánh | Bảng tóm tắt (số đơn, chờ hoàn, doanh thu) và số đơn chờ duyệt khớp dữ liệu |

### 4.3. Đã chạy và đạt ở local (01 – 03/12)

**Môi trường:**

- giao diện chạy trên máy (`next dev`); BE và TADSS chạy local trên DB thử `tadss-dev`;
- trình duyệt được điều khiển tự động (Playwright);
- thanh toán bằng IPN VNPay giả, ký đúng khóa sandbox;
- hạn duyệt và hạn trả cọc được rút ngắn bằng SQL.

Mỗi phép thử là một thao tác thật trên giao diện kèm kiểm số liệu trên màn hình và trong DB (danh sách từng bước ở [handoff FE](../../spec/PHASE6_FE_HANDOFF.md) Mục 4.4).

| Luồng đã thử | Phép thử | Ứng với kịch bản E2E | Kết quả |
| :--- | :--- | :--- | :--- |
| Đặt sân được duyệt ngay ⇒ trả cọc | T1, T1b, T4 | E2E-01 | ✅ Đạt |
| Chờ duyệt ⇒ Quản lý duyệt kèm mức cọc 30 %, 0 % (không thu cọc), 7,15 % (cọc lẻ) ⇒ khách trả | T9, T13, T14 | E2E-02, E2E-23 | ✅ Đạt; 7,15 % của 2.160.000 đ = 154.440 đ khớp BE ở mọi màn hình |
| Quản lý từ chối; số đơn chờ duyệt trên menu tăng / giảm ngay không cần tải lại | F10 | E2E-03, E2E-10 (một phần) | ✅ Đạt |
| Hết hạn duyệt: đồng hồ về 0, job tự hủy, **không tự duyệt**; đơn tự rời hàng chờ của Quản lý | T11, T12 | E2E-04 | ✅ Đạt (job hủy sau 31 giây, trang đổi ngay qua SignalR) |
| Hết hạn trả cọc ⇒ đơn tự hủy, nhả sân | T11b | E2E-17 (một phần) | ✅ Đạt |
| Thanh toán hỏng / hủy giao dịch ⇒ thanh toán lại bằng link mới | T3b, T4b | E2E-18 (một phần) | ✅ Đạt |
| Hủy và hoàn tiền: số hoàn đúng chính sách; ghi rõ nhận tiền mặt tại chi nhánh; tiền về muộn từ link cũ chỉ hoàn thêm đúng khoản mới | T1, T1b, T2 | E2E-16, E2E-19 (một phần) | ✅ Đạt |
| Hai tab cùng thao tác một đơn (khách trả / hủy ở tab khác; hai nhân viên cùng hủy, cùng xác nhận hoàn) | T3, T4, T5, T6, T6b | Cùng loại với E2E-07, E2E-12 | ✅ Đạt: tab chậm nhận câu báo của BE, không thu / hoàn hai lần |
| Lý do hủy hiển thị đúng theo người xem (5 lý do, khách / nhân viên) | T7 | — | ✅ Đạt |
| Giao diện chung: tìm kiếm lịch sử, tải lại trang không bị đăng xuất, trang lỗi thanh toán, mỗi sự kiện đúng một thông báo | F13, F14, F21, F21b, F22 | — | ✅ Đạt |
| Hồi quy sau đợt sửa thứ hai | T2…T14 chạy lại | — | ✅ Đạt |

**Thêm:** trên bản deploy (20/11, gọi API BE, không qua giao diện) đã chạy thật các luồng:

- duyệt ngay 30 %;
- chờ duyệt ⇒ duyệt hoặc từ chối;
- **TADSS từ chối khách nhiều lần giữ chỗ (`REJECTED`, ứng với E2E-14)**;
- hết hạn thanh toán, trả cọc trên trang VNPay sandbox thật;
- check-in / check-out.

**Chưa có ở local, sẽ có khi chạy trên domain:**

- chạy trên đúng bản người dùng mở (Vercel + bản deploy);
- giữ video / trace làm minh chứng;
- kiểm SC6 sau mỗi nhóm;
- các kịch bản chưa thử lần nào: chịu lỗi (E2E-05, 06, 11), phạm vi chi nhánh (E2E-08), đặt tại quầy (E2E-13, 21, 22), check-out thu phần còn lại (E2E-09), trọn một buổi (E2E-15), không đến (E2E-20), giờ biên (E2E-24), ca làm (E2E-25).

### 4.4. Chạy tiếp trên domain: thứ tự và trạng thái

| Nhóm | Kịch bản | Khi nào | Trạng thái 03/12 |
| :--- | :--- | :--- | :--- |
| A — smoke (Gate M7) | E2E-01, 02, 03, 04, 14 | W13 | Đang dựng khung, dữ liệu thử, đăng nhập dùng lại phiên, IPN giả; cả 5 luồng đã đạt ở local hoặc qua API (Mục 4.3) |
| B — duyệt cọc | E2E-07, 08, 10, 12, 13, 23 | W14 | Chưa chạy trên domain (E2E-23 và một phần E2E-10 đã đạt ở local) |
| C — nghiệp vụ | E2E-09, 15–19, 21, 22, 24, 25 | W14 | Chưa chạy trên domain (một phần E2E-16…19 đã đạt ở local) |
| D — đụng trạng thái chung | E2E-05, 06, 11, 20 | W14, chạy cuối, ngoài giờ có người dùng | Chưa chạy |

## 5. Kế hoạch đo lại hiệu năng toàn hệ thống (W15, quyết định P6-71)

**Vì sao đo lại:** lần đo 1 dùng BE bản 20/11 (`1fa2d2c`). Sau đó BE có 10 commit đụng đường nóng:

- khóa dòng khi thanh toán / hủy để chặn lỗi đua tiền (P6-68);
- làm tròn và kiểm giá (P6-62);
- kiểm mốc giờ đặt sân (P6-61);
- ghi log của job (P6-66).

Giao diện cũng có bản mới. Kết quả lần 1 không còn đại diện cho bản sẽ bảo vệ.

| Hạng mục | Nội dung | Ghi chú |
| :--- | :--- | :--- |
| Tải danh nghĩa SP-01 (×3), SC1 | Hành trình người dùng thật (xem sân, đăng nhập, đặt sân có TADSS, thanh toán, hủy, nhân viên check-in / check-out, duyệt) | So trực tiếp với lần 1 (bảng trước / sau) |
| Stress, spike, điểm gãy (SP-02, 03, 05) | Tìm lại ngưỡng suy giảm và điểm gãy sau khi có khóa dòng P6-68 | Theo dõi riêng nhóm thanh toán / hủy |
| Chạy dài (SP-04) | **Dài hơn 90 phút** để phân biệt rò rỉ bộ nhớ thật với bộ nhớ đệm ổn định dần | Hạng mục duy nhất chưa đạt ở lần 1 |
| Tác động TADSS và chịu lỗi dưới tải (SP-06, SP-09: sập, chậm, mất kết nối, tắt cờ) | Đo lại chi phí TADSS và khả năng giữ đặt sân khi TADSS lỗi, có SC6 sau mỗi lượt | |
| Chi phí giám sát, AI qua BE (SP-07, SP-10) | Như lần 1 | |
| LT-04 | k6 20 người dùng tạo đơn qua BE trong 10 phút, kiểm số cọc theo hạng | Nằm trong danh mục, chưa chạy chính thức |
| Giao diện (mới) | Thời gian tải các trang chính trên bản Vercel: đặt sân, kết quả, lịch sử, hàng chờ duyệt | Bổ sung để đánh giá trọn hệ thống; chỉ số và ngưỡng chốt khi lập plan đo |

**Điều kiện đo:**

- chạy trên môi trường `perf` riêng, theo đúng image của bản deploy;
- lượt chính thức tắt bản deploy và runner CI để máy không bận, nên **không chạy cùng lúc với đợt E2E**;
- không chạy việc nặng khác trong lúc đo; chỉ so các lượt cùng điều kiện máy.

**Đầu ra:** cập nhật PERFORMANCE_REPORT (bảng lần 1 / lần 2) và báo cáo chất lượng tổng hợp.

## 6. Quyết định điều chỉnh trong giai đoạn

| Mã | Ngày | Nội dung | Lý do |
| :--- | :--- | :--- | :--- |
| P6-69 | 02/12 | Bỏ MSW (giả lập API cho FE); Playwright chạy trên hệ thống thật; thêm 11 kịch bản nghiệp vụ E2E-15…E2E-25; Gate M6 không còn chờ Playwright | Các lỗi thật của Phase 6 (sai tiền hoàn, thông báo trùng, đăng xuất khi tải lại trang) chỉ lộ ra khi chạy với BE thật |
| P6-70 | 03/12 | E2E chạy trên giao diện production (Vercel) + bản deploy; thanh toán bằng IPN giả có chữ ký đúng khóa sandbox | Kiểm đúng bản người dùng mở; thanh toán trên trang sandbox phải nhập thẻ / OTP, không chạy tự động lặp lại được |
| P6-71 | 03/12 | Đo lại hiệu năng toàn hệ thống trên bản cuối, thêm đo thời gian tải trang của giao diện (Mục 5) | BE có 10 commit đụng đường nóng sau lần đo 1; lượt chạy dài 90 phút chưa đạt cần đo dài hơn |

## 7. Lịch còn lại

| Tuần | Việc |
| :--- | :--- |
| W13 (03 – 06/12) | ~~Merge PR FE ⇒ production~~ (xong 03/12); dựng Playwright (dữ liệu thử, phiên đăng nhập, IPN giả); chạy nhóm A ⇒ **Gate M7**; feature freeze |
| W14 (07 – 13/12) | E2E nhóm B, C, D kèm SC6; chỉ sửa lỗi |
| W15 (14 – 20/12) | Đo lại hiệu năng (Mục 5), LT-04; lượt đánh giá chính thức, Evidence Pack, đủ KPI SC1–SC8 ⇒ **Gate M8** |
| W16 (21 – 26/12) | Báo cáo, slide, video demo, diễn tập ⇒ **Gate M9** |

## 8. Rủi ro

| Vấn đề | Ảnh hưởng | Cách xử lý |
| :--- | :--- | :--- |
| Gate M7 còn 3 ngày, Playwright đang dựng | Có thể trễ vài ngày | Ưu tiên nhóm A (5 kịch bản); nhóm còn lại sang W14 |
| E2E và đo hiệu năng cùng cần máy nhóm | Chạy chồng làm sai số đo | Tách lịch: E2E W14, đo hiệu năng W15 |
| BE giới hạn làm mới phiên đăng nhập 10 lần / phút **theo IP** | Nhiều người dùng chung một mạng hoặc tải lại trang liên tục có thể bị đẩy ra trang đăng nhập; test tự động phải giãn nhịp | Bộ E2E dùng lại phiên đăng nhập; cân nhắc tính theo phiên thay vì IP (thay đổi nhỏ ở BE) |
| Bộ nhớ tăng ở lượt chạy dài (SP-04) | Có thể phải khởi động lại BE sau nhiều ngày | Đo lại dài hơn (Mục 5) |
| E2E chạy trên bản deploy thật | Dữ liệu thử có thể lẫn với dữ liệu thật | Chi nhánh thử riêng, ngày chơi xa, khóa / ẩn sau mỗi đợt |

## 9. Số liệu khối lượng

Đếm ngày 03/12 trên nhánh làm việc, không tính commit merge:

| Repo | Commit từ 01/09 | Trong đó từ 01/11 |
| :--- | ---: | ---: |
| TADSS-Runtime (mã + tài liệu) | 228 | 46 |
| SmashCourt-BE | 73 | 27 |
| smashcourt-fe | 13 | 9 |
| SmashCourt-AI | 8 | 3 |

Mọi quyết định thiết kế của Phase 6 (P6-01…P6-71) được ghi kèm lý do và truy vết tới mã, test trong spec Phase 6.
