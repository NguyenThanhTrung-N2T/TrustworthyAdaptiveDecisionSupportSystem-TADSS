# Bộ máy chính sách trên bản deploy — 08/12/2026 (OPS-11)

Epic 6D đợt A, plan 6D Q4 bước 2: bản deploy chạy TADSS `sha-5f36739` (gộp PR #17) với `Tadss__Policies__Enabled: "true"` (BE `aa0cf18`, `deploy/docker-compose.yml`).
Lúc khởi động: migration `20261206173003_PolicySetsAndDecisionProvenance` tự áp, bộ chính sách `2026-12-07.1` được lưu vào `policy_sets`
(`policy_set_id` `62074a2c-34f2-4753-8eeb-61c16a9e407d`) rồi mới kích hoạt, không có cảnh báo tiền tệ.

| Phép thử | Kết quả | File |
| :--- | :--- | :--- |
| Phát lại **mọi** quyết định thật của `DefaultDecisionStrategy` 2.2.0 đã lưu trên deploy (19/11–05/12, sinh từ các đợt E2E và thử tay): giờ chơi và `requestedAt` dời cùng bội số 7 ngày (giữ thứ, giờ, thời gian đặt trước), `reservationId` và khóa idempotency mới, gửi từ **bên trong** container `smashcourt-be` bằng `TadssConfig__BaseUrl` / `TadssConfig__ApiKey` của BE | **255 / 255 khớp** trạng thái, tỷ lệ cọc, `reasonCode` (114 cọc theo hạng, 6 giảm giờ thấp điểm, 18 giá trị lớn, 94 lịch sử không đến, 19 từ chối, 4 ca runtime đã hạ cấp vì không kịp duyệt: so với `strategy_status`); 0 lỗi; mọi quyết định mới đi qua `smashcourt-default` và có `policy_set_id` | `replay-summary.json`, `replay-results.json` |
| 11 ca nghiệp vụ của `PolicyApiParityTests` (IT-16) gửi tới TADSS đang chạy | **11 / 11 khớp**; đơn EUR định tuyến sang `DefaultDecisionStrategy` (C#) | `cases-results.json` |
| E2E nhóm A + B (Playwright, FE production + bản deploy, cờ bật), 08/12 23:17 | **18 / 18 đạt** (21,2 phút), K-SC6 0 vi phạm; 18 quyết định BE gửi đều qua `smashcourt-default`, có `policy_set_id`, không fallback | báo cáo `smashcourt-fe/e2e/results/BAO_CAO_E2E_MOI_NHAT.html` |

Chạy lại: `python replay.py <thư mục kết quả>` (phát lại) và `python replay.py <thư mục kết quả> cases` trên máy deploy (cần `docker`, container `smashcourt-postgres`, `smashcourt-be`).
Các lần gọi để lại quyết định thật trong `tadss.decision_executions` (`correlation_id` bắt đầu `6d-replay-` hoặc `6d-case-`); chúng không gắn với đơn nào của BE.
Kết quả không chứa dữ liệu khách (chỉ mã quyết định, trạng thái, tỷ lệ, mã lý do).
