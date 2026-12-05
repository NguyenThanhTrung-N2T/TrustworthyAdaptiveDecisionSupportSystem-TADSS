# Epic 6B — F17: Playwright E2E-01…E2E-25 trên FE Vercel + bản deploy — Plan

| | |
| :--- | :--- |
| **Trạng thái** | Plan viết 03/12/2026. **T1, T2, T3, T3b, T4 xong 03/12** (khung, dữ liệu, helper, báo cáo E2E có ảnh, nhóm A đạt 11/11), **T5 xong 05/12** (nhóm B đạt 10/10; lượt gộp A + B 05/12 00:35 đạt 20/20); kết quả ở Mục 7. 05/12 thêm: sửa bốn lỗi FE lộ ra ở nhóm B (F23…F26, P6-75; FE `8ecfe54`, chưa lên production nên E2E-08 vẫn nhận cả `/` lẫn `/auth/login`); bảng "Kiểm thử" tách nguồn Playwright theo file kịch bản (`playwright-smoke` = A, `playwright-approval` = B) để chạy riêng nhóm C không ghi đè A, B. **T6 xong 05/12** (`e2e/specs/business.spec.ts`; nhóm C lượt 6 đạt 15/15 sau khi hai lỗi FE lộ ra ở nhóm C lên production: F27 / P6-76 hộp hủy, F28 / P6-77 nút check-in; Mục 7); 05/12 tối lượt gộp A + B chạy lại 14/15, E2E-07 hỏng vì TADSS treo ở lệnh thua ⇒ P6-78 (BE `406bb28`), deploy xong chạy lại nhóm B 22:26 đạt 10/10; còn T7…T9 |
| **Quyết định** | [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md) dòng **P6-70** (môi trường, IPN giả, giới hạn tốc độ, dữ liệu, thứ tự chạy); **P6-72** (rà kịch bản theo mã thật 03/12: khách mới mỗi lượt, dọn bằng hủy, ngày chơi, outcome kiểm dồn); **P6-73** (file kết quả HTML có ảnh từng bước cho E2E, file kết quả từng lượt đo hiệu năng, bản tổng có link sang); P6-69 (bỏ MSW, thêm E2E-15…E2E-25) |
| **Kịch bản** | [E2E_TEST_SPECIFICATION.md](../docs/research/E2E_TEST_SPECIFICATION.md) Mục 5 (từng bước), Mục 3 (dữ liệu), Mục 3.6 (chuẩn bị, K-SC6); danh mục và tiêu chí tóm tắt ở methodology Mục 4.8 |
| **Việc của handoff FE** | F17 ([PHASE6_FE_HANDOFF.md](PHASE6_FE_HANDOFF.md) Mục 4.1) |

## 1. Môi trường của đợt chạy

| Thành phần | Ở đâu | Ghi chú |
| :--- | :--- | :--- |
| FE | `https://smashcourt-ai.vercel.app` (Vercel production) | Biến `E2E_BASE_URL`; trước mỗi đợt ghi commit FE đang chạy (trang Deployments của Vercel) |
| BE, TADSS, AI | Bản deploy trên máy nhóm (`SmashCourt-BE/deploy/docker-compose.yml`) | BE công khai qua ngrok cho trình duyệt; công cụ test gọi thẳng `http://127.0.0.1:8080` (không tốn quota ngrok) |
| DB SmashCourt | PostgreSQL của bản deploy, `127.0.0.1:15432`, database `smashcourt` | Chép từ `tadss-dev` bằng `deploy/seed-db.sh`; chuỗi kết nối chỉ đưa vào lúc chạy (`E2E_DB_URL`) |
| Thanh toán | IPN và trang quay về giả, ký HMAC-SHA512 bằng khóa sandbox của bản deploy | Khóa đọc lúc chạy từ file bí mật của deploy vào biến `E2E_VNPAY_HASH_SECRET`, `E2E_VNPAY_TMN_CODE`; không in, không lưu |
| Email | SMTP thật của bản deploy | Bước "email gửi khách" chỉ ghi nhận qua log BE; địa chỉ `@smashcourt.test` không nhận thư, thư báo lỗi dội về hộp gửi là bình thường |

Giới hạn tốc độ của BE giữ nguyên (`appsettings.json` `RateLimiting`; khóa theo người dùng khi đã đăng nhập, theo IP thật khi chưa, BE tin `X-Forwarded-For` của ngrok):

| Policy | Giới hạn | Ảnh hưởng tới test | Cách làm |
| :--- | :--- | :--- | :--- |
| `Login` | 5 / phút / IP | Mỗi vai trò đăng nhập một lần | Project `setup` đăng nhập lần lượt, cách nhau 13 s, lưu `storageState` theo vai trò |
| `Sensitive` (`/api/auth/refresh`) | 10 / phút / IP | Mỗi lần tải đầy đủ một trang gọi refresh một lần (access token chỉ ở bộ nhớ) | Trong kịch bản chuyển trang bằng `window.next.router.push`; helper `fullLoad` giữ khoảng cách ≥ 6,5 s giữa hai lần tải đầy đủ |
| `Booking` | 20 / phút / người | Kịch bản tạo nhiều đơn cho một khách | Dựng đơn nền bằng API với khách khác hoặc giãn nhịp |

## 2. Dữ liệu thử

Theo bí danh của đặc tả E2E Mục 3.1, có hai chỗ lệch do ràng buộc của BE:

- **Chi nhánh thử riêng `CN-A`, `CN-B`** (tên "SmashCourt E2E A / B"): mỗi chi nhánh chỉ có một Quản lý (`BranchManagerService`: gán người mới thì gỡ người cũ), nên không gán Quản lý thử vào chi nhánh thật. Mỗi chi nhánh thử có ít nhất 5 sân thường + 2 sân VIP (giá VIP tối đa 350.000 đ/giờ ⇒ N1 = 2 sân VIP × 3 giờ cao điểm ≥ 2.000.000 đ), giờ mở cửa 06:00 – 22:00 (khung giờ có giá `time_slots` của hệ thống chỉ 06:00 – 22:00; kịch bản chơi hôm nay chạy trước khoảng 21:00), bảng giá có ranh giới thấp điểm / cao điểm (E2E-24), hai dịch vụ bán tại quầy, `PROMO-PCT` (10 %, trần 50.000 đ). Chính sách hủy dùng chung của hệ thống: trước 24 giờ hoàn 100 %, trước 2 giờ hoàn 50 %, dưới 2 giờ 0 %. Sau đợt: chi nhánh `INACTIVE` để khách thật không thấy.
- **`MGR-A2` thay bằng `OWNER-1`** ở E2E-07, E2E-10: không thể có hai Quản lý cùng chi nhánh; OWNER duyệt được mọi chi nhánh nên vẫn kiểm được hai người cùng duyệt một đơn.

| Bí danh | Dựng thế nào |
| :--- | :--- |
| `OWNER-1`, `MGR-A1`, `MGR-B1`, `STAFF-A1` | Tạo tài khoản bằng SQL (bcrypt hệ số 11 như BE), email cố định `e2e-owner@`, `e2e-mgr-a1@`… `@smashcourt.test`; gán chi nhánh bằng SQL `user_branches` (chi nhánh thử chỉ có người của bộ test; BE không cache nên thấy ngay; vẫn giữ hai index của BE: một Quản lý / chi nhánh, một chỗ làm / người) |
| `CUS-STD`, `CUS-RACE` | Hạng thấp nhất, lịch sử sạch. Bản deploy bật giảm cọc giờ thấp điểm (P6-59) cho STANDARD/SILVER sạch lịch sử ⇒ số cọc kỳ vọng tính theo giờ của slot (đặc tả E2E Mục 3.3) |
| `CUS-SLV` | Gán hạng thứ hai (`customer_loyalty`) |
| `CUS-REVIEW` | 2 booking `NO_SHOW` đã kết thúc (điều kiện N2) |
| `CUS-EXPIRY` | ≥ 5 booking hết hạn thanh toán, nhiều hơn số booking hoàn tất (điều kiện R) |
| `CUS-NOSHOW` | Đúng 1 booking `NO_SHOW` đã kết thúc (E2E-20: thêm một lần không đến thật là đủ ngưỡng 2) |

Mật khẩu: một chuỗi ngẫu nhiên mỗi lần dựng, chỉ ghi vào `e2e/.auth/secret.json` (đã có trong `.gitignore`), không in.

**Lịch sử khách (P6-72).** Lịch sử là đầu vào của TADSS, nên:

- **mỗi lượt chạy tạo tài khoản khách mới** (email có mã lượt, ví dụ `e2e-<run>-std@smashcourt.test`); tài khoản nhân viên, Quản lý, chủ dùng lại;
- **không để đơn của khách dùng chung hết hạn thanh toán**: khách STANDARD / SILVER mất mức cọc giờ thấp điểm ngay lần hết hạn đầu và bị `REJECTED` từ lần thứ 5. Đơn thừa dọn bằng **hủy** (helper `api.ts`); đơn cố ý hết hạn ở E2E-17 là của `CUS-RACE` (đặc tả E2E Mục 4.6).

**Ngày chơi.** Kịch bản không cần giờ gần đặt từ 20 ngày tới. Kịch bản phải chơi ngay đặt **hôm nay**, slot ở mốc 30 phút kế tiếp: E2E-04, 09, 15, đơn thứ ba của 16, 20, 22, 24 bước 2, 25. Tỷ lệ cọc kỳ vọng của các đơn hôm nay tính theo giờ của slot (cao điểm / thấp điểm).

Dọn sau đợt: hủy đơn còn mở, khóa tài khoản `e2e-*` (`INACTIVE`), chi nhánh thử `INACTIVE`. Lệnh dựng / dọn chạy lại được nhiều lần (idempotent).

## 3. Cấu trúc mã (`smashcourt-fe/e2e/`)

```
e2e/
  playwright.config.ts     # baseURL = E2E_BASE_URL, 1 worker, retries 0; project seed (teardown: cleanup) → auth → e2e
  tsconfig.json            # riêng cho e2e (tsconfig gốc của Next bỏ thư mục e2e)
  setup/
    env.ts                 # biến môi trường; thiếu thì đọc file bí mật của bản deploy (smashcourt-deploy.env), không in giá trị
    seed.ts, cleanup.ts    # dựng / dọn dữ liệu Mục 2 (SQL qua `pg` trong một transaction; dọn hủy đơn bằng API OWNER)
    seed.setup.ts, cleanup.setup.ts  # project seed / cleanup gọi hai hàm trên
    auth.setup.ts          # project auth: đăng nhập từng vai trò qua giao diện, lưu .auth/<vai-trò>.json
  helpers/
    actors.ts              # fixture actor(alias): context đã đăng nhập; ghi lại storageState sau test (BE xoay refresh token); video + trace giữ khi hỏng
    nav.ts                 # điều hướng phía client, fullLoad có giãn nhịp
    vnpay.ts               # ký IPN / trang quay về (HMAC-SHA512 như BE `VnPayGateway`)
    db.ts                  # rút hạn (SQL ở handoff Mục 4.4), đọc booking / payment / refund, K-DEC / K-OVR / K-OUT (database tadss)
    api.ts                 # gọi BE 127.0.0.1:8080: apiFor(context) dùng chung refresh cookie với trình duyệt (không làm nhau đăng xuất); apiLogin chỉ ở bước dọn
    toasts.ts              # đếm toast trong vùng "Thông báo hệ thống"
    step.ts                # bước có tên dễ hiểu + ảnh chụp sau bước (test.step + attach JPEG), dùng trong mọi kịch bản (P6-73)
    sc6.ts                 # ghi t_start / t_end, gọi `dotnet test --filter Category=Staging` trỏ DB bản deploy
  reporters/
    html-report.ts         # reporter P6-73: results/BAO_CAO_E2E_MOI_NHAT.html tự chứa (ảnh nhúng), bản có ngày giờ ở results/reports/ (giữ 5)
  specs/
    home.spec.ts           # khung T1/T3: trang chủ, khách đã đăng nhập, IPN giả ⇒ PAID_ONLINE
    smoke.spec.ts          # nhóm A (Gate M7)
    approval.spec.ts       # nhóm B
    business.spec.ts       # nhóm C
    system.spec.ts         # nhóm D (đụng trạng thái chung, chạy cuối)
```

Gói thêm (devDependencies): `@playwright/test`, `pg`, `@types/pg`, `bcryptjs`; trình duyệt `npx playwright install chromium` (một lần). Lệnh: `npm run test:e2e` (dựng dữ liệu → đăng nhập → kịch bản → dọn → báo cáo), `npm run test:e2e -- --grep @smoke`; chỉ dựng `-- --project=seed --no-deps`, chỉ dọn `-- --project=cleanup --no-deps`; `E2E_KEEP_DATA=1` giữ dữ liệu, `E2E_KEEP_ARTIFACTS=1` giữ video / trace cả khi đạt. Kết quả: `e2e/results/BAO_CAO_E2E_MOI_NHAT.html` (P6-73), reporter tự nạp `perf/board.py playwright --report` của TADSS. Không thêm vào CI của FE (cần máy deploy và bí mật).

## 4. Kịch bản theo nhóm

| Nhóm | Kịch bản | Cần gì đặc biệt |
| :--- | :--- | :--- |
| **A — smoke, Gate M7** | E2E-01 (APPROVED → trả cọc), E2E-02 (chờ duyệt → duyệt → trả), E2E-03 (từ chối), E2E-04 (hết hạn duyệt), E2E-14 (REJECTED) | IPN giả; rút hạn duyệt bằng SQL |
| **B — duyệt cọc** | E2E-07 (hai người cùng duyệt: `MGR-A1` + `OWNER-1`), E2E-08 (phạm vi chi nhánh), E2E-10 (realtime hàng chờ), E2E-12 (hai tab), E2E-13 (đặt tại quầy), E2E-23 (cọc lẻ 7,15 %) | Hai context trình duyệt song song trong một test |
| **C — nghiệp vụ** | E2E-09, E2E-15…E2E-19, E2E-21, E2E-22, E2E-24, E2E-25 | E2E-17: hai khách; E2E-18, 19: hai link VNPay; E2E-24: `timezoneId` khác giờ VN và `page.clock` cho mốc 23:50. Chạy trong giờ mở cửa của chi nhánh thử; outcome `COMPLETED` của E2E-09, 15 chỉ có sau giờ kết thúc chơi ⇒ K-OUT kiểm dồn cuối nhóm |
| **D — trạng thái chung (cuối, tuần tự)** | E2E-05 (tắt / bật cờ bằng `deploy/tadss-flag.sh`), E2E-06 (`docker stop` / `start tadss-runtime`), E2E-11 (TADSS lỗi khi duyệt rồi thử lại), E2E-20 (chờ thật khoảng 1 giờ: đánh `NO_SHOW` sau giờ bắt đầu 15 phút, lịch sử chỉ tính sau giờ kết thúc) | Chạy ngoài giờ có người dùng nhưng trong giờ mở cửa của chi nhánh thử; đặt đơn E2E-20 đầu nhóm để chờ song song với E2E-05, 06, 11; sau nhóm cờ về `on`, TADSS `healthy` |

Sau mỗi nhóm: K-SC6 cho khoảng `[t_start; t_end]` của nhóm, kết quả vào `test-results/e2e/sc6-<nhóm>.json`.

## 5. Task

- [x] **T1** Khung: thêm gói, `playwright.config.ts`, `env.ts`, `npm run test:e2e`; một test mở trang chủ Vercel đạt.
- [x] **T2** Dữ liệu: `seed.ts` / `cleanup.ts` theo Mục 2, chạy hai lần liền không lỗi; kiểm bằng SQL đủ tài khoản, hạng, lịch sử, chi nhánh thử, khuyến mãi.
- [x] **T3** Helper: `auth.setup.ts` (không chạm 429), `nav.ts`, `vnpay.ts` (một IPN giả đưa đơn thử sang `PAID_ONLINE`), `db.ts`, `api.ts`, `toasts.ts`, `sc6.ts`.
- [x] **T3b** Báo cáo E2E (P6-73): `step.ts` + `reporters/html-report.ts`; chạy test trang chủ của T1 có cố ý một bước hỏng ⇒ file mở được, đủ ảnh từng bước, ca hỏng có lỗi + ảnh lúc hỏng, chỉ còn 5 bản cũ; `board.py playwright` ghi đường dẫn báo cáo, bản tổng có link.
- [x] **T4** Nhóm A (Gate M7) đạt, K-SC6 `PASS`.
- [x] **T5** Nhóm B đạt.
- [x] **T6** Nhóm C đạt. Kịch bản nhóm C viết ở **file riêng** (không thêm vào `smoke.spec.ts` / `approval.spec.ts`): từ 05/12 bảng "Kiểm thử" giữ mỗi file kịch bản một nguồn `playwright-<file>`, nên chạy riêng nhóm C (`npx playwright test -c e2e/playwright.config.ts e2e/specs/<file nhóm C>`) chỉ ghi phần nhóm C, kết quả và báo cáo nhóm A, B giữ nguyên.
- [ ] **T7** Nhóm D đạt; cờ và TADSS về trạng thái thường.
- [ ] **T8** Ghi kết quả: handoff F17, methodology 4.8 / `board.py` (nhóm giao diện), Evidence Pack (video, trace, JSON K-SC6); dọn dữ liệu (Mục 2).
- [ ] **T9** Báo cáo từng lượt đo hiệu năng (P6-73, làm cùng đợt vì dùng chung khung báo cáo): cuối `perf.sh run` sinh `KET_QUA.html` trong thư mục lượt (kết luận bằng lời, biểu đồ SVG p95 / yêu cầu mỗi giây / tỷ lệ lỗi / CPU / RAM theo phút từ `raw.csv.gz` và `resources.json`), chép thành `perf/results/BAO_CAO_HIEU_NANG_MOI_NHAT.html`, bản tổng có link; pytest cho phần sinh báo cáo; thử trên một lượt có sẵn trong `perf/results/k6/`.

## 6. Rủi ro

| Rủi ro | Cách giảm |
| :--- | :--- |
| 429 ở refresh làm test bị đẩy về trang đăng nhập | `storageState`, điều hướng phía client, `fullLoad` giãn nhịp (Mục 1); lỗi 429 ghi rõ trong báo cáo thay vì coi là lỗi FE |
| Đồng hồ DB và máy chạy test lệch vài giây | Chờ theo trạng thái trên giao diện, không chờ cố định (bài học T11b của handoff 4.4) |
| Dữ liệu thử lẫn vào màn hình khách thật | Chi nhánh thử riêng (chỉ `ACTIVE` trong lúc chạy), khóa / ẩn sau đợt |
| Lịch sử khách của lượt trước hoặc của kịch bản trước làm đổi quyết định TADSS | Khách mới mỗi lượt; dọn đơn bằng hủy, không để hết hạn (Mục 2) |
| Nhóm D làm gián đoạn bản deploy | Chạy cuối, ngoài giờ; mạch ngắt của BE (P6-57) đã kiểm ở SP-09 |

## 7. Kết quả thực hiện

### T1–T3, T3b (03/12/2026) ✅

- **Mã:** `smashcourt-fe/e2e/` theo Mục 3 (chưa commit). FE: thêm 4 gói dev, lệnh `test:e2e`, tsconfig gốc bỏ `e2e`, `.gitignore` bỏ `e2e/.auth/`, `e2e/results/`. TADSS: `board.py playwright --report`, mục "Báo cáo chi tiết" trong `BAO_CAO_MOI_NHAT.html` (`perf/testboard/report.py`, 2 test mới).
- **Chạy trên bản deploy:** dựng dữ liệu hai lần liền đạt (lần đầu lộ ràng buộc chống trùng giờ `excl_booking_courts_no_overlap` ⇒ dòng sân của lịch sử dựng sẵn để `is_active = false`, lịch sử vẫn đếm); đăng nhập 10 vai trò qua giao diện Vercel 2 phút 42 giây; IPN giả đưa đơn thử sang `PAID_ONLINE`, trang kết quả FE hiện đúng mã đơn; dọn: đơn thử hủy (`STAFF_CANCELLED`, không vào lịch sử khách), 2 chi nhánh thử, tài khoản `e2e-*`, khuyến mãi `E2E-PCT` về `INACTIVE`.
- **Báo cáo P6-73:** lượt có một bước hỏng cố ý (`E2E_DEMO_FAIL=1`) cho file 443 KB, 14 ảnh nhúng, kết luận "CHƯA ĐẠT: 1/2 kịch bản hỏng", bước hỏng có lời giải thích + ảnh lúc hỏng + video / trace; bản tổng có link sang.
- **Phát hiện khi làm:**
  - Bảng giá hệ thống chỉ 06:00 – 22:00 ⇒ chi nhánh thử mở 06:00 – 22:00 (Mục 2, đặc tả E2E Mục 3.2).
  - Đăng nhập thu hồi mọi refresh token cũ của người đó và mỗi lần refresh cấp token mới ⇒ fixture `actor` ghi lại storageState sau mỗi test; helper API dùng chung refresh cookie với context trình duyệt. Gọi `apiLogin` trong lúc trình duyệt của cùng vai trò đang mở sẽ làm trình duyệt bị đăng xuất.
  - Phản hồi IPN của BE là JSON camelCase (`rspCode`, `message`).
  - Playwright gắn ảnh `attach` vào bước con `test.attach` ⇒ reporter gom ảnh từ bước con.
  - Trong lúc chạy, khách thật thấy hai chi nhánh "SmashCourt E2E A / B" ở bước chọn chi nhánh (đã ghi ở rủi ro Mục 6; dọn xong thì ẩn).

### T4 — nhóm A (03/12/2026 tối) ✅

- **Mã:** `e2e/specs/smoke.spec.ts` (E2E-01 + V1–V3, E2E-02, E2E-03, E2E-04, E2E-14, K-OUT, K-SC6), helper mới `helpers/booking-ui.ts` (đặt sân bốn bước bằng kéo chuột trên lưới giờ, chặn trang VNPay thật), `helpers/slots.ts` (giờ VN, giờ cao điểm TADSS, tỷ lệ cọc kỳ vọng, làm tròn VND, đọc ngày giờ `dd/MM/yyyy` của BE), `helpers/group.ts` (mốc K-SC6 và outcome kỳ vọng lưu ra file vì worker khởi động lại sau test hỏng).
- **Kết quả:** lượt 6 đạt 11/11 (dựng dữ liệu, đăng nhập, 8 kịch bản, dọn), 10,2 phút; K-SC6 `PASS` (9 đơn, 9 quyết định, 0 vi phạm; `orphanCheckError` vì schema `tadss` ở database khác, đúng như dự kiến); K-OUT đạt. E2E-04 chạy kiểu rút hạn duyệt bằng SQL (buổi tối không còn slot hôm nay cách hạn duyệt 3–10 phút), ban ngày tự chuyển sang hết hạn thật; ép SQL bằng `E2E_APPROVAL_EXPIRY=sql`.
- **Lỗi thật phát hiện:** E2E-03 lượt 1 — lệnh từ chối đầu tiên sau khi CD triển khai lại TADSS mất 940 ms (đường override chưa được làm nóng), BE hết 800 ms nên trả 503 dù TADSS đã ghi ⇒ **P6-74** (BE `TadssConfig:OverrideTimeoutMs` 3000 ms; chưa deploy).
- **Bài học viết test:** đổi ngày ở bước 3 thì FE tải lại lưới giờ từng sân (khoảng 0,5 s mỗi sân qua ngrok); kéo ngay sau đó thì lưới vẽ lại và bỏ lựa chọn ⇒ helper chờ response `time-grid` của ngày mới và kéo lại nếu thanh "Tạm tính" chưa hiện; chờ tổng tiền khác 0 trước khi sang bước xác nhận. Màn đặt sân viết "đ", màn kết quả viết "₫". Cọc 50 % thì tiền cọc và phần còn lại trùng số ⇒ kiểm theo nhãn dòng. Mạng chậm (tải trang Vercel 2–8 s) làm hỏng bước đăng nhập ⇒ chờ chuyển trang sau đăng nhập 60 s.

### T5 — nhóm B (04–05/12/2026) ✅

- **Mã:** `e2e/specs/approval.spec.ts` (E2E-07, E2E-08, E2E-10, E2E-12, E2E-13, E2E-23, K-SC6), `helpers/scenario.ts` (slot trên chi nhánh thử, đọc response, K-DEC, dòng hàng chờ: tách từ `smoke.spec.ts`), `api.ts` gọi "thô" không ném lỗi (kiểm 401 / 403 không theo envelope), `db.ts` thêm `approval_resolved_by`, khoản hoàn, đếm quyết định (K-NODEC), `toasts.ts` kiểm toast đã tự tắt. Nhóm B đặt slot 21 ngày tới (nhóm A 20 ngày) để hai nhóm không tranh sân.
- **Kết quả:** lượt 8 đạt 10/10 (dựng dữ liệu, đăng nhập, 7 kịch bản, dọn), 8 phút; K-SC6 `PASS` (10 đơn, 9 quyết định, 0 vi phạm). E2E-07 cả hai lượt đúng một 200 + một 409 `APPROVAL_ALREADY_RESOLVED`, đúng một override ghi ở TADSS, người thua thấy toast lỗi; E2E-10 cắt WebSocket bằng `page.routeWebSocket` + offline, ngăn "Trung tâm thông báo" báo mất kết nối / đang kết nối lại, sau khi nối lại FE tải lại hàng chờ, badge N + 1; E2E-12 log TADSS đúng một request override; E2E-23 F = 4.256.000 đ (2 sân VIP × 4 giờ, hạng Bạc giảm 5 %), cọc 7,15 % = 304.304 đ khớp ở hộp duyệt, trang kết quả, chi tiết, link VNPay, DB, "Cần hoàn". Nhóm A chạy lại sau khi tách helper: 11/11.
- **Hành vi FE ghi nhận** (05/12 đã sửa ba điểm đầu cùng Modal thiếu `role="dialog"`: P6-75, việc F23…F26 ở `PHASE6_FE_HANDOFF.md`; bản production chưa có nên E2E-08 vẫn nhận cả `/` lẫn `/auth/login`, siết lại chỉ nhận `/` sau F18):
  - `RoleGuard` coi mọi lỗi khi refresh là hết phiên: lỗi mạng tạm thời (request refresh không tới BE) làm người dùng bị đăng xuất dù refresh token còn hiệu lực.
  - Tải đầy đủ đường dẫn của vai trò khác (nhân viên / khách mở `/manager/booking-approvals`): refresh xong thấy sai vai trò thì xóa phiên và đưa về `/auth/login` (chỉ khi access token đã có trong bộ nhớ mới đưa về `/`). Không lộ dữ liệu (API vẫn 403), nhưng người dùng bị đăng xuất.
  - `Input` dùng chung không gắn nhãn với ô nhập (thiếu `htmlFor` / `id`), nên `getByLabel` và trình đọc màn hình không nhận được nhãn (màn đặt tại quầy).
  - Đơn chờ duyệt mới gửi `BookingCreated` tới nhân viên chi nhánh (toast "Booking #… của … đã được tạo (Chờ duyệt cọc).", BE `BookingNotificationService`): đúng thiết kế, không phải sự kiện hàng chờ, nên E2E-10 bước 5 kiểm "không gọi API hàng chờ, không toast nào khác".
- **Bài học viết test:** mạng Wi-Fi rớt từng đợt (lượt 04/12: mất 15 % gói tới router) ⇒ đăng nhập thử lại khi `requestfailed`, fixture giữ `auth.persistedUser` khi ghi storageState để một lần rớt mạng không làm hỏng dây chuyền, `fullLoad` tải lại một lần khi bị đẩy về trang đăng nhập (ghi chú vào báo cáo). Toast tự tắt sau 4 s mà hai response đua về lệch nhau ⇒ dùng bộ ghi toast. BE giới hạn `pageSize` 1…50. Modal dùng chung không có `role="dialog"`. Docker Desktop không tự bật khi khởi động máy ⇒ kiểm `docker info` trước khi chạy.
- **Lượt gộp A + B chạy lại (05/12 19:45, sau F23…F28 trên production):** 14/15 đạt; E2E-08 siết lại chỉ nhận trang chủ của vai trò (`/staff`, `/bookings/new`) vì F24 đã lên production. **E2E-07 hỏng:** người thua nhận 503 `TADSS_UNAVAILABLE` thay vì 409. Log bản deploy: lệnh ghi đè của người thua tới TADSS, thua ở ràng buộc duy nhất rồi treo khoảng 6,4 giây (health check vẫn bình thường), BE hết `OverrideTimeoutMs` 3 giây. Không tái hiện được ở máy local (60 lượt đua) ⇒ nguyên nhân phía TADSS còn mở; BE phòng thủ bằng **P6-78** (đọc lại đơn khi gặp 503 loại TADSS, đơn đã được xử lý ⇒ 409). BE `406bb28` lên deploy 22:25, chạy lại nhóm B đạt **10/10** (9,4 phút; E2E-07 hai lượt người thua nhận 409 ngay vì TADSS trả `IDEMPOTENCY_KEY_REUSE` / `ALREADY_OVERRIDDEN` kịp, lượt này không treo nên nhánh đọc lại của P6-78 chưa được dùng trên deploy, chỉ được kiểm bằng test HTTP của BE).
- **Ảnh báo cáo (05/12 tối):** ảnh "Sau bước" của bước đăng nhập trắng vì FE về `/` (trang trống) rồi mới chuyển sang trang của vai trò ⇒ `auth.setup.ts` chờ tới trang đích; `step.ts` chờ khung xương / "Đang xác thực..." và hiệu ứng có hạn chạy xong trước khi chụp; trang VNPay giả in số tiền, mã giao dịch, nội dung, hạn thanh toán của link FE đã mở. Báo cáo A, B đã ra lại có ảnh đủ; báo cáo nhóm C vẫn là bản 16:00 (6 ảnh đăng nhập trắng), cần chạy lại ban ngày.
- **E2E-12 (đếm request override trong log TADSS):** trên máy deploy `docker logs --since` (và `--tail` dài hơn khoảng 5.000 dòng) trả rỗng không báo lỗi ⇒ helper đọc `-t --tail 4000` rồi tự lọc theo mốc, log rỗng hoặc không phủ tới mốc thì báo lỗi thay vì đếm 0.

### T6 — nhóm C (05/12/2026) ✅

- **Mã:** `e2e/specs/business.spec.ts` (E2E-09, E2E-15, E2E-16, E2E-17, E2E-18, E2E-19, E2E-21, E2E-22, E2E-24, E2E-25, K-OUT, K-SC6; slot xa 22 ngày tới), helper mới `helpers/staff.ts` (ngăn chi tiết đơn của nhân viên: check-in, thêm dịch vụ, check-out, hủy, xác nhận hoàn; hàng chờ hoàn tiền; bảng tóm tắt; đặt tại quầy; chờ cửa sổ check-in), `helpers/booking-ui.ts` tách `openTimeGrid` / `selectOnGrid` (E2E-17 mở lưới giờ rồi chờ cập nhật realtime trước khi chọn).
- **Lượt 1 (05/12 12:23–13:01):** 8/15 đạt (dựng dữ liệu, đăng nhập, E2E-09, E2E-17, E2E-21, K-OUT, K-SC6 `PASS`, dọn). Bảy hỏng:
  - **Lỗi thật FE — E2E-16:** hộp hủy của khách báo "Không được hoàn tiền" cho đơn còn 2,7 giờ (chính sách: 50 %). Nguyên nhân: `fetchCancelPolicies` gọi `fetch` thẳng, thiếu header ngrok ⇒ CORS ⇒ hook tự điền mốc viết cứng sai ⇒ **P6-76**, việc F27 (đã sửa, chờ phát hành F18 để chạy lại).
  - **E2E-25:** hỏng kéo theo (đơn của E2E-16 chưa được hủy nên còn giữ sân 4).
  - **Lỗi viết test (đã sửa):** E2E-15 "Tiết kiệm" khớp hai phần tử; E2E-18 biên hạn thanh toán sau IPN lỗi chưa tính thời gian chuyển trang của `payFake` (lệch 4,8 s); E2E-19 đọc modal chi tiết trước khi dòng "Đã hoàn" tải xong (đọc số tiền nay chờ tới khi hiện, bỏ qua phần ngoặc như "(50%)" sau nhãn); E2E-22 khách hạng Bạc mới dựng chưa có đơn ở chi nhánh A nên nhân viên không tìm được (BE chỉ cho STAFF / BRANCH_MANAGER tìm khách đã có đơn ở chi nhánh mình, đúng thiết kế) ⇒ bước chuẩn bị tạo một đơn rồi hủy; E2E-24 trường của BE là `breakdown`, không phải `breakDown`.
- **Lệch đặc tả E2E (theo mã thật, ghi lại cho Mục 5 của đặc tả):** FE và BE chỉ cho thêm dịch vụ khi đơn đã check-in (`IN_PROGRESS`), nên E2E-09 / E2E-15 làm check-in ⇒ thêm dịch vụ ⇒ check-out; hộp xác nhận check-out không hiện số cần thu, số này đọc ở dòng "Còn phải thu khi check-out" của ngăn chi tiết ngay trước khi bấm.
- **Bài học viết test:** lệnh `date` của Git Bash bỏ qua `TZ` (in giờ UTC) ⇒ xem giờ VN bằng `created_at` của DB hoặc `vnMinutesNow()`; slot hôm nay không sớm hơn giờ mở cửa 06:00 (`todayStart`); đơn "hủy còn 2–24 giờ" đặt hôm nay ở mốc cách lúc chạy ≥ 3 giờ thay vì 08:00 ngày mai, chạy được tới khoảng 18:00.
- **Lượt 2 (05/12 13:14, sau khi F27 lên production qua PR #8):** E2E-16 đạt (hộp hủy đúng 50 % / 22.500 đ), E2E-09, 17, 19, 21, 25 đạt; E2E-15, E2E-24 hỏng vì `getInvoice` không lấy cột tiền sân / giảm hạng / khuyến mãi (đọc ra NaN, giao diện vẫn khớp BE), E2E-22 đọc "Tạm tính" vướng dòng "1 slot · 1 sân đã chọn", E2E-18 so hạn link với hạn lúc tạo đơn trong khi nút "Thanh toán cọc ngay" của đơn đặt qua API gọi `retry-payment` kéo hạn (P6-02) ⇒ đã sửa test. Lượt dừng lúc chờ K-OUT để chạy lại ngay (bước dọn không chạy ⇒ đơn sót).
- **Lượt 3 (05/12 13:29):** E2E-15, 16, 17, 19, 21, 24, 25 đạt; E2E-18 hỏng vì đơn sót của lượt 2 giữ slot; E2E-22 đọc tổng lúc FE đang tính lại sau khi chọn mã (đã sửa: chờ hết "Đang tính..." và dòng tổng có số); **lỗi thật FE — E2E-09:** nút "Xác nhận đến" không tự hiện khi tới cửa sổ check-in nếu ngăn chi tiết mở từ trước ⇒ **P6-77**, việc F28 (đã sửa; helper `checkIn` chờ nút tối đa 45 giây vì FE tính lại mỗi 30 giây).
- **Lượt 4, 5 (05/12 14:15, 14:27; sau khi F28 lên production qua PR #9):** dừng lượt 3 trong lúc chờ K-OUT, chạy riêng bước dọn (`--project=cleanup --no-deps`, hủy 2 đơn sót) rồi chạy lại. Ba lỗi viết test, đã sửa: E2E-22 `innerText` trả chữ đã qua CSS `uppercase` ("TỔNG THANH TOÁN") ⇒ tìm số tiền theo nhãn không phân biệt hoa thường; E2E-21 `fillWalkIn` chờ dòng "Tổng thanh toán" trong khi FE chỉ hiện dòng này khi có giảm hạng hoặc khuyến mãi ⇒ chỉ chờ khi đã chọn mã; E2E-09 trang nhân viên mở sẵn ~15 phút chờ cửa sổ check-in nên access token hết hạn: FE nhận 401, tự `refresh` rồi gửi lại lệnh check-in (đúng), nhưng test bắt response 401 đầu tiên ⇒ `waitForPost` bỏ qua 401. Lượt 4, 5 dừng sau E2E-25 để chạy lại ngay, không chờ K-OUT.
- **Lượt 6 (05/12 14:56–16:00) ✅:** **15/15 đạt** (dựng dữ liệu, đăng nhập, 10 kịch bản, K-OUT, K-SC6 0 vi phạm, dọn), 1 giờ 4 phút: E2E-09 21 phút (chờ cửa sổ check-in, đi qua lần đổi token), K-OUT 34,5 phút (chờ outcome COMPLETED của E2E-09, E2E-15 tới 12 phút sau giờ kết thúc chơi 16:00). Không lộ thêm lỗi FE / BE ngoài F27, F28.
- **Dữ liệu sót:** đơn thử `BK-20261205-000573` (E2E-09 của lượt 5, chi nhánh thử A, sân 1, 15:00–15:30): lượt 5 dừng ngay sau khi FE gửi lại check-in thành công, nên đơn ở `IN_PROGRESS`; quá giờ chơi BE chuyển sang `PENDING_PAYMENT`, bước dọn không hủy được (400). Không giữ slot tương lai, K-SC6 không tính; chi nhánh thử đã khóa. Xử lý tay khi cần (nhân viên "Hoàn tất thanh toán"). **Đã dọn 05/12 22:45:** bước dọn nay gặp đơn `PENDING_PAYMENT` thì gọi `POST /api/bookings/{id}/complete-payment` bằng quyền chủ (như nhân viên thu tiền ở quầy, BE không cho hủy đơn đã chơi); chạy `--project=seed --reporter=list` (dựng dữ liệu mở khóa tài khoản, rồi dọn) ⇒ đơn `COMPLETED`, thu đủ 90.000 đ, không còn đơn thử mở.
- **Bài học viết test:** dừng một lượt giữa chừng thì chạy ngay bước dọn riêng; đơn đang chơi bị bỏ qua nên chỉ dừng khi không có kịch bản nào đang giữ đơn đã check-in. Kịch bản chờ lâu trên trang mở sẵn phải chịu được lần đổi token của FE (401 ⇒ refresh ⇒ gửi lại).
