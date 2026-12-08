# PHASE 6 — EPIC 6D: CHÍNH SÁCH QUYẾT ĐỊNH DẠNG DỮ LIỆU VÀ RỦI RO HỌC TỪ OUTCOME

| | |
| :--- | :--- |
| **Trạng thái** | **Thiết kế đã duyệt; đợt A đã hiện thực** (xem plan 6D-A; thiết kế duyệt từ 28/11/2026). Đã chốt: phạm vi, bốn câu hỏi định hướng (Mục 3), kiến trúc (Phần 1, Mục 4), định dạng chính sách và công thức cọc (Phần 2, Mục 5). Phần 2 duyệt sau vòng phản biện thứ hai, kèm các điểm làm rõ R1…R7 và hai giới hạn nghiên cứu (Mục 5.8). Phần 3 (job hiệu chỉnh, kiểm định, kích hoạt) duyệt 28/11 sau một vòng phản biện, kèm R8…R15 và hai quyết định A1, B (Mục 6). Phần 4 (đánh giá offline, cổng O1a…O6, đăng ký trước tập dữ liệu và ranh giới tập kiểm tra) duyệt 28/11 kèm chỉnh sửa (Mục 7); thăm dò đã chạy 29/11 (Mục 7.7): **L1 không học được với các trường contract, L2 học được**; K10, nhãn chính L2 và các ngưỡng đóng băng chốt 29/11 theo đề xuất. **Plan triển khai đợt A** (bộ khung): [PHASE6_PLAN_6D-A_POLICY_ENGINE.md](PHASE6_PLAN_6D-A_POLICY_ENGINE.md); đợt B (phần học) viết plan riêng. Làm theo nguyên tắc "tài liệu trước, mã sau" trên nhánh `feat/phase-6d-adaptive-policy` (TADSS-Runtime; BE tạo nhánh riêng khi tới phần `demand`) |
| **Quyết định** | Tóm tắt ở [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md) dòng P6-65; chi tiết và lý do ở file này. Các mã K1…K9 (kiến trúc), C1…C6 (Phần 2) là mã nội bộ của file này |
| **Tiến độ hiện thực** | **Đợt A (bộ khung) xong và chạy trên deploy** (code 06–07/12/2026, gộp `develop` qua PR #17 ngày 08/12; Q4 bước 2 xong 08/12: bản deploy bật `Tadss__Policies__Enabled`, phát lại 255/255 quyết định thật khớp mã C#, OPS-11): kết quả, số test, O1a, O2, O6 và các lệch khỏi plan ở mục Kết quả của [PHASE6_PLAN_6D-A_POLICY_ENGINE.md](PHASE6_PLAN_6D-A_POLICY_ENGINE.md); quyết định kiến trúc ghi ở [ADR-014](../docs/architecture/adr/ADR-014-policy-as-data.md). Đợt B (bảng rủi ro, job hiệu chỉnh, đánh giá E1) chưa làm |
| **Cách làm** | Thiết kế theo từng phần, mỗi phần qua một vòng phản biện của người dùng (đánh giá có điều kiện, sửa, duyệt) trước khi sang phần sau. Sau Phần 4: viết plan triển khai theo task, rồi mới code |

---

## 1. Vấn đề

TADSS hiện **cắm được** vào nền tảng khác nhưng **chưa quyết định tốt**, và chưa "động" như tên gọi (Trustworthy **Adaptive** DSS):

| Hiện trạng (kiểm 28/11) | Bằng chứng |
| :--- | :--- |
| `DefaultDecisionStrategy` 2.2.0 là bảng tra tĩnh: từ chối khi `paymentExpiredCount ≥ 5` (và lớn hơn số lần hoàn tất), chờ duyệt khi đơn ≥ 2.000.000 đ hoặc `noShowCount ≥ 2`, giảm cọc giờ thấp điểm, còn lại cọc theo hạng. Mọi ngưỡng đặt tay | `src/TADSS.Strategies.Default/DefaultDecisionStrategy.cs` |
| Trên dữ liệu khách sạn (nền tảng khác), **100 % đơn được duyệt ra đúng một mức 50 %**: dữ liệu không có hạng nên rơi hết về mức mặc định; tỷ lệ hủy 37 % (duyệt) và 41 % (chờ duyệt): mức cọc không phân biệt rủi ro | `evidence/EV-20261017-EVAL-full-r1/raw/analysis/pt_summary.json` (118.674 đơn, SC7 đạt, 0 lỗi contract) |
| `demand` (tỷ lệ lấp đầy, số người chờ) có trong contract v2 nhưng **không strategy nào dùng**, và **BE không gửi** (DTO có, `TadssDecisionRequestMapper` không điền) | `DemandDto`, `SmashCourt-BE/Integrations/Tadss/TadssDecisionRequestMapper.cs` |
| Outcome (đến, không đến, hủy…) được BE gửi về và lưu (`decision_outcomes`) nhưng **không được dùng** để chỉnh quyết định | Bản deploy 28/11: 9 quyết định, 9 outcome, 2 override |
| Thêm strategy hoặc đổi luật chọn strategy **phải sửa mã và build**: registry dựng một lần lúc khởi động; luật chọn chỉ có 5 điều kiện cứng (giờ cao điểm, khách vãng lai, chi nhánh, kênh, hạng) | `TADSS.Application/Strategies/StrategyRegistry.cs`, `Routing/RoutingTable.cs`, `Runtime.Api/Composition/StrategyRegistrations.cs` |

Phạm vi ban đầu: đề cương Đồ án 2 cam kết **nền tảng runtime**; "đa nền tảng" và "cọc thích ứng, học từ outcome" nằm ở Mục 9 – Hướng phát triển ([PROPOSAL_DO_AN_2.md](../docs/planning/PROPOSAL_DO_AN_2.md)). Người dùng chốt 28/11 **đưa phần thích ứng vào làm** ("dữ liệu đã thu mà không dùng thì không có trách nhiệm"; "code là bộ khung phải giữ nguyên, chiến lược sau này thêm không được sửa code").

## 2. Mục tiêu và phạm vi

**Ba yêu cầu của người dùng (28/11):**

1. Quyết định động thật: mức cọc theo độ kín lịch (`demand`) và theo outcome thật.
2. Khung mã giữ nguyên, chính sách là dữ liệu: thêm strategy, đổi luật chọn strategy không sửa và build lại mã.
3. Hai strategy hiện có phải tốt hơn: dựa trên rủi ro thật và tình hình lịch, không chỉ bảng tra theo hạng.

| Trong phạm vi | Ngoài phạm vi |
| :--- | :--- |
| Bộ máy chính sách dạng dữ liệu, nạp nóng, có phiên bản | **Đa khách hàng** (mỗi platform một bộ chính sách, luật chọn, outcome riêng): người dùng chốt 28/11 để sau, "phải đáp ứng tốt SmashCourt rồi mới cắm nhiều cái khác" |
| Luật chọn strategy tổng quát + chia tỷ lệ % | API quản trị / giao diện sửa chính sách (đổi contract đã đóng băng) |
| Bảng rủi ro học từ outcome, tự kích hoạt có rào chắn | Giảm cọc theo rủi ro (C2) |
| BE gửi `demand` | Dùng khái niệm "hủy muộn" trong nhãn rủi ro (C3) |
| Chuyển Default và MockAlternative thành file chính sách, test tương đương | Nâng .NET 8 lên 10 |
| Đánh giá offline lại trên dữ liệu khách sạn và replay SmashCourt | Kết luận định lượng từ thí nghiệm online trên SmashCourt (C6) |

**Giữ nguyên:** contract v2 và SDK (không đổi public API, không đổi wire; mã lý do mới được phép theo INTEGRATION_SPEC Mục 6), pipeline Polly, đường lùi cọc 100 %, audit, idempotency, override, outcome. Hai strategy C# cũ vẫn đăng ký: làm mốc cho test tương đương và đường lùi.

**Ước lượng (28/11, chưa tính phần đa khách hàng):** bộ máy chính sách 2 ngày; nạp nóng + phiên bản 1; luật chọn tổng quát 1; học từ outcome 2; `demand` (phần lớn BE) 0,5–1; đánh giá lại 1,5; tài liệu, ADR, test kiến trúc, CI 1 ⇒ **khoảng 9–9,5 ngày làm việc**. Không kịp mốc khóa tính năng 06/12; người dùng chấp nhận: bản cũ giữ nguyên trên deploy, chờ FE. Bước thăm dò nửa ngày trên dữ liệu khách sạn (đo trước mức cải thiện bằng các trường có trong contract) đã đề xuất, chưa chốt.

## 3. Bốn câu hỏi định hướng (đã chốt 28/11)

| # | Câu hỏi | Chốt | Lý do |
| :---: | :--- | :--- | :--- |
| Q1 | `demand` cần BE gửi | **Gộp vào Epic 6D**, sửa BE trên nhánh riêng | Người dùng: BE gửi mà TADSS không dùng cũng không sao |
| Q2 | Bảng rủi ro được đưa vào dùng thế nào | **Tự áp dụng có rào chắn**: đủ mẫu, giới hạn thay đổi mỗi lần, vượt rào thì giữ bảng cũ và cảnh báo, mọi lần áp ghi audit | Đúng tinh thần thích ứng mà vẫn an toàn; tự áp hoàn toàn bị loại (một đợt dữ liệu bất thường đẩy cọc sai cho mọi khách) |
| Q3 | Hai strategy hiện có | **Chuyển cả hai thành file chính sách**, có test chứng minh file Default ra đúng quyết định như mã C#; bản thích ứng là file thứ ba phát triển từ Default | Chứng minh bộ khung đủ biểu diễn strategy thật; tránh hai cách viết strategy song song |
| Q4 | Đưa lên deploy | **Ba bước có cổng**: (1) cổng offline (tương đương + đánh giá đạt ngưỡng); (2) deploy chạy file Default trên bộ máy mới (quyết định giống hệt); (3) bật file thích ứng theo tỷ lệ % trong cấu hình, quay về bằng sửa cấu hình | Không gộp hai rủi ro (bộ máy mới, chính sách mới) vào một lần; deploy dùng chung với bạn cùng nhóm |

Định dạng chính sách: **JSON có cấu trúc, danh mục trường cố định** (hướng 1). Loại hướng 2 (biểu thức chuỗi: thêm thư viện, khó kiểm tĩnh, phải rào chạy mã tùy ý) và hướng 3 (luật trong DB + API quản trị: đổi contract, cần giao diện, nặng).

## 4. Phần 1 — Kiến trúc (đã duyệt 28/11, sau hai vòng phản biện)

### 4.1. Các khối

```text
 policies/ (đi kèm image; deploy gắn thư mục đè lên)      DB tadss
 ├ manifest.json  (danh sách file + SHA-256 + setVersion,  ├ decision_executions (+ cột phiên bản, K2)
 │                 khóa metadata, mã lý do mới)            ├ decision_outcomes   (đã có)
 ├ smashcourt-default.json / -mock.json / -adaptive.json   ├ policy_sets         (MỚI, chỉ ghi thêm: nội dung + SHA-256)
 ├ smashcourt-risk-v1.json  (mô hình rủi ro)               ├ risk_tables, risk_table_activations (MỚI, chỉ ghi thêm)
 └ routing.json   (luật chọn + thí nghiệm)                 └ job_leases          (MỚI, có fencing token)
          │ bộ nạp: gom sự kiện → kiểm 4 bước → ghi policy_sets → thay snapshot
          ▼
  Snapshot bất biến {RoutingVersion, PolicySetVersion, RiskTableVersion, ExperimentConfig, Strategies}
          │ lấy MỘT lần cho mỗi request, sau bước idempotency
          ▼
 POST /api/v2/decisions ─► Router(snapshot) ─► PolicyDecisionStrategy ─► Polly / audit như cũ ─► Shadow(snapshot)
```

| Lớp | Thành phần |
| :--- | :--- |
| `TADSS.Policy` (MỚI, thư viện thuần, chỉ phụ thuộc SDK, không I/O) | Mô hình file chính sách, đọc và kiểm JSON, bộ đánh giá điều kiện, công thức cọc, mô hình rủi ro + bảng rủi ro, **bộ hiệu chỉnh rủi ro (toán thuần)**, `PolicyDecisionStrategy` (hiện thực `IReservationDecisionStrategy`). Các kiểu `PolicyDocument`, `RiskTable`, `RiskEstimate` định nghĩa tại đây |
| Application | Snapshot registry (thay registry dựng một lần), router tổng quát, use case `RiskCalibrationService` (lease, đọc dữ liệu qua port, gọi bộ hiệu chỉnh, rào chắn, ghi và kích hoạt), các port. **Được tham chiếu `TADSS.Policy`**; vẫn không biết hai strategy C# cụ thể |
| Infrastructure | EF: `policy_sets`, `risk_tables`, `risk_table_activations`, `job_leases`, đọc snapshot đơn ghép outcome |
| Runtime.Api | Đăng ký DI, theo dõi thư mục `policies/`, chạy tiến trình nền (chỉ host, không chứa logic nghiệp vụ) |
| `TADSS.Strategies.Default`, `.MockAlternative` | Giữ nguyên, chỉ phụ thuộc SDK |

Test kiến trúc UT-14 cập nhật để khóa: `TADSS.Policy` chỉ phụ thuộc SDK và không I/O; Application được phụ thuộc `TADSS.Policy`, không phụ thuộc strategy C# cụ thể.

### 4.2. Chín quyết định

| # | Quyết định | Cách làm |
| :---: | :--- | :--- |
| K1 | **Một request dùng đúng một snapshot; lần gọi lại không đánh giá lại** | Đã kiểm mã: `DecisionService` tìm idempotency key **trước** router (dòng 112 trước 126, comment dòng 108); tranh chấp thì bên thua trả quyết định của bên thắng (dòng 158); bảng định tuyến biên dịch giữ chính đối tượng strategy. Sửa: lấy snapshot một lần ngay sau bước idempotency, truyền qua router, strategy **và shadow** (hiện `ShadowDispatcher`/`ShadowExecutor` tra registry theo tên ở thời điểm khác). Shadow vẫn chỉ gửi khi vừa ghi bản PRIMARY mới (INV-8, giữ nguyên). Test: thay snapshot giữa hai lần gọi cùng key ⇒ kết quả giống hệt; thay snapshot giữa primary và shadow ⇒ shadow vẫn dùng snapshot của primary |
| K2 | **Phiên bản độc lập, ghi vào audit** | Giữ nguyên cột `strategy_version` (≤ 20 ký tự) và API: giá trị = trường `version` trong file (kiểm ≤ 20 ký tự lúc nạp). Thêm cột: `policy_set_id` (tham chiếu `policy_sets`: SHA-256 đầy đủ + toàn văn), `risk_table_id` (có thể rỗng) + `risk_fallback_reason`, `experiment_id`, `arm`. Không cắt ngắn băm ở đâu. Một migration; bảng vẫn chỉ ghi thêm (trigger chỉ chặn UPDATE/DELETE) |
| K3 | **Bảng rủi ro có kiểm định và kích hoạt riêng** | `risk_tables` chỉ ghi thêm: id, phiên bản, cửa sổ dữ liệu nguồn, mốc cắt dữ liệu học, phiên bản schema, băm nội dung mô hình rủi ro đã học theo, chỉ số kiểm định, băm nội dung. Kích hoạt là một bản ghi trong `risk_table_activations` (kèm kết quả từng rào chắn); bảng đang dùng = lần kích hoạt mới nhất. Job chỉ ghi bản kích hoạt khi đạt mọi rào chắn; không đạt thì giữ bảng cũ, cảnh báo. Quay về: ghi bản kích hoạt trỏ bảng cũ (`deploy/tadss-risk.sh status \| rollback <id>`, như `tadss-flag.sh`) |
| K4 | **Job tách khỏi đường request** | Request không đọc `decision_outcomes`, không chờ job; strategy chỉ thấy bảng đã kích hoạt trong snapshot |
| K5 | **Thiếu bảng hoặc bảng không tương thích** | Không có bảng kích hoạt, hoặc băm mô hình rủi ro của bảng ≠ băm mô hình mà file chính sách tham chiếu ⇒ bỏ tầng rủi ro, dùng mức nền (tương đương Default), ghi `risk_table_id` rỗng + lý do, metric, cảnh báo. Không bao giờ làm hỏng quyết định |
| K6 | **Job không chạy trùng; worker cũ không ghi đè** | `job_leases` có `fencing_token` tăng mỗi lần lấy quyền (câu cập nhật có điều kiện, không SQL thô). Ghi bảng rủi ro và bản kích hoạt trong **một giao dịch** mở đầu bằng câu cập nhật có điều kiện `token = token của mình`; lệch thì hủy cả giao dịch |
| K7 | **Nạp nóng nhất quán** | Gom sự kiện file khoảng 1 s; đọc `manifest.json`, chỉ nhận khi **mọi file khớp SHA-256 trong manifest**; kiểm 4 bước (schema; ngữ nghĩa; liên kết: định tuyến trỏ strategy có thật, mô hình rủi ro khớp; dựng snapshot). Thứ tự cố định: **ghi `policy_sets` bền vững trước, rồi mới thay snapshot**; không ghi được DB thì không thay. Lỗi ở bất kỳ bước nào ⇒ giữ snapshot cũ, log, metric, cảnh báo, thử lại ở lần gom sau. RUNBOOK: ghi file tạm rồi đổi tên, cập nhật manifest sau cùng |
| K8 | **Thí nghiệm theo tỷ lệ ổn định** | Mỗi thí nghiệm: `experimentId`, `salt` cố định, thuật toán băm có phiên bản. Khóa chia = `HMAC-SHA256(secret, experimentId \| đơn vị)`, `secret` từ cấu hình bí mật. Đơn vị: **mã khách** (khách đăng nhập), mã đơn (khách vãng lai); audit chỉ ghi `experiment_id`, `arm`, không ghi mã khách. Ô = khóa mod 10000; **mỗi nhánh sở hữu một đoạn ô cố định** và chỉ tăng trong đoạn của mình (tăng A 10 ⇒ 20 % giữ nguyên 10 % cũ, không lấy khách của B); đoạn chồng nhau thì không nạp. Đổi `salt`/`experimentId` = thí nghiệm mới. **Đơn vị phân tích là khách** (bootstrap theo khách), không coi mỗi đơn là quan sát độc lập |
| K9 | **Ranh giới project** | Như Mục 4.1. Job: thuật toán ở `TADSS.Policy`, điều phối ở Application, dữ liệu ở Infrastructure, chỉ host ở Runtime.Api (sau này tách được thành worker riêng) |

## 5. Phần 2 — Định dạng chính sách và công thức cọc (đã chốt 28/11, sau một vòng phản biện)

### 5.1. Ba tầng cố định

```text
(1) Cổng   rejectGates (luật đầu tiên khớp thắng) ⇒ approvalGates (luật đầu tiên khớp thắng) ⇒ REJECTED / NEED_APPROVAL (dừng)
(2) Rủi ro p̂ của đơn = bảng rủi ro (theo nhóm) + lịch sử riêng của khách trong request
(3) Cọc    mức nền theo nhóm ⇒ ánh xạ rủi ro ⇒ các điều chỉnh theo thứ tự ⇒ làm tròn lên theo bước ⇒ chặn [floor, ceiling] ⇒ APPROVED
```

**C1.** Mọi luật từ chối xét trước mọi luật chờ duyệt; trong mỗi nhóm, luật đầu tiên khớp thắng. *Kết quả xác định với cùng một snapshot và cùng thứ tự khai báo; thứ tự khai báo là một phần ngữ nghĩa của chính sách.* Bộ kiểm báo luật không bao giờ tới được (sau một luật không điều kiện).

### 5.2. DSL có giới hạn

| Có | Không có |
| :--- | :--- |
| Danh mục trường **có kiểu, cố định**: giá, tiền tệ, hạng, khách vãng lai, bộ đếm lịch sử, `localHour`, `dayOfWeek`, `isPeak`, `leadTimeHours`, `durationMinutes`, kênh, `demand.occupancyRate`, `demand.waitlistCount`, `metadata["khóa"]` (chỉ khóa khai báo trong manifest, có kiểu); sau tầng 2: `risk.p`, `risk.n` | Vòng lặp, biến, hàm tự định nghĩa, gọi ra ngoài, phép tính tùy ý trong điều kiện |
| Toán tử `== != < <= > >= in notIn between exists`; ghép `all` / `any` / `not`, sâu tối đa 4; so hai trường bằng `"ref"` | Trường ngoài danh mục, khóa metadata chưa khai báo, mã lý do ngoài danh mục: lỗi lúc nạp |
| Trường suy ra (`leadTimeHours`, `isPeak`…) là hàm cố định của khung, tính một lần mỗi request | Thêm trường vào danh mục = sửa khung (hiếm, có test); thêm luật = dữ liệu |

**Kiểu và đơn vị.** Mỗi bộ chính sách khai báo `currency` (SmashCourt `VND`, 0 chữ số lẻ); số tiền trong luật hiểu theo đơn vị đó. Request khác tiền tệ ⇒ strategy báo không áp dụng ⇒ runtime đi đường an toàn có sẵn (`APPROVED` cọc 100 %, metric); router có thể chọn theo `currency` để tránh. Tỷ lệ, `occupancyRate` trong [0, 1]. **Mã lý do**: mã có trong SDK + mã khai báo trong manifest, mẫu `^[A-Z][A-Z0-9_]{2,63}$`.

### 5.3. Công thức cọc

```text
r_base = mức nền của luật base đầu tiên khớp (bắt buộc có luật base cuối không điều kiện)
r_risk = r_lo + (r_hi − r_lo) × clamp((p̂ − p_lo) / (p_hi − p_lo), 0, 1)
r      = max(r_base, r_risk)               ← rủi ro chỉ đẩy cọc LÊN (C2)
r      = áp các điều chỉnh khớp, theo thứ tự khai báo: add | multiply | capAt | floorAt
r      = làm tròn lên theo step (tùy chọn) ⇒ clamp(r, floor, ceiling)
```

- **C2.** **Bỏ `allowRiskDiscount` khỏi schema v1** (khóa lạ bị từ chối): công thức chỉ có `max`. Giảm cọc theo rủi ro để sau, khi có dữ liệu chứng minh lợi ích.
- Tham số `p_lo, p_hi, r_lo, r_hi, floor, ceiling, step` nằm trong file; bộ kiểm đòi `0 ≤ floor ≤ r_lo ≤ r_hi ≤ ceiling ≤ 1`, `p_lo < p_hi`. Chọn tham số **offline** trên phần dữ liệu kiểm định (Phần 4), không tự chỉnh lúc chạy; thứ duy nhất động lúc chạy là p̂.
- Ràng buộc phép điều chỉnh: `multiply` ∈ [0, 10], `add` ∈ [−1, 1], mọi giá trị trung gian hữu hạn. **Điều kiện của điều chỉnh không được tham chiếu `risk.*`**. Kết hợp với việc mọi phép đều đơn điệu không giảm ⇒ **đơn điệu theo p̂ được bảo đảm từ cấu trúc**; vẫn có test thuộc tính.
- **Trần là giới hạn tuyệt đối**: làm tròn rồi mới chặn, kết quả có thể không là bội số của `step`. File Default không đặt `step`.
- **C5. Không có rủi ro ⇒ đúng Default, chứng minh bằng replay.** File Default không tham chiếu rủi ro. Test tương đương so **trạng thái, tỷ lệ, số tiền cọc, `reasonCode`, loại khuyến nghị, hạn duyệt, loại thực thi** giữa mã C# và file trên replay 215 đơn và toàn bộ dữ liệu khách sạn; **không so câu chữ `reasons`** (ghi rõ). File thích ứng chạy với bảng rủi ro rỗng cũng phải khớp Default.

### 5.4. Rủi ro p̂

**C3. Một định nghĩa sự kiện gây thiệt hại cho cả hai tầng.** Mô hình rủi ro khai báo `lossOutcomes` trong tập đóng, mỗi phần tử ánh xạ cố định sang bộ đếm cá nhân của contract: `NO_SHOW` ↔ `noShowCount`; `CANCELLED_BY_CUSTOMER` ↔ `cancelledCount + lateCancelledCount` (mọi lần khách tự hủy). **V1 cố ý không dùng "hủy muộn"**: contract định nghĩa `lateCancelledCount` theo chính sách hoàn tiền của nền tảng ("tự hủy nhưng không được hoàn đủ", INTEGRATION_SPEC dòng 179; BE `CustomerHistoryCalculator`: đã trả tiền và hoàn < 100 %), còn outcome không mang thông tin hoàn tiền ⇒ TADSS không dựng lại được cùng khái niệm. Muốn dùng: contract sau có outcome kèm `refundPercent`. Chọn `[NO_SHOW]` hay `[NO_SHOW, CANCELLED_BY_CUSTOMER]` cho SmashCourt **bằng đánh giá offline (Phần 4)**.

**C4. Chỉ quan sát đã có kết quả cuối vào mẫu số.** Quyết định là quan sát hợp lệ khi đã có outcome thuộc tập có kết quả (`COMPLETED`, `NO_SHOW`, cộng `CANCELLED_BY_CUSTOMER` nếu thuộc `lossOutcomes`). `n` = số quan sát hợp lệ, `k` = số mang nhãn gây thiệt hại. Không vào `n`: đơn chưa tới giờ chơi, chưa có outcome, outcome bị loại (`CANCELLED_BY_STAFF`, `APPROVAL_EXPIRED`, `REJECTED`, `PAYMENT_EXPIRED`). Đã qua giờ chơi + thời gian ân hạn mà chưa có outcome ⇒ đếm thành chỉ số "thiếu outcome" (một rào chắn ở Phần 3). Chống rò rỉ: chỉ dùng quyết định có `requestedAt` trước mốc cắt **và** outcome có `occurredAt` trước mốc cắt. Phía cá nhân: mẫu số tương ứng `completedCount + noShowCount` (+ hai bộ đếm hủy nếu hủy thuộc tập), cùng quy tắc BE (chỉ đếm đơn kết thúc trước lúc đặt).

**Ước lượng theo tầng, kéo về nhóm cha khi ít dữ liệu** (Beta–Binomial, empirical Bayes):

```text
toàn bộ → hạng → hạng × nhóm lịch sử → hạng × nhóm lịch sử × nhóm đặt trước × cao/thấp điểm
p̂_con   = (k_con + m × p̂_cha) / (n_con + m)
p̂_khách = (k_khách + m_c × p̂_nhóm) / (n_khách + m_c)     (k, n cá nhân theo C3, C4)
```

TADSS không lưu mã khách trong bảng rủi ro: bằng chứng cá nhân đến từ chính request. Mô hình rủi ro (tập outcome, ranh giới nhóm, `m`, `m_c`, `trainingPolicies`, phiên bản schema) là **một file trong manifest** (nội dung lưu trong `policy_sets`); bảng rủi ro ghi băm nội dung mô hình đã học theo. Mỗi nhóm lưu `n`, `k`, p̂ và hệ số tin cậy `w = n / (n + m)`; `reasons` của quyết định ghi `n` và `w` để thấy ước lượng nào thực chất là mức chung. Giới hạn đã ghi nhận: phân tầng không tự tạo ra dự đoán tốt (phải đo calibration trên dữ liệu tương lai, Phần 4); nhiều nhóm nhỏ thì ước lượng chủ yếu là prior.

### 5.5. Vòng phản hồi và giới hạn của kết luận

Vấn đề: nhóm bị cọc cao ít bỏ hơn ⇒ mô hình tưởng an toàn ⇒ hạ cọc ⇒ dao động. Bốn lớp chặn:

1. **Nhánh control cố định** (cơ chế K8) chạy file Default; job **chỉ học trên outcome của control** cộng dữ liệu lịch sử sinh dưới các chính sách trong `trainingPolicies` của mô hình rủi ro (Default 2.x, file Default, control); dữ liệu của chính sách khác bị loại, không gộp.
2. Mức cọc thực tế của từng đơn đã có trong audit, dùng cho phân tích offline.
3. Rào chắn lúc kích hoạt (K3; chi tiết Phần 3): giới hạn thay đổi mỗi lần, đủ mẫu, calibration không kém bảng đang dùng.
4. Metric so tỷ lệ gây thiệt hại giữa control và nhánh thích ứng theo nhóm; lệch kéo dài ⇒ cảnh báo.

**C6. Tỷ lệ nhánh control là tham số tính từ cỡ mẫu**, không cố định 10 %. Ví dụ phát hiện chênh 5 điểm % quanh 15 % (α 0,05, power 0,8) cần khoảng 700 khách mỗi nhánh: SmashCourt deploy không đạt trước ngày bảo vệ ⇒ phần online **chỉ chứng minh cơ chế** (chia nhóm ổn định, audit đủ, rào chắn hoạt động), **kết luận định lượng chỉ từ đánh giá offline**.

**Giới hạn phải ghi trong báo cáo:** mô hình dự đoán rủi ro **dưới chính sách Default**; **không** tìm ra mức cọc tối ưu và không chứng minh quan hệ nhân quả cọc ⇒ hành vi. Ánh xạ rủi ro ⇒ cọc là lựa chọn nghiệp vụ có tham số; Phần 4 chỉ đo đánh đổi (thiệt hại được bù so với cọc khách tốt phải đặt). Giải thích được ≠ dự đoán đúng: giá trị của tuyên bố "thích ứng đáng tin" phụ thuộc Phần 4.

### 5.6. Giải thích và kiểm chứng

- `reasons` (trường có sẵn trong contract) ghi từng bước, ví dụ: *"Nhóm Bạc · lịch sử sạch · đặt trước < 24 giờ · cao điểm: tỷ lệ gây thiệt hại ước lượng 18 % (n = 420, w = 0,89; khách 1/6 lần không đến) ⇒ cọc 35 %; +10 % vì lịch kín 87 % ⇒ 45 %"*; audit có đủ phiên bản để tính lại.
- Test: tương đương (C5); thuộc tính (đơn điệu theo p̂, luôn trong [floor, ceiling], xác định); hồi quy (thiếu bảng ⇒ Default); nạp lỗi giữ snapshot cũ; một snapshot mỗi request (K1).

### 5.7. File mẫu (minh họa, chưa phải schema chính thức)

```json
{
  "name": "smashcourt-adaptive", "version": "1.0.0", "currency": "VND", "riskModel": "smashcourt-risk-v1",
  "rejectGates": [
    { "when": { "all": [ { "field": "customer.history.paymentExpiredCount", "op": ">=", "value": 5 },
                         { "field": "customer.history.paymentExpiredCount", "op": ">", "ref": "customer.history.completedCount" } ] },
      "reasonCode": "REPEATED_PAYMENT_EXPIRY" }
  ],
  "approvalGates": [
    { "when": { "field": "totalPrice", "op": ">=", "value": 2000000 }, "reasonCode": "HIGH_VALUE_REVIEW" },
    { "when": { "field": "customer.history.noShowCount", "op": ">=", "value": 2 }, "reasonCode": "NO_SHOW_HISTORY_REVIEW" }
  ],
  "base": [ { "when": { "field": "customer.tier", "op": "in", "value": ["GOLD", "PLATINUM", "DIAMOND"] }, "rate": 0.2 },
            { "rate": 0.5 } ],
  "risk": { "pLo": 0.05, "pHi": 0.30, "rLo": 0.2, "rHi": 0.8 },
  "adjustments": [ { "when": { "field": "demand.occupancyRate", "op": ">=", "value": 0.8 }, "op": "add", "value": 0.1, "reasonCode": "HIGH_DEMAND" } ],
  "bounds": { "floor": 0.0, "ceiling": 1.0, "step": 0.05 }
}
```

### 5.8. Làm rõ sau vòng phản biện thứ hai (28/11, Phần 2 duyệt)

| # | Điểm | Chốt (đã kiểm mã / số liệu) |
| :---: | :--- | :--- |
| R1 | Câu chữ của C2 | *Thành phần rủi ro không bao giờ làm mức cọc thấp hơn mức cọc tính theo cùng chính sách, cùng bối cảnh nhưng không có thành phần rủi ro.* Đúng cả khi có điều chỉnh `demand` hay thấp điểm (các điều chỉnh bối cảnh vẫn được giảm cọc; chỉ rủi ro thì không). Bảo đảm từ cấu trúc: `max` rồi các phép đơn điệu không giảm; có test thuộc tính so hai lần tính có / không có bảng rủi ro |
| R2 | `cancelledCount` và `lateCancelledCount` có chồng nhau không | **Không, cộng là đúng.** BE `Services/Deposit/CustomerHistoryCalculator.cs`: mỗi lần `CUSTOMER_CANCELLED` vào đúng một bộ đếm (`IsLateCancellation` ⇒ `lateCancelled`, ngược lại `cancelled`); INTEGRATION_SPEC dòng 179 định nghĩa hai tập rời nhau (hoàn đủ / không hoàn đủ); adapter khách sạn `tools/evidence/hotel_adapter.py`: `cancelledCount = previous_cancellations`, `lateCancelledCount = 0`. Phần 4 đánh giá **riêng từng định nghĩa nhãn** (calibration, độ ổn định theo thời gian, không chỉ AUC) trước khi chọn |
| R3 | Thời hạn ân hạn và quan sát có kết quả | BE (`HangfireExtensions`, `Jobs/BookingJob.cs`): `detect-no-show` mỗi 5 phút sau giờ bắt đầu + 15 phút; `process-expired-bookings` mỗi phút; `report-tadss-outcomes` mỗi 5 phút, 20 đơn mỗi lượt (khoảng 240 đơn/giờ) ⇒ bình thường outcome tới TADSS khoảng 10 phút sau giờ kết thúc. Mô hình rủi ro khai báo `outcomeGraceHours` (mặc định **24 giờ**: rộng hơn nhiều so với 10 phút để chịu được dồn việc hay BE dừng vài giờ). Mốc cắt dữ liệu học = lúc chạy − ân hạn; đơn có giờ kết thúc trước mốc cắt mà chưa có outcome ⇒ "thiếu outcome". **Đặc trưng chỉ lấy từ snapshot request** (`request_payload` lưu lúc quyết định), không bao giờ ghép dữ liệu hiện tại |
| R4 | Cỡ mẫu | Sửa ví dụ C6: 15 % ⇒ 20 %, α 0,05 **hai phía**, power 0,8 ⇒ **khoảng 905 đơn vị mỗi nhánh** (một phía khoảng 713). Chia theo khách nhưng một khách nhiều đơn ⇒ hiệu chỉnh hệ số thiết kế `DE = 1 + (m̄ − 1) × ICC` (m̄ = số đơn trung bình mỗi khách, ICC = tương quan outcome trong cùng khách) nếu đơn vị đo là đơn; phân tích bootstrap theo khách. Kết luận giữ nguyên: SmashCourt không đủ mẫu trước ngày bảo vệ, kết quả online nhỏ **không** được diễn giải thành bằng chứng thống kê |
| R5 | Dữ liệu lịch sử trong `trainingPolicies` | Không suy chính sách đã áp dụng từ cấu hình hiện tại, không coi mọi Default 2.x là một. Một quyết định vào tập học khi: (a) có `policy_set_id` thuộc danh sách (và `arm = control` khi đang có thí nghiệm); hoặc (b) quyết định cũ (trước Epic 6D) **qua kiểm từng bản ghi**: chạy lại `request_payload` đã lưu bằng file tham chiếu và khớp quyết định đã lưu trên các trường của C5. Không qua ⇒ loại, đếm vào chỉ số "loại vì không xác định được chính sách" |
| R6 | Đường lùi cọc 100 % khi không áp dụng được chính sách | Không gọi là "an toàn về nghiệp vụ" mặc định. Đây là quy tắc SmashCourt đã chốt cho mọi sự cố (CLAUDE.md: "mọi sự cố… đều cọc 100 %"), nên giữ cho SmashCourt, nhưng: mã lý do riêng (`POLICY_NOT_APPLICABLE`), metric riêng, loại thực thi `FALLBACK` ⇒ **không tính vào kết quả của chính sách thích ứng và không vào tập học**; ưu tiên định tuyến theo `currency` để không rơi vào nhánh này |
| R7 | Lưu đủ để tái lập ước lượng | Mỗi nhóm trong bảng rủi ro lưu `n`, `k`, p̂ cha, `m`, p̂, `w`; đầu bảng lưu băm mô hình (chứa `m`, `m_c`, ranh giới nhóm) |

**Hai giới hạn nghiên cứu (ghi nguyên văn vào báo cáo):**

1. Mô hình rủi ro dự đoán rủi ro **dưới chính sách Default**, không phải xác suất hành vi bất biến của khách; khách có thể đổi hành vi khi chính sách cọc đổi.
2. Dữ liệu khách sạn **không thay thế** outcome SmashCourt: nhãn `is_canceled`/`reservation_status` của khách sạn không tương đương `NO_SHOW` của SmashCourt. Trình bày **hai loại bằng chứng riêng**: khách sạn = khả năng học tín hiệu rủi ro trên một miền lớn; replay SmashCourt = tương thích, hành vi quyết định và khả năng áp dụng trên hệ mục tiêu. Không gộp thành tuyên bố "đã chứng minh hiệu quả dự đoán trên SmashCourt". Lưu ý thêm: lượt PT hiện **không gửi outcome về TADSS** (nhãn chỉ ở `meta` để phân tích) ⇒ Phần 4 phải nạp outcome khách sạn vào môi trường đánh giá để job hiệu chỉnh chạy đúng đường thật.

## 6. Phần 3 — Job hiệu chỉnh, kiểm định, kích hoạt, quay về (đã duyệt 28/11, sau một vòng phản biện)

Chu trình: **thu outcome → tạo ứng viên → kiểm định → kích hoạt nguyên tử → ra quyết định → audit**. Ba việc tách rời: tạo ứng viên, kiểm định ứng viên, kích hoạt ứng viên.

### 6.1. Lịch và quyền chạy

Mỗi ngày 03:00 giờ VN, hoặc chạy tay `deploy/tadss-risk.sh run`. Phải có lease (K6) hạn 30 phút; gia hạn giữ nguyên token; lấy lease mới thì token tăng đơn điệu. **Đồng hồ của lease là đồng hồ DB**, không dùng đồng hồ container (cách viết bằng LINQ / `ExecuteUpdateAsync` không SQL thô kiểm khi làm). Đang **tạm dừng** (6.6) thì job vẫn chạy để báo cáo nhưng không kích hoạt.

### 6.2. Lấy dữ liệu

- **R8. Mốc cắt nhất quán.** `T = lúc chạy − outcomeGraceHours`. Một quyết định vào tập dữ liệu khi: `requestedAt ∈ [T − W, T)` (**cửa sổ `W` tính theo thời điểm ra quyết định**, không theo ngày chơi; đúng với bài toán dự đoán lúc đặt chỗ); giờ kết thúc chơi `< T`; outcome có `occurredAt < T`. Outcome chưa tồn tại tại `T` ⇒ "thiếu outcome", không vào `n`. Đặc trưng chỉ lấy từ `request_payload` lưu lúc quyết định.
- Chỉ quyết định PRIMARY, loại thực thi khác `FALLBACK` (loại đường lùi kỹ thuật và `POLICY_NOT_APPLICABLE`, R6), thuộc `trainingPolicies` (R5).
- **R9. Không đếm trùng.** Mỗi quyết định tối đa một outcome: đã bảo đảm bằng ràng buộc DB `uq_decision_outcomes_decision_id`. Mỗi đơn một quyết định PRIMARY: BE dùng mã đơn làm idempotency key (`TadssClient.EvaluateAsync`). Phòng hờ cho nguồn khác (lượt replay dùng lại mã đơn): đơn có **> 1** quyết định PRIMARY trong cửa sổ ⇒ **loại cả đơn**, đếm vào thống kê "trùng đơn", không tự chọn một bản. Kiểm trong G0 (đếm phân biệt) và có test riêng.
- Khóa nhóm của mỗi đơn tính bằng **chính hàm thuần** strategy dùng lúc quyết định (`SegmentKey` trong `TADSS.Policy`) ⇒ lúc học và lúc dùng không lệch (test thuộc tính).
- Thống kê tập dữ liệu ghi kèm bảng: tổng, số bị loại theo từng lý do, thiếu outcome, trùng đơn, tỷ lệ gây thiệt hại chung.

### 6.3. Giao dịch (R13)

```text
Giao dịch A (REPEATABLE READ, chỉ đọc) : đọc quyết định + payload + outcome ⇒ tập dữ liệu nhất quán ⇒ ĐÓNG
Ngoài giao dịch                          : chia train / validation, tính nhóm, dựng ứng viên, G0…G5, băm nội dung
Giao dịch B (ghi, nguyên tử)             : kiểm lease ⇒ thêm risk_tables ⇒ thêm risk_table_activations ⇒ COMMIT
```

Giao dịch đọc không giữ mở trong lúc tính toán; bảng và bản kích hoạt cùng commit hoặc cùng hủy.

### 6.4. Tạo ứng viên và rào chắn (thứ tự R10)

**A1 (D-A). Kích hoạt đúng bảng đã được kiểm định.** Cửa sổ chia theo thời gian: phần cũ (mặc định 80 %) để học, phần mới nhất (20 %) để chấm; **bảng được kích hoạt là bảng học trên phần cũ**, không học lại trên toàn cửa sổ. Dữ liệu phần chấm không bị bỏ: cửa sổ trượt theo ngày nên phần đó dần vào phần học ở các lượt sau (trễ có kiểm soát). G3 lưu `trainingWindow`, `validationWindow`, số mẫu từng phần, băm của bảng được chấm ⇒ tái lập được đúng một lần kích hoạt.

| Bước | Nội dung | Đạt khi (giá trị mặc định trong file mô hình rủi ro; chốt lại sau Phần 4) |
| :--- | :--- | :--- |
| **G0** Toàn vẹn | Băm mô hình khớp mô hình chính sách đang chạy tham chiếu; không trùng đơn/outcome (R9) | Mọi kiểm đạt |
| **G1** Đủ dữ liệu | Trên phần học | `n ≥ minTotalObservations` (vd 300) và `k ≥ minLossEvents` (vd 30) |
| **G2** Chất lượng dữ liệu (R14) | Tỷ lệ thiếu outcome; tỷ lệ gây thiệt hại chung | Thiếu outcome ≤ `maxMissingOutcomeRate` (vd 5 %). Tỷ lệ chung trong `[globalRateMin, globalRateMax]` (ngưỡng tuyệt đối, luôn áp dụng); **có** bảng đang dùng và tương thích ⇒ thêm điều kiện không lệch quá `maxGlobalRateShift` (vd ±10 điểm %); **chưa có** hoặc không tương thích ⇒ chỉ ngưỡng tuyệt đối |
| Dựng ứng viên thô | Ước lượng theo tầng trên phần học (Mục 5.4) | |
| **G4** Giới hạn thay đổi (**bước biến đổi**, chạy trước G3; R10, R11) | Nhóm có ở cả hai bảng: kẹp về `p̂_cũ ± δ` (vd 0,05). **Nhóm mới**: không tự tạo xác suất, giữ giá trị suy từ nhóm cha theo cơ chế kéo về (không bao giờ gán 0 hay 0,5). **Nhóm biến mất**: bỏ khỏi bảng mới, request thuộc nhóm đó dùng nhóm cha. Sau kẹp **kiểm lại cấu trúc cha–con** (mỗi lá có chuỗi cha đầy đủ, đường dự phòng hợp lệ), không chỉ kiểm p̂ ∈ (0, 1). Chưa có bảng cũ ⇒ không kẹp | Tỷ lệ nhóm phải kẹp ≤ `maxClippedShare` (vd 20 %), vượt ⇒ dừng. Ghi số nhóm mới, biến mất, bị kẹp vào metadata lượt học |
| **G3** Kiểm định trên dữ liệu tương lai (R14) | Chấm **bảng sau kẹp** trên phần chấm bằng Brier score và ECE. ECE: **10 bin cố định chia đều [0, 1]**, bin có < 30 mẫu gộp vào bin kề (quy tắc cố định, ghi trong mô hình) | Tốt hơn mốc "tỷ lệ chung **tính trên phần học**"; **có** bảng đang dùng **và tương thích** (cùng băm mô hình) ⇒ thêm điều kiện không kém bảng đó quá `ε` (vd 2 %) trên cùng phần chấm; không tương thích ⇒ không so (không coi là cùng đại lượng) |
| **G5** Mô phỏng tác động | Cho các đơn phần chấm đi qua chính sách đang chạy với bảng cũ và **chính bảng này** | Tỷ lệ đơn đổi cọc > 20 điểm % ≤ `maxLargeChangeShare`; cọc trung bình không đổi quá `maxMeanShift` |

Trượt một bước ⇒ dừng, giữ bảng đang dùng (chưa có ⇒ mức nền, K5), ghi kết quả từng bước. Dữ liệu ít như SmashCourt hiện nay (9 outcome) ⇒ trượt G1 ⇒ chạy mức nền (tương đương Default): **không đủ bằng chứng thì không thích ứng**.

**B (D-B). `risk.p` không được đọc trong cổng ở v1** (cả `rejectGates` lẫn `approvalGates`). Lý do: (1) đổi pipeline đã chốt (rủi ro phải tính trước cổng duyệt); (2) `NEED_APPROVAL` là tác động nghiệp vụ khác tăng cọc (thời gian xác nhận, tải Manager, hết hạn duyệt) cần đánh giá riêng; (3) chưa đủ outcome để chứng minh ngưỡng chuyển sang duyệt. Rủi ro chỉ tác động mức cọc; **không bao giờ từ chối tự động vì điểm rủi ro**. Mở rộng sau là một thay đổi chính sách được đánh giá độc lập.

### 6.5. Kích hoạt và runtime nhận bảng

**R12.** Giao dịch B mở đầu bằng câu cập nhật `job_leases` với điều kiện **cả** `fencing_token = token của mình` **và** `lease_until > thời gian DB` (và chủ sở hữu, nếu schema có); số dòng cập nhật ≠ 1 ⇒ hủy giao dịch. Rồi thêm `risk_tables` (nội dung nhóm dạng JSONB) và `risk_table_activations` (id bảng mới, id bảng trước, kết quả G0…G5, ai/cái gì kích hoạt).

Runtime mỗi 60 s hỏi bản kích hoạt mới nhất; đổi thì nạp bảng, kiểm lại băm nội dung và băm mô hình (K5), dựng snapshot, thay nguyên khối. Nạp lỗi ⇒ giữ snapshot cũ, metric `risk_table_active_mismatch` cảnh báo. Mỗi quyết định ghi `risk_table_id` **lấy từ snapshot nó dùng** ⇒ audit đúng cả trong khoảng trễ ≤ 60 s.

### 6.6. Quay về, tắt, tiếp tục (R15)

| Lệnh | Làm gì (mọi lệnh ghi đều có giao dịch, lease khi cần, lưu `actor`, `reason`, thời điểm, trạng thái trước / sau) |
| :--- | :--- |
| `status` | Chỉ đọc, không cần lease |
| `rollback <id>` | Lấy lease; kiểm bảng đích **tương thích mô hình hiện tại** (không tương thích ⇒ **từ chối**, gợi ý `disable`; không bao giờ nạp bảng không tương thích chỉ vì nó từng được kích hoạt); ghi bản kích hoạt trỏ bảng đích **và bật tạm dừng trong cùng giao dịch** |
| `disable` | Lấy lease; ghi bản kích hoạt rỗng (mọi chính sách về mức nền) và bật tạm dừng, cùng giao dịch |
| `resume` | Tắt tạm dừng trong giao dịch có kiểm soát; không bắt buộc chạy học ngay |

### 6.7. Bảng sự cố

| Tình huống | Hệ thống làm gì |
| :--- | :--- |
| Ít dữ liệu / ít ca gây thiệt hại | G1 trượt, giữ bảng (chưa có ⇒ mức nền) |
| Thiếu outcome nhiều | G2 trượt, giữ bảng cũ, cảnh báo |
| Tỷ lệ chung nhảy bất thường | G2 hoặc G4 trượt, giữ bảng cũ, cảnh báo |
| Bảng mới dự đoán kém | G3 trượt, giữ bảng cũ |
| Job chết giữa chừng | Không commit, không đổi gì |
| Worker cũ chạy quá hạn lease | Lệch token hoặc lease hết hạn ⇒ hủy giao dịch |
| DB không truy cập được | Job lỗi, cảnh báo; quyết định chạy tiếp bằng snapshot hiện tại (K4) |
| Runtime không nạp được bảng đã kích hoạt | Giữ snapshot cũ, cảnh báo `active_mismatch` |
| Đổi file chính sách sang mô hình rủi ro khác | Bảng cũ không tương thích ⇒ mức nền + cảnh báo tới khi có bảng mới |
| Job trượt nhiều ngày | Bảng hiện tại vẫn dùng (đã kiểm định); cảnh báo khi tuổi > `maxTableAgeDays` hoặc 2 lượt liên tiếp trượt |

### 6.8. Giám sát và test

Metric: lượt chạy theo kết quả, trượt theo từng rào chắn, tuổi bảng, `active_mismatch`, số nhóm kẹp / mới / biến mất, tỷ lệ thiếu outcome, trùng đơn. Panel ở tab TADSS dashboard Vận hành; 3 cảnh báo (bảng quá cũ, 2 lượt trượt liên tiếp, lệch kích hoạt).

Test: toán Beta–Binomial có đáp án; mỗi rào chắn một ca đạt một ca trượt; R8 (outcome ghi sau `T` không lọt vào); R9 (trùng đơn bị loại cả đơn); R11 (nhóm mới / biến mất / cấu trúc cha–con sau kẹp); đua lease và lease hết hạn chưa ai lấy (R12, Testcontainers); kích hoạt nguyên tử (ném lỗi giữa hai câu ghi ⇒ DB không đổi); `rollback` từ chối bảng không tương thích; tạm dừng chặn tự kích hoạt; runtime nhận bảng và audit ghi đúng id; khóa nhóm lúc học trùng lúc dùng.

**Giới hạn khi diễn giải:** G3/G5 chứng minh chất lượng dự đoán và giới hạn tác động theo tiêu chí đặt trước, **không** chứng minh chính sách mới tối ưu hơn về kinh tế; hiệu quả kinh tế cần dữ liệu vận hành đủ lớn và thiết kế đánh giá phù hợp.

## 7. Phần 4 — Đánh giá offline và cổng offline (duyệt 28/11 kèm chỉnh sửa; thăm dò được chọn làm)

### 7.1. Hai dòng bằng chứng tách riêng (E1/E2)

| Dòng | Dữ liệu | Chứng minh | **Không** chứng minh |
| :--- | :--- | :--- | :--- |
| **E1** Học được tín hiệu rủi ro | Hotel Booking Demand (`tools/evidence/hotel_adapter.py`: tidytuesday 2020-02-11, SHA-256 `7c2ae42a…fc06`) | Học rủi ro có hiệu chuẩn tốt hơn "tỷ lệ chung" trên dữ liệu tương lai **thuộc miền khách sạn**, ổn định theo thời gian; chu trình job / rào chắn / kích hoạt chạy đúng | Dự đoán tốt cho khách đặt sân cầu lông; tối ưu kinh tế; nhân quả cọc ⇒ hành vi |
| **E2** Tương thích và hành vi trên hệ mục tiêu | Replay 215 đơn SmashCourt | Tương đương file Default với mã C#; đường dự phòng; luật `demand`; job **từ chối đúng** khi dữ liệu ít | Khả năng dự đoán trên SmashCourt: dữ liệu là dữ liệu thử giai đoạn Đồ án 1 (`CANCELLED` 82, `NO_SHOW` 78, `COMPLETED` 40, hủy chờ hoàn / đã hoàn 14, `PENDING_PAYMENT` 1 ⇒ không đến 78/118 ≈ 66 %), sinh dưới `STATIC_100` |

Kết hợp E1 + E2 chỉ chứng minh: *một kiến trúc học được tín hiệu trên một bộ dữ liệu bên ngoài, và tích hợp, vận hành đúng trên hệ mục tiêu*. **E2 phải đủ mạnh độc lập**: TADSS Runtime có giá trị kỹ thuật kể cả khi phần thích ứng chưa đủ bằng chứng để bật.

### 7.2. Dữ liệu E1 (E1.1–E1.5)

- **E1.1 Nhãn.** L1 = `[NO_SHOW]` là **nhãn chính** nếu thăm dò xác nhận đủ sự kiện để qua G1; L2 = `[NO_SHOW, Canceled]` là **phân tích độ nhạy** với giả định ánh xạ được công bố. Khi cho L2 chạy qua job thật, adapter dùng ánh xạ riêng và ghi rõ `Canceled` là **nhãn hủy của dataset khách sạn**, không phải outcome đã xác minh là `CANCELLED_BY_CUSTOMER` (dataset không cho biết ai hủy). Không trình bày L2 như bằng chứng cùng một định nghĩa outcome chạy được trên cả khách sạn và SmashCourt.
- **E1.2 Thời điểm outcome là proxy.** `reservation_status_date` là ngày trạng thái được ghi, độ phân giải **ngày**, không phải thời điểm sự kiện. Adapter ghi trường `outcomeTimestampProxy`; quy ước đổi ngày ⇒ thời điểm: **cuối ngày đó (23:59:59 giờ khách sạn)** (thận trọng: outcome chỉ được coi là đã biết sau khi ngày đó kết thúc); bản ghi có proxy ≥ `T` không vào tập học tại mốc `T`.
- **E1.3 Nguồn gốc chính sách của dữ liệu ngoài.** Lọc `deposit_type = No Deposit` là thông tin **chính sách nguồn của dataset**, không phải `policy_set_id` của TADSS. Adapter đánh giá ghi provenance riêng `source_dataset = HOTEL_BOOKING_DEMAND`, `source_policy = HOTEL_NO_DEPOSIT`, `source_policy_version = DATASET_DEFINED`; mô hình rủi ro khai báo nguồn lịch sử được phép. Production vẫn chỉ nhận quyết định TADSS có provenance hợp lệ theo R5; chỉ harness đánh giá được cấp provenance dataset ngoài. **Không tạo `policy_set_id` giả.**
- **E1.4 Chỉ dùng đặc trưng có tại lúc đặt.** Thời điểm đặt tái tạo = ngày đến − `lead_time` (độ phân giải ngày; giờ không có). Bảng đặc trưng (Mục 7.6) phân loại từng cột: dùng được / loại vì có thể chứa thông tin sau lúc đặt / không có trong contract. `localHour`, `occupancyRate`, `waitlistCount` **không có** trong dataset ⇒ không giả lập rồi báo như dữ liệu thật; luật dùng chúng không được đánh giá ở E1 (đánh giá hành vi `demand` ở E2).
- **E1.5 Mô phỏng theo thời gian (rolling origin).** Tại mỗi mốc `t`: (1) đóng băng `t`, mốc cắt, dữ liệu lịch sử, bảng đang kích hoạt; (2) chạy job với dữ liệu thỏa R8 và provenance hợp lệ; (3) G0…G5, kích hoạt nếu đạt (A1); (4) các đơn **đặt** trong tháng tiếp theo đi qua chính sách với bảng đang kích hoạt ở thời điểm đó; (5) chỉ dùng outcome khi đã tới thời điểm quan sát được. Outcome tháng sau vẫn sinh dưới chính sách `No Deposit` lịch sử ⇒ chỉ là **mô phỏng quyết định trên đặc trưng và outcome quan sát được**, không tái hiện hành vi khách nếu thật sự phải đặt cọc.

### 7.3. Đăng ký trước: tập dữ liệu và ranh giới (chốt 29/11, **trước khi mở dữ liệu**)

| Mục | Chốt | Lý do |
| :--- | :--- | :--- |
| Quần thể | `deposit_type = No Deposit`, `lead_time ≤ 180` ngày, cả hai khách sạn (City, Resort), bỏ dòng thiếu ngày | Dataset chỉ chứa đơn có **ngày đến** trong 01/07/2015…31/08/2017 ⇒ đơn đặt gần cuối kỳ mà đến sau 31/08/2017 bị thiếu (cắt cụt); giới hạn `lead_time ≤ 180` cho **mọi** giai đoạn ⇒ mọi đơn đặt trong `[01/07/2015, 04/03/2017)` được quan sát đầy đủ. Số dòng bị loại do giới hạn này được báo cáo |
| Trục thời gian | Thời điểm đặt tái tạo (`requestedAt`), theo R8 | Bài toán dự đoán lúc đặt chỗ |
| **Khởi động** | `requestedAt ∈ [01/07/2015, 01/01/2016)` | Tích lũy cửa sổ học đầu tiên |
| **Chọn tham số** | `requestedAt ∈ [01/01/2016, 01/09/2016)` | Chọn nhãn chính, `pLo/pHi/rLo/rHi`, ngưỡng G0…G5 và O3…O5 |
| **Kiểm tra cuối** | `requestedAt ∈ [01/09/2016, 01/03/2017)` | **Chỉ chạy một lần** với cấu hình đã đóng băng |
| Cửa sổ học `W` | 180 ngày; mốc rolling origin: ngày đầu mỗi tháng; `outcomeGraceHours` theo R3 | |

Quy tắc bảo vệ tập kiểm tra: **thăm dò và chọn tham số chỉ dùng dữ liệu có `requestedAt < 01/09/2016`**; không xem phân bố, không chọn lại nhãn, không sửa ngưỡng sau khi thấy kết quả kiểm tra; không chọn bộ tham số tốt nhất trong nhiều bộ đã thử trên tập kiểm tra. Nếu muốn công bố kết quả L1 và L2 trên tập kiểm tra thì đó là **phân tích độ nhạy định trước**, không dùng để đổi cấu hình được deploy. Ngưỡng đánh giá phải có lý do nghiệp vụ / thống kê, **không** chỉnh cho tới khi mô hình vượt.

### 7.4. Chỉ số

- **Mức xác suất:** Brier, **Brier Skill Score** `BSS = 1 − BS_model / BS_baseline` (baseline = tỷ lệ chung tính trên phần học), ECE (10 bin chia đều [0, 1], bin < 30 mẫu gộp bin kề, bin rỗng bỏ), AUC, đường tin cậy; mỗi giai đoạn báo kèm số positive / negative.
- **O5 đổi tên thành chỉ số proxy:** `Deposit Coverage Proxy` = `Σ_{đơn gây thiệt hại} r·P / Σ_{đơn gây thiệt hại} P`; `Good-Customer Deposit Burden Proxy` = cọc giả định trung bình của đơn không gây thiệt hại. Ghi nguyên văn trong báo cáo: *"Đây là chỉ số mô phỏng chính sách trên outcome cố định của dữ liệu lịch sử, không phải doanh thu thu hồi, tiền phạt thực tế hay tác động kinh tế quan sát được."* Mức 100 % gọi là **mốc tham chiếu 100 %**, không gọi là chính sách hiện hành của dataset.
- Không biến Phần 4 thành cuộc thi tìm đường biên đẹp nhất: **mọi bộ tham số không tốt hơn mốc tham chiếu cũng là kết quả hợp lệ.**

### 7.5. Cổng offline

| # | Tiêu chí | Ngưỡng | Trượt thì |
| :---: | :--- | :--- | :--- |
| **O1a** Tương đương contract | Replay 215 đơn SmashCourt: so các trường C5 giữa Default C# và file Default; **cộng** test biên và test thuộc tính cho DSL (cổng, làm tròn, chặn, thứ tự điều chỉnh) | 100 % | **Không lên deploy bước nào** |
| **O1b** Nhất quán harness | Dataset khách sạn sau adapter: chỉ so các trường ánh xạ hợp lệ, ghi rõ giá trị mặc định adapter tự đặt | 100 % trên phạm vi đó | Sửa harness; **không thay thế O1a** |
| **O2** Bất biến bộ máy | Đơn điệu theo p̂, trong [floor, ceiling], xác định, một snapshot mỗi request; SC7 (0 lỗi contract) | Đạt hết | Không lên deploy |
| **O3** Học được tín hiệu (E1, nhãn chính, kiểm tra cuối) | **BSS tổng trên tập kiểm tra > 0** kèm khoảng tin cậy (bootstrap); không suy giảm nghiêm trọng ở giai đoạn riêng lẻ (định nghĩa chốt sau thăm dò); ECE và AUC **báo cáo bổ trợ** (không phải điều kiện đủ duy nhất; nhãn hiếm làm chúng dao động) | Chốt sau thăm dò, trước khi mở tập kiểm tra | Bộ máy + file Default vẫn lên deploy (bước 2); **file thích ứng không bật** (bước 3) |
| **O4** Ổn định | Lượt mô phỏng phân loại `ACTIVATED`, `REJECTED_BY_GUARDRAIL` (rào chắn từ chối đúng), `NOT_ELIGIBLE` (chưa đủ dữ liệu / khởi động: báo cáo, không tính lỗi), `EXECUTION_FAILURE` (lỗi kỹ thuật). Mẫu số tỷ lệ = các lượt **đủ điều kiện chạy hiệu chỉnh**; tách nhánh kích hoạt lần đầu và nhánh cập nhật | `EXECUTION_FAILURE = 0`; tỷ lệ `ACTIVATED` trong lượt đủ điều kiện chốt sau thăm dò | Như O3 |
| **O5** Đánh đổi (proxy) | Có ít nhất một bộ tham số (chọn trên dải chọn tham số) mà trên tập kiểm tra có Coverage Proxy ≥ mốc tham chiếu (cùng Burden Proxy) hoặc Burden Proxy ≤ mốc (cùng Coverage) | Ghi nhận trung thực | Như O3 |
| **O6** Hiệu năng | Benchmark file Default **đã biên dịch trong snapshot** (không đọc file, parse JSON, biên dịch biểu thức trong đường request) so với Default C#: cùng máy, cấu hình, dữ liệu, trạng thái cache, có khởi động trước, đủ số request; báo p50 / p95 / p99 và số lượt | p95 tăng ≤ 5 ms | Tối ưu rồi đo lại |

O1a, O2 chặn **bộ máy**; O3–O5 chỉ chặn **file thích ứng**.

### 7.6. Thăm dò nửa ngày (người phản biện chọn làm 28/11)

**Phạm vi chỉ** `requestedAt < 01/09/2016` (khởi động + chọn tham số). Mã thăm dò **viết ngoài repo, dùng xong bỏ** (thư viện chuẩn Python, `python -I`; dữ liệu tải theo URL + SHA-256 ghim trong `hotel_adapter.py` vào thư mục riêng). Sáu đầu ra bắt buộc (ưu tiên 1, 2, 4, 5 nếu thiếu thời gian):

1. Số `NO_SHOW`, `Canceled`, `Check-Out` theo từng cửa sổ 180 ngày ở mỗi mốc.
2. G1 dự kiến (`n`, `k`) ở từng mốc cho L1 và L2.
3. Brier, AUC của baseline và mô hình phân tầng theo thời gian.
4. Bảng đặc trưng: dùng được / loại vì rò rỉ hoặc không chắc / không có trong contract.
5. Đề xuất nhãn chính.
6. Bộ tham số và ngưỡng đề xuất để **đóng băng trước khi mở tập kiểm tra**.

Kết quả ghi vào Mục 7.7.

### 7.7. Kết quả thăm dò (29/11, chỉ dải phát triển)

**Cách chạy.** Mã ngoài repo, dùng xong bỏ (thư viện chuẩn Python, `python -I`); dữ liệu tải theo URL ghim trong `hotel_adapter.py`, **SHA-256 khớp** `7c2ae42a…fc06`. Dòng có `requestedAt ≥ 01/09/2016` bị bỏ **ngay lúc đọc, trước mọi phép đếm theo nhãn**. Lọc: 119.390 dòng gốc ⇒ 45.904 dòng thuộc tập kiểm tra trở về sau (bỏ), 11.318 không phải `No Deposit`, 12.786 `lead_time > 180`, 3.414 đặt trước 01/07/2015 ⇒ **giữ 45.968 đơn**. Mô hình thăm dò chỉ dùng trường có trong request của adapter: tầng `toàn bộ → nhóm lịch sử (chưa có / có hoàn tất / có hủy) → × nhóm đặt trước (0–7, 8–30, 31–90, 91–180 ngày) → × market_segment (metadata)`, `m = 20`, bằng chứng cá nhân `m_c = 5` theo ánh xạ C3. Mốc ngày đầu tháng, `T` = mốc − 24 giờ, R8 áp dụng (đơn kết thúc trước `T`, outcome proxy đã biết trước `T`); đánh giá trên các đơn **đặt** trong tháng sau mốc.

**1–2. Số sự kiện và G1 theo cửa sổ 180 ngày** (thiếu outcome = 0 ở mọi mốc: dataset đầy đủ theo cách dựng):

| Mốc | Đơn trong cửa sổ | Check-Out | Canceled | No-Show | L1 `n` / `k` / G1 | L2 `n` / `k` / G1 |
| :--- | ---: | ---: | ---: | ---: | :--- | :--- |
| 08/2015 | 348 | 281 | 65 | 2 | 283 / 2 / trượt | 348 / 67 / đạt |
| 09/2015 | 2.109 | 1.638 | 455 | 16 | 1.654 / 16 / trượt | 2.109 / 471 / đạt |
| 10/2015 | 4.442 | 3.613 | 781 | 48 | 3.661 / 48 / đạt | 4.442 / 829 / đạt |
| 01/2016 | 11.233 | 9.330 | 1.769 | 134 | 9.464 / 134 / đạt | 11.233 / 1.903 / đạt |
| 04/2016 | 13.098 | 10.574 | 2.225 | 299 | 10.873 / 299 / đạt | 13.098 / 2.524 / đạt |
| 08/2016 | 15.482 | 11.708 | 3.488 | 286 | 11.994 / 286 / đạt | 15.482 / 3.774 / đạt |

(Các mốc 11/2015–07/2016 cùng xu hướng; đủ ở `spike_report.json` ngoài repo.) No-Show chiếm khoảng 2–2,5 % đơn đã tới ngày; Canceled khoảng 15–23 %. L1 qua G1 từ mốc thứ ba; L2 qua ngay mốc đầu.

**3. Chất lượng dự đoán trên 8 tháng chọn tham số** (đơn đặt 01/2016…08/2016):

| | L1 = `[NO_SHOW]` | L2 = `[NO_SHOW, Canceled]` |
| :--- | :--- | :--- |
| Số đơn chấm / positive | 22.439 / 447 | 30.510 / 8.518 |
| BSS từng tháng | **âm cả 8 tháng** (−0,002 … −0,108) | **dương cả 8 tháng** (+0,051 … +0,118) |
| BSS gộp (KTC 95 %, bootstrap 500 lần theo đơn) | **−0,020 (−0,024; −0,016)** | **+0,082 (+0,077; +0,088)** |
| AUC gộp (theo tháng) | 0,515 (0,499 … 0,588): ngang đoán ngẫu nhiên | 0,666 (0,629 … 0,691) |
| ECE gộp (theo tháng) | 0,003 (vô nghĩa: tỷ lệ nền khoảng 2 %) | 0,061 (0,019 … 0,087; giảm dần về các tháng sau) |

**Kết luận thăm dò:** với **các trường có trong contract**, *không đến* **không học được** trên dữ liệu khách sạn (mô hình kém hơn dùng tỷ lệ chung, KTC nằm hẳn dưới 0); *không đến hoặc hủy* **học được**, ổn định qua các tháng.

**4. Đặc trưng** (E1.4):

| Nhóm | Cột |
| :--- | :--- |
| Dùng được (có lúc đặt, có trong request của adapter) | `lead_time`, ngày đến (thứ, tháng), số đêm, `is_repeated_guest`, `previous_cancellations`, `previous_bookings_not_canceled`; `market_segment`, `distribution_channel`, `customer_type` (qua `metadata`, phải khai báo trong manifest) |
| Loại: là nhãn / thời điểm nhãn | `is_canceled`, `reservation_status`, `reservation_status_date` |
| Loại: có thể chứa thông tin sau lúc đặt (thận trọng) | `booking_changes`, `assigned_room_type`, `days_in_waiting_list`, `required_car_parking_spaces`, `total_of_special_requests` |
| Không chắc có lúc đặt | `adr` (giá trung bình mỗi đêm có thể tính từ giao dịch sau lúc đặt); adapter đang dùng `adr × số đêm` làm `totalPrice` ⇒ **thăm dò không dùng giá**, chỉ số proxy tính **không trọng số giá** (trung bình tỷ lệ) |
| Adapter không dùng | `country`, `agent`, `company`, `meal`, `adults`, `children`, `babies`, `reserved_room_type` |
| Không có trong dataset / contract cho E1 | giờ trong ngày (`localHour`), `occupancyRate`, `waitlistCount`, hạng (luôn STANDARD), kênh contract (luôn ONLINE) |

**5. Đề xuất nhãn chính: L2, kèm cảnh báo; L1 làm phân tích độ nhạy.** Theo đúng câu chữ của E1.1 thì L1 "đủ sự kiện để qua G1" từ mốc thứ ba, nhưng thăm dò cho thấy L1 **không mang tín hiệu học được** với các trường contract (BSS âm mọi tháng) ⇒ chọn L1 làm nhãn chính gần như chắc chắn trượt O3 vì lý do dữ liệu chứ không vì bộ máy. Chọn L2 nghĩa là E1 chứng minh "học được rủi ro *không sử dụng đơn* (không đến hoặc hủy, theo nhãn của dataset)" với giả định ánh xạ `Canceled` đã công bố (E1.1). Quyết định này dùng **chỉ dữ liệu phát triển** (đúng quy tắc 7.3). **Chốt 29/11 theo đề xuất** (người dùng: "ok viết đi"); sửa được nếu người phản biện phản đối trước khi mở tập kiểm tra.

Hệ quả cho SmashCourt (không suy từ dữ liệu khách sạn, giới hạn 2): nhãn của mô hình rủi ro **chạy thật trên SmashCourt** là quyết định nghiệp vụ riêng; với SmashCourt, phần lớn lần hủy được hoàn tiền theo chính sách nên "hủy" không đồng nghĩa thiệt hại. Trên deploy hiện tại job sẽ trượt G1 (9 outcome) nên chính sách chạy ở mức nền dù chọn nhãn nào.

**6. Tham số và ngưỡng đóng băng trước khi mở tập kiểm tra** (chốt 29/11 theo đề xuất):

| Mục | Đề xuất | Căn cứ |
| :--- | :--- | :--- |
| Mô hình rủi ro E1 | Tầng như trên, `m = 20`, `m_c = 5`, `W = 180` ngày, G1 `minTotalObservations = 300`, `minLossEvents = 30` | Giá trị thăm dò; G1 không chặn sau khởi động |
| O3 (nhãn chính) | **BSS trên tập kiểm tra > 0 và cận dưới KTC 95 % > 0**; không tháng nào BSS < −0,05 ("suy giảm nghiêm trọng"); ECE, AUC **báo cáo**, không làm điều kiện cứng | Ngưỡng ECE ≤ 0,05 đề xuất ban đầu **không có căn cứ** và dải phát triển đã vượt (0,061); theo O3 đã duyệt, ECE là chỉ số bổ trợ. Không hạ ngưỡng để vừa: bỏ vai trò điều kiện cứng, giữ báo cáo |
| O5 dưới C2 | C2 cấm rủi ro làm giảm cọc ⇒ so với mốc phẳng 50 %, gánh nặng **không thể giảm**; tiêu chí đổi thành: **tỷ lệ tăng Coverage Proxy / tăng Burden Proxy > 1** (cọc dồn vào đơn gây thiệt hại nhiều hơn đơn tốt) | Dải phát triển (L2): bộ `pLo 0,10 / pHi 0,40 / rLo 0,2 / rHi 0,8` ⇒ coverage 0,50 ⇒ 0,615, burden 0,50 ⇒ 0,567, tỷ lệ **1,72** (cao nhất trong lưới thử); với L1 mọi bộ gần như không đổi cọc (p̂ hiếm khi vượt `pLo`) |
| Bộ tham số ánh xạ cho E1 | `pLo 0,10, pHi 0,40, rLo 0,2, rHi 0,8`, mức nền 50 % (hạng STANDARD) | Chọn trên dải chọn tham số theo tiêu chí O5 mới |
| O4 | Tỷ lệ `ACTIVATED` trong các lượt đủ điều kiện ≥ 80 %, `EXECUTION_FAILURE = 0` | Cam kết trước (thăm dò chưa mô phỏng G2…G5) |

Giới hạn của thăm dò: mô hình viết lại ngoài TADSS (không phải bộ máy thật); không mô phỏng G2…G5 và việc kẹp G4; bootstrap theo đơn (dataset không có mã khách); chỉ số proxy không trọng số giá.

### 7.8. K10 và điều chỉnh khi lập plan triển khai

**K10. Cache cho file chính sách** (chốt 29/11 theo đề xuất): v1 `PolicyDecisionStrategy` **tắt cache** (cùng lý do P6-58: khóa chứa mã đơn ⇒ 0 lần trúng / 1.147; đánh giá chính sách vài micro giây, rẻ hơn một vòng Redis). Nếu sau này strategy tốn kém bật cache: dấu vân tay trong khóa = **băm nội dung bộ chính sách + băm bảng rủi ro** lấy từ snapshot (không dùng chuỗi `version`); giá trị lưu kèm dấu vân tay và băm request, **đọc ra so lại**, lệch thì tính lại; lỗi Redis tính lại như hiện nay. Redis giữ nguyên trong đồ án (người dùng chốt 28/11: không xóa; deploy tắt cache theo P6-58, môi trường đánh giá giữ để chứng minh cơ chế).

**Điều chỉnh R6 khi lập plan triển khai (29/11).** Khi không áp dụng được chính sách (ví dụ tiền tệ khác), `PolicyDecisionStrategy` **tự trả** `APPROVED` cọc 100 % với mã `POLICY_NOT_APPLICABLE` thay vì ném lỗi để đi đường lùi Polly: đường lùi nằm ở Infrastructure, muốn ra mã riêng thì Infrastructure phải biết kiểu lỗi của `TADSS.Policy` (phá ranh giới tầng). Hệ quả không đổi: mã riêng, metric riêng theo mã, job học **loại theo mã lý do** (thêm vào điều kiện lấy dữ liệu 6.2 bên cạnh loại thực thi `FALLBACK`), không tính vào kết quả chính sách thích ứng.


## 8. Việc còn mở

| # | Việc | Trạng thái |
| :---: | :--- | :--- |
| 1 | ~~Phần 3~~ | **Xong 28/11** (Mục 6) |
| 2 | ~~Phần 4~~ | **Duyệt 28/11** kèm chỉnh sửa (Mục 7) |
| 3 | Thăm dò nửa ngày trên dữ liệu khách sạn | Chốt làm (Mục 7.6); kết quả ở Mục 7.7; sau đó đóng băng nhãn, đặc trưng, tham số, ngưỡng |
| 4 | BE: tính và gửi `demand` (tỷ lệ lấp đầy chi nhánh trong ngày, số người chờ từ `slot_interests`) trên nhánh BE riêng | Chốt làm (Q1), chưa thiết kế chi tiết |
| 5 | Viết plan triển khai theo task (sau khi Phần 3, 4 được duyệt), rồi mới code | |
| 6 | Mã quyết định P6-66 trở đi cho từng quyết định khi spec chốt | P6-65 đã mở |
