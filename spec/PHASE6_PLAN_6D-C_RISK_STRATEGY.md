# Epic 6D — Đợt C: gỡ bộ máy chính sách, strategy rủi ro C# chọn theo phân tích

| | |
| :--- | :--- |
| **Trạng thái** | Mở 10/12/2026 (P6-79 trong [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md)). **R1 (gỡ bộ máy chính sách) đã code, chưa deploy**; R2 (strategy rủi ro) đang thiết kế: các mục ghi "đề xuất" chờ người dùng duyệt từng phần trước khi code |
| **Thay cho** | Ba plan 6D trước (thiết kế DSL `PHASE6_PLAN_6D_ADAPTIVE_POLICY.md`, plan đợt A `PHASE6_PLAN_6D-A_POLICY_ENGINE.md`, plan đa tenant `PHASE6_PLAN_6D-B_TENANT_STRATEGY_RUNTIME.md`), **đã xóa 10/12** theo yêu cầu người dùng; hai bản đầu tra lại qua git (`c094e01`). Phần nền thống kê còn dùng (nhãn, mô hình rủi ro, tập dữ liệu đăng ký trước, kết quả thăm dò 29/11) chuyển vào **Phụ lục A** của file này |
| **Nhánh** | TADSS `feat/phase-6d-risk-strategy` (từ `develop` `c094e01`); BE `develop` (chỉ compose deploy) |
| **Lịch** | Đóng băng mã tối 16/12 · chạy lại toàn bộ bằng chứng 17–19/12 · gắn tag, đóng băng 20/12 · viết báo cáo 21–26/12 |

## 1. Quyết định đã chốt (người dùng, 10/12/2026)

| # | Quyết định | Lời người dùng / lý do |
| :---: | :--- | :--- |
| 1 | **Bỏ hẳn đa tenant** (đợt B cũ) | "về multi tenant thì tôi nghĩ sẽ không kịp"; Proposal xếp đa nền tảng vào Mục 9 hướng phát triển; ước lượng ≈ 24,5 ngày công so với khoảng 10 ngày lịch còn lại |
| 2 | **R1: gỡ hẳn bộ máy chính sách dạng dữ liệu** (`TADSS.Policy` và mọi thứ quanh nó) **và dọn DB ngay bằng migration** | "policy rồi strategy bị lẫn lộn so với ban đầu ... cần phải clean và refactor lại"; "clean luôn đi, chạy giờ luôn" |
| 3 | **R2: strategy C# mới `RiskAdjusted`**, chỉ phụ thuộc SDK, bảng rủi ro **học offline rồi đóng băng** vào cấu hình strategy | Proposal Mục 1 nêu đúng nhu cầu "tăng cọc với khách hay bùng lịch"; học liên tục là hướng phát triển (Proposal Mục 9) |
| 4 | **Không bỏ strategy nào**: `DefaultDecisionStrategy`, `MockAlternativeDecisionStrategy`, `RiskAdjusted` cùng tồn tại | "không có bỏ chiến lược nào hết" |
| 5 | **Mỗi request tự chuyển tới strategy hợp lý theo quy tắc định tuyến có được từ phân tích**, không gán cứng một strategy cho mọi đơn | "phải được phân tích và sử dụng bằng cách tự forward tới chiến lược hợp lý ... chứ không có hardcode routing đến 1 chiến lược nào cả"; đúng Proposal Mục 2 ("định tuyến strategy theo từng yêu cầu dựa trên quy tắc cấu hình") |
| 6 | **Shadow trước, PRIMARY sau khi qua cổng có tiêu chí chốt trước** | Không đưa strategy chưa đo vào quyết định thật |
| 7 | **Kiểm thử trước khi deploy là bắt buộc**; so trước / sau: cọc có linh hoạt hơn không, quyết định có tốt hơn không; chưa ổn thì cải tiến; **bản deploy cuối phải là bản tốt nhất, có phân tích đủ mọi mặt** | "bản deploy ra cuối cùng phải là bản tốt nhất với việc dynamic các chiến lược và có sự phân tích kỹ càng" |
| 8 | **Nhiều ca kiểm thử từ mã nguồn tới E2E, gồm ca đặc biệt và ca thực tế**, không chỉ ca thuận lợi | "đâu thể nào mà trả kết quả như bình thường ở các happy case được" |

## 2. Kết quả cuối cùng muốn đạt (để người dùng đối chiếu)

Khi đợt C xong (trước 20/12), hệ thống ở trạng thái sau. Mỗi dòng là một điều kiểm được.

**Kiến trúc TADSS**

1. Chỉ còn **một cơ chế** chọn chính sách: strategy C# (`IReservationDecisionStrategy`) đăng ký qua DI, chọn bằng `Tadss:Routing`. Không còn `TADSS.Policy`, thư mục `policies/`, `Tadss:Policies`, snapshot chính sách, bảng `policy_sets` hay năm cột nguồn gốc. Schema `tadss` trùng schema trước đợt A (IT-15 chứng minh).
2. Ba strategy cùng chạy, mỗi cái có vai trò rõ:
   - `DefaultDecisionStrategy` 2.2.0: cọc theo hạng, lịch sử, giá trị đơn, giảm cọc giờ thấp điểm (P6-59). Đây cũng là **mức nền** mà `RiskAdjusted` dựa vào.
   - `MockAlternativeDecisionStrategy` 2.0.0: cọc theo khung giờ. Vai trò: đối chứng (shadow) và strategy định tuyến được cho nhóm phân tích chỉ ra là phù hợp. Không bị gỡ.
   - `RiskAdjusted` (mới): lấy quyết định của strategy nền rồi **chỉ nâng cọc** theo rủi ro không sử dụng đơn ước lượng từ bảng học offline. Không bao giờ thấp hơn nền (C2, Phụ lục A.2), không đổi `REJECTED` / `NEED_APPROVAL` của nền.
3. **Định tuyến theo phân tích**: `Tadss:Routing` có các luật theo nhóm khách / thời điểm (hạng, khách vãng lai, giờ cao điểm, chi nhánh, kênh). Nhóm nào sang strategy nào do **bảng phân tích offline** quyết định (Mục 4.2). Mỗi luật có dòng giải thích trong plan và trong báo cáo. Đổi luật là sửa cấu hình, nạp nóng, không build lại.
4. Contract v2.0.0 **không đổi** (wire, schema, baseline public API). Strategy mới chỉ thêm `reasonCode` mới, được phép theo INTEGRATION_SPEC Mục 6.

**Chất lượng quyết định (so trước / sau, cùng dữ liệu)**

5. Trên dữ liệu khách sạn, tập kiểm tra đã niêm phong (mở **một lần**): `RiskAdjusted` qua O3 (BSS > 0, cận dưới KTC 95 % > 0) và O5 (tỷ lệ tăng Coverage / tăng Burden > 1). Trượt thì ghi trung thực, `RiskAdjusted` **không** lên PRIMARY.
6. **Cọc linh hoạt hơn, đo được**: số mức cọc khác nhau, độ lệch chuẩn của tỷ lệ cọc, và phân bố tỷ lệ cọc theo nhóm rủi ro so với Default (hiện mọi đơn khách sạn được duyệt ra đúng một mức 50 %).
7. Trên replay SmashCourt (215 đơn) và 255 quyết định thật đã lưu trên deploy: mọi quyết định của `RiskAdjusted` ≥ cọc của Default cùng đơn; không đơn nào đổi trạng thái; liệt kê từng đơn bị nâng cọc kèm lý do.
8. Hiệu năng: p95 của đường quyết định không tăng quá 5 ms so với Default (cùng máy, cùng tải).

**Triển khai**

9. Bản deploy chạy image R1 + R2. `RiskAdjusted` chạy **shadow** trước, sau đó lên PRIMARY cho đúng các nhóm đã qua cổng (Mục 4.4). Quay về là sửa `Tadss:Routing`, không build lại.
10. Trước khi áp migration gỡ schema lên deploy: có bản sao lưu `pg_dump` và đã thử khôi phục.

**Bằng chứng mới cho báo cáo (17–19/12)**

11. Chạy lại toàn bộ trên image cuối: unit, integration, mutation (Stryker), lượt đánh giá đầy đủ (Evidence Pack mới thay EV-20261017), k6 (SP-xx, LT-04), tiêm lỗi FI, E2E Playwright nhóm A, B, C và **nhóm D mới**, SC6. Báo cáo tổng `perf/results/BAO_CAO_MOI_NHAT.html` cập nhật bằng `python perf/board.py update`.

## 3. R1 — Gỡ bộ máy chính sách (đã code 10/12, chưa deploy)

| Việc | Kết quả |
| :--- | :--- |
| Mã | Khôi phục `src/`, `tests/`, `Dockerfile`, `TADSS.slnx`, dashboard `tadss-runtime.json`, `.gitattributes` về `f127605` (ngay trước đợt A). Gỡ `src/TADSS.Policy`, `src/TADSS.Runtime.Api/policies` |
| Migration | `20261210141415_RemovePolicyEngineSchema`: gỡ khóa ngoại, bảng `policy_sets` (kéo theo hai trigger chỉ ghi thêm), ràng buộc `ck_de_experiment` và năm cột `arm`, `experiment_id`, `policy_set_id`, `risk_fallback_reason`, `risk_table_id`. `Down` dựng lại đúng schema cũ, gồm hai trigger (EF không sinh, viết tay). Hàm `tadss.reject_mutation()` giữ vì thuộc `DecisionPersistenceV2`. Model snapshot trùng `f127605`; `has-pending-model-changes` báo không có thay đổi |
| Test | `MigrationsAssemblyTests` thêm ID mới; `PolicyEngineSchemaRemovalTests` (IT-15, 3 test): schema cuối trùng schema trước đợt A; gỡ trên database có bộ chính sách và quyết định mang đủ năm cột mà không mất quyết định nào; `Down` dựng lại bảng, trigger (UPDATE bị từ chối), rồi `Up` gỡ lại |
| Tài liệu | ADR-014 thu hồi (giữ làm hồ sơ, `docs/README.md` ghi "lịch sử"); khôi phục CLAUDE.md, SAS, DECISION_PERSISTENCE_INVARIANTS, INTEGRATION_SPEC, CONFIGURATION_REFERENCE về trước đợt A; gỡ RUNBOOK mục 2.7; methodology thu hồi mã UT-16, UT-17, IT-16, OPS-11 (không dùng lại); sinh lại `tests/catalog.yaml` |
| BE | Gỡ `Tadss__Policies__Enabled` khỏi `deploy/docker-compose.yml` (image R1 không đọc khóa này, để lại chỉ gây hiểu nhầm) |
| Đã kiểm | `dotnet build --warnaserror` 0 cảnh báo; unit 2002/2002 đạt. **Chưa chạy integration** (Docker Desktop đang tắt) |

**Lệch so với thiết kế trình bày ban đầu (10/12).** Thiết kế đầu giữ khung snapshot mỗi request và ba cột nguồn gốc để dùng lại. Khi người dùng chốt dọn DB ngay, khung snapshot không còn chức năng (không còn đổi chính sách lúc chạy) nên gỡ luôn, đưa mã về đúng `f127605`; DB gỡ cả **năm** cột (hai cột `risk_*` cũng thuộc đợt A, chưa từng được ghi). Phiên bản bảng rủi ro của R2 đi trong `strategyVersion` và `reasons` (đã lưu trong audit), không cần cột mới.

**Còn lại của R1:**

- [ ] Integration test TADSS (cần Docker): toàn bộ, đặc biệt IT-15.
- [ ] Smoke image R1 trên máy (`docker compose up -d --build`, một lượt đánh giá).
- [ ] Deploy (cần người dùng cho phép và báo người cùng làm trước): `pg_dump` schema `tadss` + thử khôi phục vào database tạm ⇒ CD image R1 (migration tự áp lúc khởi động) ⇒ phát lại 255 quyết định thật, so với kết quả trước (phải trùng vì đợt A tương đương Default).
- [ ] Neon dev: áp migration chỉ khi người dùng cho phép.

## 4. R2 — Strategy rủi ro và định tuyến theo phân tích (đề xuất, chờ duyệt)

### 4.1. `RiskAdjusted` (đề xuất)

- **Project** `src/TADSS.Strategies.RiskAdjusted/`, chỉ tham chiếu SDK. Lớp `RiskAdjustedDecisionStrategy : IReservationDecisionStrategy` nhận **strategy nền qua hàm khởi tạo** (kiểu `IReservationDecisionStrategy` của SDK; composition root truyền instance `DefaultDecisionStrategy`), nên không phụ thuộc project Default.
- **Bảng rủi ro** nằm trong `Tadss:Strategies:RiskAdjusted:RiskTable` (id, nhãn, `m`, ranh giới nhóm, và từng ô `n`, `k`, p̂). Sinh bằng công cụ offline trong `tools/evidence/` từ dữ liệu đăng ký trước (Phụ lục A.3). Có trong `optionsFingerprint`. `Validate()` từ chối bảng thiếu ô cha, p̂ ngoài [0, 1], tham số ánh xạ sai thứ tự, khóa lạ (fail-fast như mọi strategy).
- **Đặc trưng chỉ lấy từ request**: nhóm lịch sử (chưa có / có hoàn tất / có không đến hoặc hủy, từ `CustomerHistory`), nhóm đặt trước (0–7, 8–30, 31–90, 91–180 ngày, từ `RequestedAt` và `EarliestStart`), khách vãng lai, hạng. Ô thiếu dữ liệu kéo về ô cha (`p̂ = (k + m·p̂_cha) / (n + m)`, `m = 20`); bằng chứng cá nhân `m_c = 5` (Phụ lục A.2).
- **Công thức** (Phụ lục A.2): `r_risk = r_lo + (r_hi − r_lo)·clamp((p̂ − p_lo)/(p_hi − p_lo), 0, 1)`; `r = max(r_nền, r_risk)`, làm tròn 4 chữ số (`MaxRateDecimals`). Tham số khởi điểm từ dải phát triển: `p_lo 0,10`, `p_hi 0,40`, `r_lo 0,2`, `r_hi 0,8`.
- **Không bao giờ làm xấu đi**: nền `REJECTED` / `NEED_APPROVAL` ⇒ trả nguyên; nền `APPROVED` ⇒ chỉ nâng; đơn khác tiền tệ bảng hoặc thiếu dữ liệu ⇒ trả nguyên nền kèm mã lý do riêng. Lý do (`reasons`) ghi p̂, `n`, hệ số tin cậy, id bảng; `reasonCode` mới `RISK_ADJUSTED_DEPOSIT` khi có nâng.
- Stateless, thread-safe, không I/O; cache tắt như Default trên deploy (P6-58).

### 4.2. Định tuyến theo phân tích (đề xuất)

- Không thêm cơ chế mới: dùng `Tadss:Routing` hiện có (điều kiện `PeakHour`, `BranchIds`, `Channels`, `Tiers`, `IsGuest`, AND trong một luật, luật đầu tiên khớp thắng, `DefaultStrategy` cho phần còn lại).
- **Cách có luật**: công cụ phân tích chạy cả ba strategy trên cùng dữ liệu (dải phát triển khách sạn + replay SmashCourt), tính cho từng nhóm định tuyến được (hạng × khách vãng lai × cao / thấp điểm) các chỉ số O5, độ linh hoạt cọc và số đơn bị đổi; nhóm nào strategy nào có lợi rõ (vượt mốc định trước, đủ cỡ mẫu) thì sinh luật trỏ strategy đó, còn lại về `DefaultStrategy`. Bảng nhóm ⇒ strategy ⇒ căn cứ đi vào báo cáo. Có thể ra kết quả "mọi nhóm về Default" nếu dữ liệu không ủng hộ; đó cũng là kết quả hợp lệ.
- Ví dụ minh họa (chưa phải kết quả): thành viên STANDARD / SILVER và khách vãng lai ⇒ `RiskAdjusted`; GOLD trở lên ⇒ Default (khách thân thiết, giữ giảm cọc giờ thấp điểm); `MockAlternative` chạy shadow để đối chứng.
- Nếu phân tích cho thấy cần điều kiện chưa có (ví dụ "có lịch sử không đến"), đó là thay đổi `RoutingConditionOptions` + validator + test, bàn riêng trước khi làm.

### 4.3. Đánh giá offline và cổng (đề xuất)

| Cổng | Tiêu chí (chốt **trước** khi mở tập kiểm tra) | Trượt thì |
| :--- | :--- | :--- |
| G-A Bất biến | Trên lưới 44.400 ca + replay 215 + 255 quyết định thật: `RiskAdjusted` ≥ nền, cùng trạng thái, đơn điệu theo p̂, trong [0, 1], xác định | Không lên deploy |
| G-B Học được (O3) | Nhãn L2 trên tập kiểm tra khách sạn: BSS > 0 và cận dưới KTC 95 % > 0; không tháng nào BSS < −0,05 | Chỉ shadow, không PRIMARY |
| G-C Đánh đổi (O5) | Tỷ lệ tăng Coverage Proxy / tăng Burden Proxy > 1 với bộ tham số chọn trên dải phát triển | Chỉ shadow |
| G-D Linh hoạt | Số mức cọc khác nhau và độ lệch chuẩn tỷ lệ cọc lớn hơn Default trên cùng tập; báo theo nhóm | Báo trung thực; không tự chặn |
| G-E Hiệu năng | p95 tăng ≤ 5 ms so với Default | Tối ưu rồi đo lại |
| G-F Shadow trên deploy | Shadow ≥ 24 giờ hoặc ≥ N quyết định (chốt cùng lúc duyệt): 0 lỗi strategy, 0 đơn có cọc thấp hơn PRIMARY, phân bố chênh khớp offline | Giữ shadow, điều tra |

Tập kiểm tra khách sạn (`requestedAt ≥ 01/09/2016`) vẫn niêm phong; mở **một lần** với cấu hình đã đóng băng. Không chọn lại tham số sau khi thấy kết quả.

### 4.4. Shadow ⇒ PRIMARY (đề xuất)

1. Deploy image R1 + R2 với `Tadss:Shadow:Strategy = RiskAdjustedDecisionStrategy`, định tuyến giữ như hiện tại (Default). Quyết định thật không đổi.
2. Qua G-A…G-F ⇒ sửa `Tadss:Routing` cho các nhóm của Mục 4.2 sang `RiskAdjusted` (nạp nóng), shadow chuyển sang `MockAlternative`.
3. Kiểm sau khi bật: phát lại quyết định, E2E nhóm D, dashboard Vận hành (tỷ lệ `RISK_ADJUSTED_DEPOSIT`, độ trễ).
4. Quay về: sửa `Tadss:Routing` về Default; không build lại, không khởi động lại.

### 4.5. Kiểm thử (đề xuất; mã mới gắn vào methodology khi duyệt)

| Tầng | Ca phải có (ngoài ca thuận lợi) |
| :--- | :--- |
| Unit strategy | nền REJECTED / NEED_APPROVAL / APPROVED 0 % / 100 %; p̂ đúng ở `p_lo`, `p_hi`, dưới, trên; ô trống kéo về cha; lịch sử null, toàn 0, rất lớn, chỉ có hủy muộn, chỉ có hết hạn thanh toán; đặt trước 0 ngày, đúng ranh giới 7/8, 30/31, 90/91, 180/181 ngày, đặt sau giờ chơi; khách vãng lai không lịch sử; tiền tệ khác bảng; bảng cấu hình sai (từng lỗi `Validate()`); làm tròn đúng 4 chữ số; đơn điệu (test thuộc tính); xác định (cùng đầu vào cùng kết quả); hủy (cancellation token) |
| Unit runtime | đăng ký qua `StrategyRegistrations`, fingerprint đổi khi đổi bảng; định tuyến theo từng luật của Mục 4.2; shadow `RiskAdjusted`; strategy nền lỗi ⇒ đường lùi 100 % như hiện nay; kiến trúc (UT-14, dependency purity, `SourceTree`) |
| Integration | qua `POST /api/v2/decisions` trên Testcontainers: mỗi nhóm định tuyến ra đúng strategy; audit ghi `strategyName`, `strategyVersion`, `reasonCode` mới; idempotency cùng kết quả; shadow ghi bản SHADOW không ảnh hưởng PRIMARY |
| Tương đương / bất biến | lưới 44.400 ca, replay 215, 255 quyết định thật (G-A) |
| Mutation | Stryker phủ project mới (MT-03 hiện 73,9 %) |
| E2E nhóm D (mới, Playwright trên hệ thống thật) | khách có nhiều lần không đến đặt online ⇒ cọc cao hơn khách mới cùng giờ; khách vãng lai đặt sát giờ; thành viên GOLD giờ thấp điểm vẫn được giảm (đi Default); khách bị nâng cọc rồi thanh toán, hủy, hoàn đúng theo cọc mới; đơn đi nhánh chờ duyệt không bị strategy rủi ro đổi; TADSS tắt cờ ⇒ 100 %; lý do hiển thị cho nhân viên đọc được |

### 4.6. Lịch (đề xuất)

| Ngày | Việc |
| :--- | :--- |
| 10–11/12 | Xong R1 (integration, smoke, deploy có sao lưu); duyệt Mục 4.1–4.5 |
| 11–13/12 | Công cụ học bảng + phân tích nhóm (dải phát triển); code `RiskAdjusted` + unit + integration |
| 14/12 | Mở tập kiểm tra một lần; quyết định G-B, G-C; chốt luật định tuyến |
| 14–15/12 | Deploy shadow; E2E nhóm D; Stryker |
| 16/12 | G-F; bật PRIMARY cho nhóm đạt (nếu đạt); **đóng băng mã tối 16/12** |
| 17–19/12 | Chạy lại toàn bộ bằng chứng (E2E ban ngày; đo hiệu năng ban đêm, tắt deploy và runner trong lúc đo) |
| 20/12 | Gắn tag, đóng băng |

## 5. Rủi ro

| Rủi ro | Xử lý |
| :--- | :--- |
| Migration gỡ cột trên deploy không quay lại được dữ liệu năm cột | `pg_dump` trước, thử khôi phục; dữ liệu năm cột chỉ là nguồn gốc của đợt A, quyết định giữ nguyên (IT-15) |
| `RiskAdjusted` trượt G-B / G-C | Giữ shadow, báo cáo trung thực; hệ thống vẫn hoàn chỉnh với Default + MockAlternative |
| SmashCourt ít outcome (dữ liệu thử) ⇒ bảng học từ khách sạn không đại diện | Ghi giới hạn E1/E2 (Phụ lục A.1); luật định tuyến cho SmashCourt chỉ bật nhóm có căn cứ |
| Hết thời gian | Ưu tiên: R1 deploy ⇒ `RiskAdjusted` shadow ⇒ bằng chứng; PRIMARY là phần có thể để lại |

## Phụ lục A. Nền thống kê (chuyển từ thiết kế 6D cũ, duyệt 28–29/11)

### A.1. Hai dòng bằng chứng tách riêng

| Dòng | Dữ liệu | Chứng minh | **Không** chứng minh |
| :--- | :--- | :--- | :--- |
| **E1** Học được tín hiệu rủi ro | Hotel Booking Demand (`tools/evidence/hotel_adapter.py`, tidytuesday 2020-02-11, SHA-256 `7c2ae42a…fc06`) | Ước lượng rủi ro hiệu chuẩn tốt hơn "tỷ lệ chung" trên dữ liệu tương lai **thuộc miền khách sạn**, ổn định theo thời gian | Dự đoán tốt cho khách đặt sân; tối ưu kinh tế; nhân quả cọc ⇒ hành vi |
| **E2** Tương thích trên hệ mục tiêu | Replay 215 đơn SmashCourt + quyết định thật trên deploy | `RiskAdjusted` không hạ cọc, không đổi trạng thái; định tuyến, đường lùi, audit đúng | Khả năng dự đoán trên SmashCourt: dữ liệu thử giai đoạn Đồ án 1 (`CANCELLED` 82, `NO_SHOW` 78, `COMPLETED` 40…), sinh dưới cọc 100 % |

E2 phải đủ mạnh độc lập: TADSS có giá trị kỹ thuật kể cả khi `RiskAdjusted` chưa đủ bằng chứng để lên PRIMARY.

### A.2. Nhãn, ước lượng rủi ro, công thức cọc

- **Nhãn chính L2 = [không đến, hủy]** (nhãn `Canceled` của dataset khách sạn, không phải outcome đã xác minh là khách tự hủy). L1 = [không đến] chỉ là phân tích độ nhạy: thăm dò cho thấy L1 không học được với các trường có trong contract (A.4).
- **Chỉ quan sát đã có kết quả cuối vào mẫu số**; chống rò rỉ: chỉ dùng đơn có `requestedAt` và thời điểm outcome trước mốc cắt.
- **Ước lượng theo tầng** (Beta–Binomial, empirical Bayes): `toàn bộ → nhóm lịch sử (chưa có / có hoàn tất / có hủy hoặc không đến) → × nhóm đặt trước (0–7, 8–30, 31–90, 91–180 ngày)`; `p̂_con = (k_con + m·p̂_cha) / (n_con + m)`, `m = 20`; bằng chứng cá nhân từ `CustomerHistory` của request: `p̂_khách = (k_khách + m_c·p̂_nhóm) / (n_khách + m_c)`, `m_c = 5`. Mỗi ô lưu `n`, `k`, p̂, hệ số tin cậy `w = n / (n + m)`.
- **Công thức**: `r_risk = r_lo + (r_hi − r_lo)·clamp((p̂ − p_lo)/(p_hi − p_lo), 0, 1)`; `r = max(r_nền, r_risk)`. **C2: rủi ro chỉ đẩy cọc lên**, không giảm (giảm cọc cho khách thân thiết đã có ở Default, P6-59). Tham số chọn offline trên dải phát triển, không tự chỉnh lúc chạy.
- **Giới hạn phải ghi trong báo cáo:** mô hình dự đoán rủi ro **dưới chính sách cũ**; không tìm mức cọc tối ưu, không chứng minh nhân quả cọc ⇒ hành vi; khách bị cọc cao có thể ít bỏ hơn (vòng phản hồi) nên không học lại trên dữ liệu do chính `RiskAdjusted` sinh ra khi chưa có nhánh đối chứng. Học liên tục là hướng phát triển (Proposal Mục 9).

### A.3. Đăng ký trước tập dữ liệu (chốt 29/11, trước khi mở dữ liệu)

| Mục | Chốt |
| :--- | :--- |
| Quần thể | `deposit_type = No Deposit`, `lead_time ≤ 180` ngày, cả hai khách sạn, bỏ dòng thiếu ngày (tránh cắt cụt cuối kỳ) |
| Trục thời gian | Thời điểm đặt tái tạo `requestedAt` = ngày đến − `lead_time` |
| Khởi động | `requestedAt ∈ [01/07/2015, 01/01/2016)` |
| Chọn tham số | `requestedAt ∈ [01/01/2016, 01/09/2016)` |
| **Kiểm tra cuối** | `requestedAt ∈ [01/09/2016, 01/03/2017)`: **chạy một lần** với cấu hình đã đóng băng |
| Cửa sổ học | 180 ngày, mốc đầu mỗi tháng, outcome proxy = cuối ngày `reservation_status_date` |

Không xem phân bố, không chọn lại nhãn, không sửa ngưỡng sau khi thấy kết quả tập kiểm tra. Mọi bộ tham số không tốt hơn mốc tham chiếu cũng là kết quả hợp lệ.

**Chỉ số.** Brier, **BSS** `= 1 − BS_model / BS_baseline` (baseline = tỷ lệ chung trên phần học), ECE (10 bin), AUC; **Deposit Coverage Proxy** `= Σ_{đơn gây thiệt hại} r·P / Σ_{đơn gây thiệt hại} P`, **Good-Customer Deposit Burden Proxy** = cọc trung bình của đơn không gây thiệt hại. Ghi nguyên văn trong báo cáo: *"Đây là chỉ số mô phỏng chính sách trên outcome cố định của dữ liệu lịch sử, không phải doanh thu thu hồi, tiền phạt thực tế hay tác động kinh tế quan sát được."*

### A.4. Kết quả thăm dò (29/11, chỉ dải phát triển)

Mã thăm dò viết ngoài repo, dùng xong bỏ; dữ liệu khớp SHA-256; dòng `requestedAt ≥ 01/09/2016` bỏ ngay lúc đọc. 119.390 dòng gốc ⇒ giữ **45.968 đơn** (bỏ 45.904 thuộc tập kiểm tra trở về sau, 11.318 không phải `No Deposit`, 12.786 `lead_time > 180`, 3.414 đặt trước 01/07/2015).

| 8 tháng chọn tham số (01–08/2016) | L1 = [không đến] | L2 = [không đến, hủy] |
| :--- | :--- | :--- |
| Số đơn chấm / positive | 22.439 / 447 | 30.510 / 8.518 |
| BSS từng tháng | âm cả 8 tháng (−0,002 … −0,108) | **dương cả 8 tháng** (+0,051 … +0,118) |
| BSS gộp (KTC 95 %, bootstrap 500) | −0,020 (−0,024; −0,016) | **+0,082 (+0,077; +0,088)** |
| AUC gộp | 0,515 | 0,666 |
| ECE gộp | 0,003 (tỷ lệ nền ~2 %) | 0,061 |

**Đóng băng trước khi mở tập kiểm tra:** nhãn L2; `m = 20`, `m_c = 5`, cửa sổ 180 ngày; O3: BSS tập kiểm tra > 0 **và** cận dưới KTC 95 % > 0, không tháng nào BSS < −0,05 (ECE, AUC chỉ báo cáo); O5 (dưới C2 gánh nặng không thể giảm): **tỷ lệ tăng Coverage / tăng Burden > 1**; bộ ánh xạ `p_lo 0,10 / p_hi 0,40 / r_lo 0,2 / r_hi 0,8`, mức nền 50 % ⇒ coverage 0,50 ⇒ 0,615, burden 0,50 ⇒ 0,567, tỷ lệ **1,72** (cao nhất trong lưới thử).

Đặc trưng dùng được (có lúc đặt, có trong request): `lead_time`, ngày đến, số đêm, khách quen, số lần hủy / hoàn tất trước. Loại: cột là nhãn hoặc có thể chứa thông tin sau lúc đặt (`booking_changes`, `assigned_room_type`, `days_in_waiting_list`…); giá (`adr`) không chắc có lúc đặt ⇒ chỉ số proxy không trọng số giá. Không có trong dataset: giờ trong ngày, lấp đầy, hàng chờ, hạng (luôn STANDARD).

Hệ quả cho SmashCourt: hủy được hoàn tiền theo chính sách nên "hủy" không đồng nghĩa thiệt hại; nhãn khi chạy thật trên SmashCourt là quyết định nghiệp vụ riêng, chốt cùng Mục 4.1.
