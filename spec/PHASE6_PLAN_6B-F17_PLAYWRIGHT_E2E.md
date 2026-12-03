# Epic 6B — F17: Playwright E2E-01…E2E-25 trên FE Vercel + bản deploy — Plan

| | |
| :--- | :--- |
| **Trạng thái** | Plan viết 03/12/2026, **chưa code**. Bắt đầu sau khi PR FE #6 (`develop` → `master`) được merge và Vercel production đã có bản mới |
| **Quyết định** | [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md) dòng **P6-70** (môi trường, IPN giả, giới hạn tốc độ, dữ liệu, thứ tự chạy); **P6-72** (rà kịch bản theo mã thật 03/12: khách mới mỗi lượt, dọn bằng hủy, ngày chơi, outcome kiểm dồn); P6-69 (bỏ MSW, thêm E2E-15…E2E-25) |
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

- **Chi nhánh thử riêng `CN-A`, `CN-B`** (tên "SmashCourt E2E A / B"): mỗi chi nhánh chỉ có một Quản lý (`BranchManagerService`: gán người mới thì gỡ người cũ), nên không gán Quản lý thử vào chi nhánh thật. Mỗi chi nhánh thử có ít nhất 5 sân thường + 2 sân VIP (giá VIP tối đa 350.000 đ/giờ ⇒ N1 = 2 sân VIP × 3 giờ cao điểm ≥ 2.000.000 đ), giờ mở cửa rộng (ví dụ 05:00 – 23:30) để chạy được buổi tối, bảng giá có ranh giới thấp điểm / cao điểm (E2E-24), hai dịch vụ bán tại quầy, `PROMO-PCT` (10 %, trần 50.000 đ). Chính sách hủy dùng chung của hệ thống: trước 24 giờ hoàn 100 %, trước 2 giờ hoàn 50 %, dưới 2 giờ 0 %. Sau đợt: chi nhánh `INACTIVE` để khách thật không thấy.
- **`MGR-A2` thay bằng `OWNER-1`** ở E2E-07, E2E-10: không thể có hai Quản lý cùng chi nhánh; OWNER duyệt được mọi chi nhánh nên vẫn kiểm được hai người cùng duyệt một đơn.

| Bí danh | Dựng thế nào |
| :--- | :--- |
| `OWNER-1`, `MGR-A1`, `MGR-B1`, `STAFF-A1` | Tạo tài khoản bằng SQL (bcrypt như BE), gán chi nhánh bằng API của OWNER |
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
  playwright.config.ts     # baseURL = E2E_BASE_URL, 1 worker, retries 0, video + trace "retain-on-failure" (lượt chính thức: "on")
  setup/
    env.ts                 # đọc và kiểm biến môi trường bắt buộc, không in giá trị
    seed.ts, cleanup.ts    # dựng / dọn dữ liệu Mục 2 (SQL qua `pg` + API OWNER)
    auth.setup.ts          # project setup: đăng nhập từng vai trò, lưu .auth/<vai-trò>.json
  helpers/
    nav.ts                 # điều hướng phía client, fullLoad có giãn nhịp
    vnpay.ts               # ký IPN / trang quay về (HMAC-SHA512 như BE `VnPayGateway`)
    db.ts                  # rút hạn (SQL ở handoff Mục 4.4), đọc booking / payment / refund, K-DEC / K-OVR / K-OUT (database tadss)
    api.ts                 # gọi BE 127.0.0.1:8080 bằng token của vai trò (dựng đơn nền, hủy đơn thừa)
    toasts.ts              # đếm toast trong vùng "Thông báo hệ thống"
    sc6.ts                 # ghi t_start / t_end, gọi `dotnet test --filter Category=Staging` trỏ DB bản deploy
  specs/
    smoke.spec.ts          # nhóm A (Gate M7)
    approval.spec.ts       # nhóm B
    business.spec.ts       # nhóm C
    system.spec.ts         # nhóm D (đụng trạng thái chung, chạy cuối)
```

Gói thêm (devDependencies): `@playwright/test`, `pg`, `bcryptjs`. Lệnh: `npm run test:e2e` (chạy mọi nhóm), `npm run test:e2e -- --grep @smoke`. Không thêm vào CI của FE (cần máy deploy và bí mật).

## 4. Kịch bản theo nhóm

| Nhóm | Kịch bản | Cần gì đặc biệt |
| :--- | :--- | :--- |
| **A — smoke, Gate M7** | E2E-01 (APPROVED → trả cọc), E2E-02 (chờ duyệt → duyệt → trả), E2E-03 (từ chối), E2E-04 (hết hạn duyệt), E2E-14 (REJECTED) | IPN giả; rút hạn duyệt bằng SQL |
| **B — duyệt cọc** | E2E-07 (hai người cùng duyệt: `MGR-A1` + `OWNER-1`), E2E-08 (phạm vi chi nhánh), E2E-10 (realtime hàng chờ), E2E-12 (hai tab), E2E-13 (đặt tại quầy), E2E-23 (cọc lẻ 7,15 %) | Hai context trình duyệt song song trong một test |
| **C — nghiệp vụ** | E2E-09, E2E-15…E2E-19, E2E-21, E2E-22, E2E-24, E2E-25 | E2E-17: hai khách; E2E-18, 19: hai link VNPay; E2E-24: `timezoneId` khác giờ VN và `page.clock` cho mốc 23:50. Chạy trong giờ mở cửa của chi nhánh thử; outcome `COMPLETED` của E2E-09, 15 chỉ có sau giờ kết thúc chơi ⇒ K-OUT kiểm dồn cuối nhóm |
| **D — trạng thái chung (cuối, tuần tự)** | E2E-05 (tắt / bật cờ bằng `deploy/tadss-flag.sh`), E2E-06 (`docker stop` / `start tadss-runtime`), E2E-11 (TADSS lỗi khi duyệt rồi thử lại), E2E-20 (chờ thật khoảng 1 giờ: đánh `NO_SHOW` sau giờ bắt đầu 15 phút, lịch sử chỉ tính sau giờ kết thúc) | Chạy ngoài giờ có người dùng nhưng trong giờ mở cửa của chi nhánh thử; đặt đơn E2E-20 đầu nhóm để chờ song song với E2E-05, 06, 11; sau nhóm cờ về `on`, TADSS `healthy` |

Sau mỗi nhóm: K-SC6 cho khoảng `[t_start; t_end]` của nhóm, kết quả vào `test-results/e2e/sc6-<nhóm>.json`.

## 5. Task

- [ ] **T1** Khung: thêm gói, `playwright.config.ts`, `env.ts`, `npm run test:e2e`; một test mở trang chủ Vercel đạt.
- [ ] **T2** Dữ liệu: `seed.ts` / `cleanup.ts` theo Mục 2, chạy hai lần liền không lỗi; kiểm bằng SQL đủ tài khoản, hạng, lịch sử, chi nhánh thử, khuyến mãi.
- [ ] **T3** Helper: `auth.setup.ts` (không chạm 429), `nav.ts`, `vnpay.ts` (một IPN giả đưa đơn thử sang `PAID_ONLINE`), `db.ts`, `api.ts`, `toasts.ts`, `sc6.ts`.
- [ ] **T4** Nhóm A (Gate M7) đạt, K-SC6 `PASS`.
- [ ] **T5** Nhóm B đạt.
- [ ] **T6** Nhóm C đạt.
- [ ] **T7** Nhóm D đạt; cờ và TADSS về trạng thái thường.
- [ ] **T8** Ghi kết quả: handoff F17, methodology 4.8 / `board.py` (nhóm giao diện), Evidence Pack (video, trace, JSON K-SC6); dọn dữ liệu (Mục 2).

## 6. Rủi ro

| Rủi ro | Cách giảm |
| :--- | :--- |
| 429 ở refresh làm test bị đẩy về trang đăng nhập | `storageState`, điều hướng phía client, `fullLoad` giãn nhịp (Mục 1); lỗi 429 ghi rõ trong báo cáo thay vì coi là lỗi FE |
| Đồng hồ DB và máy chạy test lệch vài giây | Chờ theo trạng thái trên giao diện, không chờ cố định (bài học T11b của handoff 4.4) |
| Dữ liệu thử lẫn vào màn hình khách thật | Chi nhánh thử riêng (chỉ `ACTIVE` trong lúc chạy), khóa / ẩn sau đợt |
| Lịch sử khách của lượt trước hoặc của kịch bản trước làm đổi quyết định TADSS | Khách mới mỗi lượt; dọn đơn bằng hủy, không để hết hạn (Mục 2) |
| Nhóm D làm gián đoạn bản deploy | Chạy cuối, ngoài giờ; mạch ngắt của BE (P6-57) đã kiểm ở SP-09 |
