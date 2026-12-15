> **Tài liệu lịch sử** — ADR đã thu hồi ngày 10/12/2026 (P6-79), không cập nhật theo mã. Nguồn hiện hành: [ARCHITECTURE_DECISION_RECORDS.md](../ARCHITECTURE_DECISION_RECORDS.md) (ADR-011 định tuyến strategy theo cấu hình).

# ADR-014: Chính sách quyết định là dữ liệu (file JSON, nạp nóng, có phiên bản và truy vết)

> Epic 6D, đợt A (P6-65). Plan thiết kế (`spec/PHASE6_PLAN_6D_ADAPTIVE_POLICY.md`) và plan đợt A (`spec/PHASE6_PLAN_6D-A_POLICY_ENGINE.md`, mục Kết quả) đã xóa 10/12/2026; tra lại qua git `c094e01`. Mã K1…K10 dưới đây là mã quyết định trong plan thiết kế đó.

## Trạng thái
**Thu hồi (10/12/2026, P6-79 trong `spec/PHASE6_DESIGN_SPEC.md`).** Đợt A đã hiện thực và bật trên bản deploy 08/12/2026 (OPS-11: 255/255 quyết định khớp mã C#), nhưng mã của bộ máy (`TADSS.Policy`, snapshot chính sách mỗi request, nạp nóng thư mục `policies/`) đã gỡ khỏi repo; migration `RemovePolicyEngineSchema` gỡ bảng `policy_sets` và năm cột nguồn gốc của `decision_executions`. Lý do: (1) Proposal của đề tài mô tả chính sách là **strategy C#** chọn theo cấu hình định tuyến, đợt A làm hai cơ chế song song (file chính sách và strategy) gây lẫn lộn; (2) bộ máy chưa làm quyết định tốt hơn: file chính sách chỉ tương đương `DefaultDecisionStrategy`; (3) phần học rủi ro (đợt B) cần thời gian không còn trong lịch. Hướng thay thế: strategy C# mới đọc bảng rủi ro học offline, chạy shadow cạnh strategy hiện có rồi mới lên PRIMARY qua cổng có tiêu chí chốt trước (P6-79). Phần dưới giữ nguyên làm hồ sơ quyết định; bằng chứng đợt A ở `perf/evidence/6D-DEPLOY-20261208/`.

## Bối cảnh
- Strategy mặc định (`DefaultDecisionStrategy` 2.2.0) là bảng tra tĩnh: ngưỡng từ chối, chờ duyệt, mức cọc theo hạng đều đặt tay trong mã C#. Thêm strategy hoặc đổi luật chọn strategy phải sửa mã và build lại (registry dựng một lần lúc khởi động; luật chọn của `Tadss:Routing` chỉ có năm điều kiện cứng).
- Bằng chứng (kiểm 28/11/2026): trên dữ liệu khách sạn của lượt đánh giá thực tế (`evidence/EV-20261017-EVAL-full-r1`, 118.674 đơn, SC7 đạt, 0 lỗi contract) **mọi đơn được duyệt ra đúng một mức cọc 50 %** vì dữ liệu không có hạng khách và rơi hết về mức mặc định; tỷ lệ hủy 37 % (nhóm duyệt) và 41 % (nhóm chờ duyệt), tức mức cọc không phân biệt rủi ro. Trường `demand` có trong contract v2 nhưng BE chưa gửi và không strategy nào dùng; outcome (`decision_outcomes`) BE gửi về và được lưu nhưng không được dùng để chỉnh quyết định.
- Yêu cầu của người dùng (28/11): khung mã giữ nguyên, thêm chiến lược sau này không được sửa mã; hai strategy hiện có phải biểu diễn được bằng cùng cơ chế.

## Quyết định
**Hướng 1: chính sách là dữ liệu.** Chính sách và luật chọn strategy là file JSON có cấu trúc, danh mục trường cố định có kiểu, được nạp nóng; mã C# chỉ là bộ khung (đọc, kiểm, đánh giá, snapshot). Tóm tắt các quyết định K đã hiện thực ở đợt A:

| Mã | Nội dung |
| :--- | :--- |
| K1 | Mỗi request dùng đúng **một snapshot** bất biến (lấy sau bước idempotency), truyền qua định tuyến, strategy, ghi audit và shadow; lần gọi lại không đánh giá lại |
| K2 | Phiên bản độc lập ghi vào audit: `policy_set_id`, `experiment_id`, `arm` (migration `PolicySetsAndDecisionProvenance`, thêm năm cột null được; hai cột rủi ro dành cho đợt B luôn null ở đợt A); `strategy_version` lấy từ trường `version` của file |
| K7 | Nạp nóng nhất quán: manifest liệt kê file kèm SHA-256, chỉ nhận khi **mọi file khớp**; kiểm ba bước (đọc và kiểm hình thức, kiểm ngữ nghĩa, kiểm liên kết); ghi `policy_sets` **trước**, thay snapshot sau; lỗi ở bước nào cũng giữ snapshot cũ |
| K8 | Chia nhánh thí nghiệm ổn định: `HMAC-SHA256(secret, experimentId \| đơn vị)` ⇒ ô 0…9999, mỗi nhánh một đoạn ô cố định; bí mật chỉ từ biến môi trường hoặc file bí mật, không ghi vào file cấu hình trong repo |
| K9 | `TADSS.Policy` là project thuần chỉ phụ thuộc SDK (0 NuGet); Application và Infrastructure được tham chiếu nó; UT-14 khóa quy tắc |
| K10 | `PolicyDecisionStrategy` không dùng cache (đánh giá vài micro giây, rẻ hơn một vòng Redis) |

K3…K6 (bảng rủi ro, job hiệu chỉnh, lease) thuộc đợt B và chưa làm. Hai strategy C# vẫn đăng ký: là mốc cho test tương đương (O1a) và là đường lùi.

## Hệ quả
**Tích cực**
- Thêm hoặc đổi chính sách và luật chọn **không cần build lại**; sai thì bộ cũ giữ nguyên (`tadss.policy.reloads{outcome="rejected"}`), không bao giờ làm đổi quyết định đang chạy.
- Tái lập được: mỗi quyết định `PRIMARY` ghi `policy_set_id` trỏ tới nội dung nguyên văn trong `policy_sets` (bảng chỉ ghi thêm), nên có thể giải thích lại vì sao một đơn ra mức cọc đó.
- Bộ khung đủ biểu diễn strategy thật: file Default khớp `DefaultDecisionStrategy` trên lưới 44.400 ca và replay 215 đơn, file Mock khớp `MockAlternativeDecisionStrategy` (O1a, đạt). Chi phí đánh giá: p95 chậm hơn mã C# khoảng 4–6 µs so với giới hạn 5 ms (O6, đạt); phép đo chỉ tính phần đánh giá trong tiến trình (không HTTP, không cơ sở dữ liệu) và ngưỡng 5 ms **không phân biệt được** hai cách làm (dư ít nhất khoảng 900 lần), nên chỉ đủ để loại trừ một chi phí bất thường, không dùng để so hiệu năng.

**Ràng buộc và đánh đổi**
- **Cờ mặc định tắt**: tắt thì runtime chạy hai strategy C# theo `Tadss:Routing` đúng như trước (snapshot "legacy"). Dù cờ tắt, image mới vẫn cần migration `PolicySetsAndDecisionProvenance` trên mọi database nó ghi vào (entity ánh xạ các cột mới; bản deploy tự áp, Neon dev phải áp tay). Bật cờ cần khởi động lại; bật mà bộ chính sách sai thì ứng dụng không khởi động (fail-fast).
- **Quy tắc tiền tệ nằm ở định tuyến**: chính sách khai báo một `currency` (SmashCourt: `VND`); đơn khác tiền tệ gặp `PolicyDecisionStrategy` thì nhận `APPROVED` cọc 100 % với mã `POLICY_NOT_APPLICABLE` (không ném lỗi). Bộ file đi kèm có luật `other-currency` trong `routing.json` để đơn khác VND đi thẳng `DefaultDecisionStrategy`; thí nghiệm được xét trước luật nên `experiment.when` phải tự giới hạn `currency`, và bộ nạp ghi Warning (không từ chối bộ) khi thí nghiệm hoặc `default` có thể đưa đơn khác tiền tệ vào chính sách.
- **Việc vẫn ở C#**: định nghĩa danh mục trường (thêm trường = sửa khung, có test), bộ đọc / kiểm / đánh giá, snapshot, bộ nạp, hai strategy C# làm mốc. Chỉ nội dung chính sách và luật chọn là dữ liệu.
- **Mã lý do**: chỉ dùng được `PolicyReasonCodes.BuiltIn` và mã khai báo trong manifest; thêm mã lý do được phép theo INTEGRATION_SPEC Mục 6 (consumer xử lý `reasonCode` như chuỗi). Contract v2.0.0 không đổi.
- **Truy vết**: chỉ bản `PRIMARY` mang `policy_set_id`, `experiment_id`, `arm`; bản `SHADOW` để null.
- **Giới hạn của nạp nóng ở đợt A**: một lần `Rejected` thoáng qua khi triển khai nhiều file không nguyên tử; nạp nóng không làm nóng pipeline Polly của strategy mới; sự kiện file có thể không phát khi thư mục được thay bằng hoán đổi symlink hoặc bind mount từ hệ điều hành khác (không có thăm dò dự phòng); bộ theo dõi chỉ thử trên Windows, chưa thử inotify của Linux. Hướng xử lý nằm ở RUNBOOK mục 2.7 lúc đó (đã gỡ cùng bộ máy; mục 2.7 hiện nay là đổi giai đoạn chiến lược cọc của ADR-015).

## Phương án thay thế đã cân nhắc
1. **Biểu thức dạng chuỗi (hướng 2):** linh hoạt hơn nhưng phải thêm thư viện, khó kiểm tĩnh và phải rào việc chạy mã tùy ý. Loại.
2. **Luật trong cơ sở dữ liệu kèm API quản trị (hướng 3):** đổi contract đã đóng băng, cần giao diện quản trị, nặng so với phạm vi. Loại.
3. **Giữ mọi thứ trong mã C#:** không đạt yêu cầu "thêm chiến lược không sửa mã" và không có phiên bản / truy vết nội dung chính sách. Loại, nhưng hai strategy C# được giữ làm mốc kiểm chứng và đường lùi.
