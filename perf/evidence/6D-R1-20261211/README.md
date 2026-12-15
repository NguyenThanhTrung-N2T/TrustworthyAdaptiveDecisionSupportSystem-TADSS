# Gỡ bộ máy chính sách trên bản deploy, hai bước — 11–12/12/2026 (OPS-12)

Epic 6D-C, R1 (P6-79), deploy hai bước (P6-83, plan `spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md` Mục 9, bước 1): mã R1 chạy trước trên schema cũ.

| Bước | Kết quả |
| :--- | :--- |
| BE `0981660`: `deploy/docker-compose.yml` đặt `Tadss__Database__ApplyMigrationsOnStartup: "false"` | CI + deploy BE xanh |
| `tadss-flag.sh off` 22:44 ⇒ gộp PR #18 (`develop` `8e14c41`) ⇒ CI + CD tạo lại `tadss-runtime` bằng `sha-8e14c41` | CI 8/8 job xanh; container healthy; `/health/ready` Healthy |
| Schema sau khi khởi động | `__EFMigrationsHistory` vẫn dừng ở `20261206173003_PolicySetsAndDecisionProvenance`, bảng `tadss.policy_sets` còn (không tự migrate, đúng thiết kế) |
| Phát lại **255** quyết định thật của `DefaultDecisionStrategy` 2.2.0 tạo trước đợt A (lọc `created_at < 2026-12-08`, `correlation_id NOT LIKE '6d-%'`; cách dời giờ như OPS-11) | **255 / 255 khớp** trạng thái, tỷ lệ cọc, `reasonCode`, và `strategyName = DefaultDecisionStrategy`; 0 lỗi; 255 bản ghi mới có `policy_set_id` null |
| `tadss-flag.sh on` 23:06 | BE `/health/dependencies`: `tadss` up |

Chạy lại: `python replay.py <thư mục kết quả>` trên máy deploy (cần `docker`, container `smashcourt-postgres`, `smashcourt-be`). Lời gọi mang `correlation_id` `6d-r1-replay-…`. Kết quả không chứa dữ liệu khách.
## Bước 2 — 12/12/2026 (T04): áp migration gỡ schema

| Bước | Kết quả |
| :--- | :--- |
| `pg_dump -Fc` database `tadss` và `smashcourt` trong container `smashcourt-postgres`, lưu **ngoài repo** kèm sha256 (`tadss.dump` `40560c8b…f6ea`, `smashcourt.dump` `ea4cae63…323d`) | Thử khôi phục vào `postgres:17.6-alpine` dùng một lần: số dòng khớp bản thật (795 quyết định, 1 `policy_sets`, 5 migration, 816 đơn) |
| Script `dotnet ef migrations script --idempotent` sinh từ mã `8e14c41` (Up toàn bộ; Down về `PolicySetsAndDecisionProvenance`) | Trên bản sao: Up ⇒ Down ⇒ Up ⇒ Up đều đúng (bảng `decision_executions` 29 ⇒ 24 ⇒ 29 ⇒ 24 cột, giữ đủ 795 dòng; lần Up thứ hai không làm gì) |
| `tadss-flag.sh off` (BE xác nhận 16:25:47) ⇒ áp script Up lên database `tadss` của deploy | Thoát 0; `__EFMigrationsHistory` có `20261210141415_RemovePolicyEngineSchema`; `tadss.policy_sets` không còn; 795 quyết định còn đủ |
| TADSS `sha-8e14c41` không khởi động lại | `/health/ready` Healthy, không có log lỗi |
| Phát lại 255 quyết định (`step2/`) | **255 / 255 khớp**, 0 lỗi |
| `tadss-flag.sh on` (BE xác nhận 16:28:02; cờ tắt khoảng 2,5 phút) | BE `/health/dependencies`: `tadss` up |

Quay về sau bước này: script Down đã thử hoặc `pg_restore` từ bản dump; không dùng `cd.sh` quay về image đợt A.
Compose BE vẫn để `ApplyMigrationsOnStartup: "false"`; trả về `"true"` cùng lần push BE ở T17 (bớt một lần deploy lại BE).

## Bước 3 — 12/12/2026 (T17, phần đổi contract): BE và TADSS cùng lên v3

| Bước | Kết quả |
| :--- | :--- |
| BE `a871e96` (gọi `api/v3`) lên deploy trước TADSS | Trong lúc TADSS còn v2, BE gọi `/api/v3` sẽ nhận 404 ⇒ cọc 100 %; `tadss-flag.sh off` lúc 22:03:17 để đơn online mới không hỏi TADSS |
| BE `0733229`: compose trả `ApplyMigrationsOnStartup` về `"true"` | CI + deploy BE xanh (`sha-0733229`) |
| PR #19 vào `develop` (`7a92f12`): CI 7 job xanh ⇒ CD tạo lại `tadss-runtime` bằng `sha-7a92f12` | Container healthy; không có migration chờ nên không tự migrate gì |
| Phát lại 255 quyết định cũ qua **`/api/v3`** (`step3/`, `replay.py` đổi đường dẫn sang v3) | **255 / 255 khớp**, 0 lỗi |
| `GET /api/v2/decisions/{id}` và `GET /api/v3/decisions/{id}` cho cùng một quyết định thật | v2 `404`, v3 `200` |
| `tadss-flag.sh on` lúc 22:17:27 (cờ tắt khoảng 14 phút) | BE `/health/dependencies`: `tadss` up |

Quay về cần quay **cả hai** (BE v3 gọi `/api/v3`, TADSS cũ trả 404 ⇒ cọc 100 %): `bash deploy/cd.sh tadss sha-8e14c41` và `bash deploy/cd.sh be sha-0981660`; hoặc `tadss-flag.sh off` để cọc 100 % trong lúc sửa.
