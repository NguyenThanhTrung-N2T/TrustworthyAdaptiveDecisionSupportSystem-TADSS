# Epic 6D — Đợt C: gỡ bộ máy chính sách, strategy rủi ro C# chọn theo phân tích

| | |
| :--- | :--- |
| **Trạng thái** | Mở 10/12/2026 (P6-79). **Plan cuối chốt 11/12; người dùng review xong từng task T01–T28 tối 11/12 (phát hiện khi review ở Mục 11.3), duyệt bản cuối, bắt đầu làm tối 11/12** (P6-80…P6-84 trong [PHASE6_DESIGN_SPEC.md](PHASE6_DESIGN_SPEC.md)), sau vòng đánh giá sáu vai (kiến trúc, trưởng nhóm kỹ thuật, kiểm thử, dữ liệu, vận hành, hội đồng) và bốn lựa chọn của người dùng. **R1 đã commit** (TADSS `ec57650` trên nhánh, BE `65b98bc` trên `develop`; chưa push, chưa deploy). R2 làm theo danh sách task ở Mục 7 |
| **Thay cho** | Ba plan 6D trước (thiết kế DSL, đợt A, đa tenant), đã xóa 10/12; hai bản đầu tra lại qua git (`c094e01`). Nền thống kê còn dùng ở **Phụ lục A** |
| **Nhánh** | TADSS `feat/phase-6d-risk-strategy` (từ `develop` `c094e01`); BE `develop` (compose deploy); FE `develop` (chỉ bộ E2E) |
| **Lịch** | **Hoàn tất toàn bộ (mã, bằng chứng, tag) trong ngày 20/12**; sau đó chỉ viết báo cáo (21–26/12). Đóng băng mã **22:00 18/12** · chạy lại toàn bộ bằng chứng từ đêm 18/12 tới 20/12 · tag tối 20/12 (P6-87). **Từ 22:00 18/12 tới khi tag không push `develop` / `master`** của TADSS và BE (CI deploy lại cả với commit chỉ sửa tài liệu) |

## 1. Quyết định

### 1.1. Chốt 10/12 (P6-79)

| # | Quyết định | Lời người dùng / lý do |
| :---: | :--- | :--- |
| 1 | Bỏ hẳn đa tenant | "về multi tenant thì tôi nghĩ sẽ không kịp"; Proposal xếp đa nền tảng vào Mục 9 hướng phát triển |
| 2 | R1: gỡ hẳn bộ máy chính sách dạng dữ liệu và dọn DB ngay bằng migration | "policy rồi strategy bị lẫn lộn so với ban đầu ... cần phải clean và refactor lại"; "clean luôn đi, chạy giờ luôn" |
| 3 | R2: strategy C# `RiskAdjusted`, chỉ phụ thuộc SDK, bảng rủi ro học offline rồi đóng băng | Proposal Mục 1: "tăng cọc với khách hay bùng lịch"; học liên tục là hướng phát triển (Mục 9) |
| 4 | Không bỏ strategy nào: Default, MockAlternative, RiskAdjusted cùng tồn tại | "không có bỏ chiến lược nào hết" |
| 5 | Mỗi request tự chuyển tới strategy hợp lý theo luật định tuyến có căn cứ, không gán cứng | "tự forward tới chiến lược hợp lý ... không có hardcode routing"; Proposal Mục 2 |
| 6 | Shadow trước, PRIMARY sau khi qua cổng chốt trước | Không đưa strategy chưa đo vào quyết định thật |
| 7 | So trước / sau: cọc linh hoạt hơn, quyết định tốt hơn; bản deploy cuối là bản tốt nhất | "bản deploy ra cuối cùng phải là bản tốt nhất" |
| 8 | Nhiều ca kiểm thử từ unit tới E2E, gồm ca đặc biệt | "đâu thể nào mà trả kết quả như bình thường ở các happy case được" |

### 1.2. Chốt 11/12 (P6-80…P6-84)

| Mã | Quyết định | Nguồn |
| :--- | :--- | :--- |
| **P6-80** | **Thiệt hại do khách** (D1): `RiskAdjusted` chỉ nâng cọc khi khách có bằng chứng thiệt hại của chính mình. Mỗi bảng rủi ro tự khai báo bộ đếm thiệt hại: bảng SmashCourt `NoShow` + `LateCancelled`, bảng khách sạn `Cancelled` (nhãn L2 của dataset). Hủy đúng hạn được hoàn đủ và hết hạn thanh toán **không** tính (Default đã từ chối khách hết hạn thanh toán từ 5 lần). Khách sạch ⇒ trả nguyên quyết định và mã lý do của Default | Người dùng chọn "Không đến + hủy muộn" |
| **P6-81** | **Điều kiện định tuyến `HasAdverseHistory`** trong `RoutingConditionOptions`; bộ đếm lấy từ `Tadss:Routing:AdverseHistoryCounters` (mặc định `NoShow`, `LateCancelled`). Có validator (khóa lạ, bộ đếm lạ ⇒ không khởi động), có trong `Signature` của bảng định tuyến. Contract không đổi | Người dùng chọn "Thêm điều kiện mới" |
| **P6-82** | **PRIMARY bắt buộc**, cổng chia hai loại (Mục 4): cổng an toàn phải đạt (sửa mã rồi chạy lại được); cổng hiệu quả chạy một lần, chỉ chặn PRIMARY khi có **bằng chứng gây hại**. Luật áp cho mọi hạng thành viên là **quyết định nghiệp vụ**, ghi rõ không phải kết quả phân tích | Người dùng chọn "Bắt buộc PRIMARY" |
| **P6-83** | **Deploy R1 hai bước** (Mục 9): mã R1 chạy trên schema cũ với tự migrate tắt, rồi mới áp migration gỡ sau `pg_dump` và thử khôi phục | Người dùng chọn "Hai bước" |
| **P6-84** | **Thiết kế kỹ thuật `RiskAdjusted`** (Mục 3), gồm bốn lỗi chặn do review sáu vai phát hiện: B1 cache trả nhầm (hash request bỏ `requestedAt`) ⇒ không cache; B2 `strategyVersion` chỉ nhận `x.y.z`, cột dài 20 ⇒ id + SHA-256 bảng đi trong `reasons`; B3 cấu hình dạng danh sách có thể nuốt phần tử sai ⇒ lưới ô cố định, kiểm khóa chặt, bảng đóng băng trong `appsettings.json` của image; B4 quay về image đợt A sau migration hỏng âm thầm ⇒ deploy hai bước (P6-83). Cùng các điểm D2…D5 của review 10/12 (Mục 11.2) | Review sáu vai 11/12 |
| **P6-85** | **Hồ sơ rủi ro của khách thay cho "có / không có thiệt hại"** (Mục 3.2): bốn tín hiệu (1) tần suất thiệt hại trên tổng đơn đã kết thúc, (2) mức nặng theo loại, hủy muộn **nặng bằng** không đến (hệ số 1, cùng quy ước nhãn L2 của dữ liệu khách sạn), (3) độ dày lịch sử (ít đơn thì kéo về mức chung), (5) "còn bao nhiêu lần nữa" ghi vào `reasons` (tới ngưỡng chờ duyệt, tới ngưỡng từ chối, số lần đến chơi đầy đủ thêm để cọc về mức nền). Thời điểm lần đến chơi gần nhất (`lastCompletedAt`) chỉ ghi vào `reasons`, không vào công thức: không biết thứ tự với lần thiệt hại, không có dữ liệu để học. **Thời điểm xảy ra thiệt hại không có trong contract v2.0.0** (đã đóng băng, chặn trường lạ) ⇒ làm bằng contract v3 (P6-86), không để hướng phát triển | Người dùng 11/12: "đánh giá rộng lên"; chọn tín hiệu 1, 2, 3, 5 và hệ số 1 |
| **P6-86** | **Contract v3.0.0: lịch sử khách có ngày** (Mục 3.4). Thêm `history.events`: tối đa 20 sự kiện gần nhất (loại + thời điểm) đã kết thúc trước `requestedAt`; route `/api/v3/decisions` (cả năm endpoint), `schemas/v3/`, baseline public API v3; **v2.0.0 giữ nguyên, chạy song song**. BE tính sự kiện từ booking và chuyển sang v3. `RiskAdjusted` dùng thời gian: thiệt hại và đơn đã kết thúc nhẹ dần theo tuổi (nửa đời `HalfLifeDays`, tham số nghiệp vụ, không học được vì dữ liệu khách sạn không có ngày; báo cáo kèm bảng thử nhiều giá trị); request v2 (không có sự kiện) tính như không suy giảm | Người dùng 11/12: "làm thêm á nha chứ không phải nói rồi để hướng phát triển rồi không làm"; chọn "v3 gửi danh sách sự kiện có ngày" |
| **P6-87** | **Lịch cuối: hoàn tất toàn bộ trong ngày 20/12**, sau đó chỉ viết báo cáo. Đóng băng mã 22:00 18/12; chạy lại bằng chứng từ đêm 18/12 tới 20/12; tag tối 20/12. Không cắt mục bắt buộc nào; cột so sánh thứ ba trong evaluator thay bằng báo cáo offline PT-05…07 (cùng bằng chứng) | Người dùng 11/12: chọn "Lùi đóng băng + cắt mục phụ", sau đó chốt "ngày cuối cùng để hoàn tất toàn bộ sẽ là ngày 20, thời gian còn lại là để làm báo cáo" |
| **P6-88** | **Khách thấy giải thích mức cọc + theo dõi song song trên Grafana** (Mục 3.6, 3.7). Phản hồi v3 có khối `riskAssessment` (mức nền, p̂, số thiệt hại, số đơn đã kết thúc, lần thiệt hại gần nhất, số lần đến chơi thêm để về mức nền); BE tự soạn câu tiếng Việt từ số liệu, lưu `bookings.deposit_explanation`, trả trong `BookingDto`; FE hiện ở trang kết quả đặt sân / thanh toán và chi tiết đơn. TADSS thêm metric mức cọc, so sánh PRIMARY / SHADOW, nhãn `reason_code`; dashboard "Vận hành" (Grafana Cloud) thêm hàng "Chiến lược cọc" và cảnh báo khi có đơn cọc thấp hơn Default hoặc đổi trạng thái | Người dùng 11/12: chọn hướng B ("cũng hợp lý chỗ B") và "trên grafana nên có chỗ nào đó để theo dõi song song luôn"; "thấy chỗ này tốt rồi có thể đưa vào" |
| **P6-95** | **Cả ba strategy chạy trên deploy; luật định tuyến rút từ bảng so sánh ba strategy** (UT-21; `Tadss:Shadow:AdditionalStrategies`; cảnh báo bỏ qua shadow MockAlternative). Chi tiết ở spec Mục 4 | Người dùng 16/12: "phải là chạy cả 3 chiến lược sau đó chọn ra cái phù hợp để áp dụng" |

## 2. Kết quả cuối (trước 20/12; mỗi dòng kiểm được)

**Kiến trúc TADSS**

1. Một cơ chế chọn chính sách: strategy C# đăng ký qua DI, chọn bằng `Tadss:Routing`. Không còn `TADSS.Policy`, `policies/`, `Tadss:Policies`, `policy_sets`, năm cột nguồn gốc; schema `tadss` trên deploy trùng schema trước đợt A (IT-15; `__EFMigrationsHistory` có `RemovePolicyEngineSchema`).
2. Ba strategy trong registry:
   - `DefaultDecisionStrategy` 2.2.0: cọc theo hạng, lịch sử, giá trị đơn, giảm cọc giờ thấp điểm (P6-59); là **mức nền** của `RiskAdjusted`.
   - `MockAlternativeDecisionStrategy` 2.0.0: cọc theo khung giờ; đối chứng offline và chạy shadow trên deploy (P6-95). **Không bao giờ PRIMARY** (bỏ qua lịch sử khách nên mất `REJECTED` / `NEED_APPROVAL`; G-A chặn).
   - `RiskAdjustedDecisionStrategy` 1.0.0: nâng cọc theo rủi ro ước lượng cho khách có thiệt hại; không bao giờ thấp hơn nền, không đổi `REJECTED` / `NEED_APPROVAL`.
3. Deploy: `RiskAdjusted` **PRIMARY** cho khách `HasAdverseHistory`, Default cho khách còn lại; **cả ba strategy chạy trên mọi đơn** (một chính, hai shadow qua `Tadss:Shadow:AdditionalStrategies`, P6-95) để có cặp so sánh cho mọi nhóm; luật định tuyến rút từ bảng so sánh ba strategy (`perf/evidence/6D-C-20261216/`). Bảng căn cứ cho từng luật nằm trong báo cáo, kể cả chiều không đủ dữ liệu để phân tích.
4. Contract v3.0.0 (lịch sử có ngày, P6-86) **thay hẳn** v2.0.0 (P6-89, sửa ý cũ "v2 không đổi và vẫn chạy song song"): route `/api/v3`, `schemas/v3/`, `openapi-v3.yaml`, baseline public API v3; `/api/v2` trả 404; request dạng v2 cũ vẫn hợp lệ trên v3 (CT-05); BE gọi v3.

**Chất lượng quyết định (so trước / sau trên cùng dữ liệu)**

5. Trên 255 quyết định thật phát lại: 0 đơn bị hạ cọc, 0 đơn đổi `REJECTED` / `NEED_APPROVAL`; danh sách từng đơn bị nâng kèm lý do.
6. Trên tập kiểm tra khách sạn (chưa dùng để chọn mô hình): AUC, Δr, NB kèm KTC 95 %, kết luận đúng luật đã đăng ký trước (Mục 4.2).
7. "Linh hoạt hơn" đo được: tỷ lệ đơn có cọc khác Default, số mức cọc khác nhau, entropy, độ đơn điệu theo p̂ (Spearman).
8. Hiệu năng: p95 đường quyết định tăng ≤ 5 ms so với Default (SP-11, cùng máy, cùng tải).

**Bằng chứng (đêm 18/12 – 20/12, trên image cuối)**

9. Unit, integration, MT-02 ≥ 70 % (có project mới), lượt đánh giá đầy đủ (Evidence Pack mới), k6, FI, E2E nhóm A, B, C, D cũ và **nhóm R mới**, SC1–SC8; `perf/results/BAO_CAO_MOI_NHAT.html` cập nhật bằng `python perf/board.py update`.

## 3. Thiết kế R2 (P6-84)

### 3.1. `RiskAdjustedDecisionStrategy`

- Project `src/TADSS.Strategies.RiskAdjusted/`, chỉ tham chiếu SDK, 0 NuGet, `StrategyVersion = "1.0.0"`.
- **Strategy nền cố định là Default**, nhận qua hàm khởi tạo (kiểu `IReservationDecisionStrategy` của SDK). `StrategyRegistrations.CreateRiskAdjusted` tự gọi `CreateDefault` để có **bản Default riêng** (không bọc decorator tiêm lỗi; decorator bọc chính `RiskAdjusted` khi bật). Không cho cấu hình strategy nền: lấy từ registry sẽ tạo vòng phụ thuộc.
- Thứ tự xử lý:
  1. Gọi nền. Nền `REJECTED` / `NEED_APPROVAL` ⇒ trả nguyên.
  2. Khách vãng lai, không có lịch sử, hoặc tổng bộ đếm thiệt hại của bảng = 0 ⇒ trả nguyên nền (cả mã lý do).
  3. Tiền tệ đơn khác tiền tệ bảng ⇒ trả nguyên nền, `reasons` ghi lý do bỏ qua.
  4. Còn lại: tính p̂ (Mục 3.2), `r = max(r_nền, r_risk)` làm tròn 4 chữ số (`MaxRateDecimals`), tiền cọc tính lại theo `r`. **"Đã nâng"** khi `r` sau làm tròn > `r_nền`: `reasonCode = RISK_ADJUSTED_DEPOSIT` (hằng đặt trong project strategy, không thêm vào `ReasonCodes` của SDK vì lớp này thuộc baseline đóng băng). Không nâng ⇒ giữ mã lý do của nền.
- `reasons` luôn ghi: id bảng + SHA-256 nội dung bảng, p̂, `n`, `k` của khách, mức nền, mức mới, và các dòng "còn bao nhiêu lần nữa" của hồ sơ rủi ro (Mục 3.2). Ngưỡng của Default (`NoShowReviewThreshold`, `PaymentExpiryRejectThreshold`) do `CreateRiskAdjusted` đọc từ cùng section `Tadss:Strategies:Default` và truyền vào, nên hai strategy không lệch ngưỡng.
- **Không cache**: options không có `CacheTtlMinutes`, strategy báo TTL 0; test khóa điều này (B1: `RequestHasher` bỏ `requestedAt`, mà `RiskAdjusted` dùng nó qua nền).
- `optionsFingerprint` = tham số ánh xạ + mọi ô + tiền tệ + `ActiveTable` + `Base=<fingerprint của Default>`.
- Stateless, thread-safe, không I/O. Nền ném lỗi ⇒ lỗi lan ra pipeline ⇒ đường lùi cọc 100 % như mọi strategy.

### 3.2. Bảng rủi ro, bộ đếm theo miền, công thức

- Cấu hình `Tadss:Strategies:RiskAdjusted`: `ActiveTable` (một chuỗi), tham số ánh xạ `PLo`, `PHi`, `RLo`, `RHi`, `M`, `MCustomer`, và `Tables:{Id}` gồm `Currency`, `LossCounters`, `ExposureCounters`, ô gốc và các ô đặt trước (`n`, `k`). **Mọi bảng đóng băng trong `appsettings.json` của image** (ghim theo digest); deploy chỉ chọn bằng `ActiveTable`.
- **Lưới ô cố định**: ô gốc + bốn ô đặt trước (0–7, 8–30, 31–90, 91–180 ngày). Bảng SmashCourt chỉ dùng ô gốc (đặt sân tính bằng giờ, không có chiều đặt trước), các ô đặt trước để `n = 0` (kéo về gốc). `Validate()` từ chối: thiếu ô, ô lạ, `k > n`, số âm, `LossCounters` rỗng hoặc lạ, `PLo ≥ PHi`, `RLo > RHi`, `RHi > 1`, `ActiveTable` không có trong `Tables`.
- **Bộ đếm theo miền** (`n` và `k` của khách lấy từ `CustomerHistory` của request):

  | Bảng | `k` (thiệt hại) | `n` (đơn đã kết thúc của khách) |
  | :--- | :--- | :--- |
  | `smashcourt-v1` | `NoShow + LateCancelled` | `Completed + NoShow + Cancelled + LateCancelled` (hết hạn thanh toán không tính: đơn chưa bao giờ thành) |
  | `hotel-v1` | `Cancelled` | `Completed + Cancelled` (`hotel_adapter`: `completedCount = previous_bookings_not_canceled`) |

- **Công thức** (Phụ lục A.2, sửa theo review dữ liệu): prior của khách là p̂ của **ô đặt trước** (không phải ô theo nhóm lịch sử, tránh đếm lịch sử hai lần): `p̂_ô = (k_ô + M·p̂_gốc) / (n_ô + M)`; `p̂_khách = (k + MCustomer·p̂_ô) / (n + MCustomer)`; `r_risk = RLo + (RHi − RLo)·clamp((p̂_khách − PLo)/(PHi − PLo), 0, 1)`.
- **Hồ sơ rủi ro của khách (P6-85).** Contract v2.0.0 chỉ cho số đếm và `lastCompletedAt`, không cho biết thiệt hại xảy ra khi nào. Trong giới hạn đó:

  | Tín hiệu | Tính từ | Dùng thế nào |
  | :--- | :--- | :--- |
  | 1. Tần suất thiệt hại | `k / n` | Lõi của `p̂_khách` (công thức dưới) |
  | 2. Mức nặng theo loại | Không đến và hủy muộn cùng hệ số 1 | `k` là tổng bộ đếm thiệt hại không trọng số; giữ trường hệ số ngoài mã (không có tham số) cho tới khi có dữ liệu tách được hai loại |
  | 3. Độ dày lịch sử | `n` | `MCustomer` kéo khách ít đơn về prior của ô; khách nhiều đơn được tin theo lịch sử riêng |
  | 4. Thời gian (contract v3, P6-86) | `history.events` (loại + thời điểm) | Mỗi sự kiện **thiệt hại** có trọng số `0,5^(tuổi / HalfLifeDays)`; `k` là tổng trọng số nên lần thiệt hại cũ nhẹ dần; **`n` giữ nguyên số đếm, không suy giảm** (sửa 11/12, Mục 11.3: suy giảm cả `n` làm lịch sử cũ thành "không rõ", p̂ bị kéo về prior 0,28 > `PLo` ⇒ một lần lỡ không bao giờ về mức thường và khách quen lâu không chơi bị nâng). Thiệt hại ngoài danh sách 20 lấy trọng số của sự kiện cũ nhất. Tính chất: tuổi → ∞ thì `k` → 0, p̂ → `MCustomer·p̂_ô/(n + MCustomer)` < p̂_ô, mức cọc về nền. `reasons`: "lần không đến gần nhất cách đây N ngày", "từ lần thiệt hại gần nhất đã đến chơi đầy đủ M lần". Request v2 hoặc không có sự kiện ⇒ trọng số 1 (như không suy giảm) |
  | 5. Còn bao nhiêu lần nữa | Số đếm + ngưỡng Default + công thức | Ghi vào `reasons`: "còn X lần không đến nữa sẽ phải chờ duyệt" (`NoShowReviewThreshold − noShow`), "còn Y lần giữ chỗ không thanh toán nữa sẽ bị từ chối" (`max(PaymentExpiryRejectThreshold, completed + 1) − paymentExpired`: Default chỉ từ chối khi số lần hết hạn ≥ ngưỡng **và** nhiều hơn số lần chơi đủ; với khách `completed < ngưỡng` thì bằng `ngưỡng − paymentExpired`), "đến chơi đầy đủ thêm Z lần nữa thì cọc về mức thường" (Z nhỏ nhất để `r` sau làm tròn ≤ `r_nền`, tính bằng vòng lặp đúng công thức và làm tròn, chặn ở 50: "hơn 50 lần") |

  `reasons` đọc được qua audit và `GET /api/v3/decisions/{id}`; FE hiện chỉ hiện lý do của đơn chờ duyệt, không đổi FE trong đợt này.
- **Bảng SmashCourt (D2)**: ô gốc mượn `n`, `k` của dải phát triển khách sạn (p̂ ≈ 0,28), ghi trong báo cáo là "prior chủ quan hiệu chỉnh từ miền khác"; bảng độ nhạy ở p̂_gốc ∈ {0,10; 0,28; 0,50}.
- **Ví dụ tính tay** (tham số khởi điểm `PLo 0,10 / PHi 0,40 / RLo 0,2 / RHi 0,8`, `MCustomer 5`, đang là tham số của `appsettings.json`; p̂_ô giờ cao điểm của bảng thật `smashcourt-v1` = 0,2792; số kiểm chuẩn nằm ở `tests/TADSS.UnitTests/TestData/RiskAdjustedVectors.json`, sinh bằng `tools/evidence/risk_vectors.py`, bảng dưới chỉ chép lại; tham số thật chọn lại ở T11 thì sinh lại file vector rồi chép lại):

  | Khách | `n`, `k` | p̂_khách | `r_risk` | Nền | Kết quả |
  | :--- | :--- | :--- | :--- | :--- | :--- |
  | 1 lần không đến | 1, 1 | (1 + 1,396)/6 = 0,3993 | 0,7986 | 0,50 | **0,7986** |
  | 1 lần không đến, 10 lần hoàn tất | 11, 1 | 2,396/16 = 0,1497 | 0,2995 | 0,50 | 0,50 (không đổi) |
  | 1 lần hủy muộn, 3 lần hoàn tất | 4, 1 | 2,396/9 = 0,2662 | 0,5324 | 0,50 | **0,5324** |
  | 2 lần không đến | — | — | — | `NEED_APPROVAL` | `NEED_APPROVAL` (nền) |

### 3.3. Định tuyến `HasAdverseHistory` (P6-81)

- `RoutingConditionOptions.HasAdverseHistory` (`bool?`); `StrategyRoutingOptions.AdverseHistoryCounters` (danh sách trong `NoShow`, `LateCancelled`, `Cancelled`, `PaymentExpired`; mặc định `NoShow`, `LateCancelled`). Khớp khi tổng các bộ đếm > 0; khách vãng lai / không có lịch sử là `false`.
- Sửa `RoutingTable` (điều kiện + `Signature`), `StrategyRoutingOptionsValidator`, `CONFIGURATION_REFERENCE` (DOC-4). PT đặt bộ đếm `Cancelled` bằng biến môi trường (không sửa `src/`, đúng O-13).
- **Phải khớp bộ đếm của bảng**: định tuyến đếm `NoShow + LateCancelled` thì bảng SmashCourt cũng vậy. Application không biết options của strategy, nên điều này kiểm bằng test cấu hình (G-A chạy trên đúng `appsettings.json` + compose deploy). Lệch thì không qua G-A. Sau review cuối (16/12): test `RiskRoutingConsistencyTests` (UT-20) đọc `appsettings.json` và biến môi trường `tadss` của `SmashCourt-BE/deploy/docker-compose.yml` (khi repo BE nằm cạnh), kiểm cả bộ đếm lẫn "MockAlternative không là đích"; composition root còn kiểm bộ đếm lúc khởi động (`RiskRoutingConsistency`): có luật tới RiskAdjusted mà lệch thì không khởi động.

### 3.4. Contract v3.0.0 (P6-86)

- **Wire:** v3 = v2 + `history.events` (tùy chọn, mảng tối đa 20 phần tử, mới nhất trước): `{ "type": "COMPLETED" | "NO_SHOW" | "LATE_CANCELLED" | "CANCELLED" | "PAYMENT_EXPIRED", "occurredAt": dateTime có offset }`. Ràng buộc (kiểm ở mapping, lỗi ⇒ 400): đúng thứ tự giảm dần, `occurredAt < requestedAt`, số sự kiện mỗi loại ≤ bộ đếm cùng loại. Thời điểm theo cùng quy tắc với bộ đếm của BE (`CustomerHistoryCalculator`): giờ kết thúc chơi cho `COMPLETED` / `NO_SHOW`, `cancelled_at` cho ba loại hủy. Các trường khác và phản hồi giống v2.
- **TADSS (sửa 11/12, P6-89: v3 thay hẳn v2):** v3 là contract duy nhất. DTO, controller sửa tại chỗ (không có kiểu, thư mục, tên hàm mang `V3`), route `api/v3/...` cho cả năm endpoint; `/api/v2/...` rơi vào bộ bắt route lạ ⇒ 404 problem+json; một tài liệu Swagger, `openapi-v3.yaml` sinh từ mã; `schemas/v3/` thay `schemas/v2/`; `baseline_public_api.txt` sinh lại cho v3.0.0 (phiên bản lớn mới, đúng INTEGRATION_SPEC Mục 6); `NoLegacyV2Tests` chặn v2 quay lại như cách đã gỡ v1 (v2 tra lại qua git, commit `8e14c41`). Domain `Reservation` thêm danh sách sự kiện (rỗng khi request không có `events`); `request_hash` gồm sự kiện, `events: []` và không có `events` cùng hash. Request đúng dạng v2 cũ (không có `events`) vẫn hợp lệ trên `/api/v3` và cho cùng quyết định: đây là lập luận tương thích trong báo cáo.
- **BE:** `CustomerHistoryCalculator` trả thêm sự kiện; DTO `Integrations/Tadss` v3; `TadssClient` gọi `api/v3/decisions`; bản sao schema v3 trong test; script export dữ liệu đánh giá (`export_smashcourt_bookings.sql` + `verify-export.sh`) và `replay.py` xuất / gửi sự kiện.
- **Thứ tự deploy (sửa 11/12, P6-89):** TADSS chỉ có v3 nên BE và TADSS lên **cùng một đợt** ở T17, cờ tắt trong lúc đổi: `tadss-flag.sh off` ⇒ push BE v3 ⇒ gộp TADSS vào `develop` (CI tự deploy) ⇒ kiểm ⇒ `on`. Không gộp TADSS v3 vào `develop` trước khi BE v3 sẵn sàng (CI deploy ngay khi gộp; BE cũ gọi `/api/v2` sẽ nhận 404 ⇒ mọi đơn cọc 100 %). Quay về phải quay **cả hai** (`deploy.sh tadss sha-8e14c41` + `deploy.sh be sha-0981660`). Công cụ đánh giá (evaluator, `replay.py`, PT, k6, Schemathesis, Evidence Pack, `perf/`) chuyển sang `/api/v3` ở T29; quyết định cũ lưu dạng v2 phát lại được nguyên văn qua v3.
- **Đánh giá:** dữ liệu khách sạn không có ngày của lần hủy trước ⇒ G-B/C/D (T12) chạy như không suy giảm; ảnh hưởng của thời gian chỉ thể hiện trên replay SmashCourt, E2E và bảng độ nhạy `HalfLifeDays` ∈ {90, 180, 365, ∞}.

### 3.5. Cấu hình deploy theo giai đoạn

| Giai đoạn | `Tadss:Routing` | `Tadss:Shadow` | Quyết định thật |
| :--- | :--- | :--- | :--- |
| Hiện tại (R1 bước 1, 2) | Default | tắt | Default |
| Shadow (T17) | Default | `RiskAdjusted`, `SampleRate 1` | Default |
| PRIMARY (T20) | mặc định Default; luật 1 `HasAdverseHistory = true` ⇒ `RiskAdjusted` | `Default` (shadow tự bỏ qua đơn có strategy chính trùng, nên chỉ nhóm bị nâng có cặp) | Như cột định tuyến |

Đổi giai đoạn = sửa biến môi trường trong `SmashCourt-BE/deploy/docker-compose.yml`, push BE, trên máy deploy `tadss-flag.sh off` ⇒ `cd.sh tadss <sha>` ⇒ kiểm ⇒ `tadss-flag.sh on` (D3, OPS-13). Sự cố khẩn: `tadss-flag.sh off` (cọc 100 %).

### 3.6. Giải thích mức cọc cho khách (P6-88)

- **TADSS (gộp T24):** phản hồi v3 thêm `riskAssessment` (có thể null): `baseDepositRate`, `riskScore`, `adverseCount`, `settledCount`, `lastAdverseAt`, `completionsToBaseRate` (null nếu hơn 50). Chỉ `RiskAdjusted` điền khi có nâng cọc; strategy khác và phản hồi v2 không có.
- **BE (T27):** khi quyết định có `riskAssessment` (đơn bị nâng), BE tự soạn câu tiếng Việt từ số liệu (không chép chuỗi `reasons`), ví dụ: "Cọc 80 % (mức thường 50 %) vì bạn có 1 lần không đến hoặc hủy sát giờ, gần nhất ngày 03/11/2026. Đến chơi đầy đủ thêm 4 lần nữa thì cọc về mức thường." Câu lưu cố định lúc đặt nên ghi **ngày** (giờ Việt Nam), không ghi "cách đây N ngày" (xem lại sau vài tuần sẽ sai). Lưu cột mới `bookings.deposit_explanation` (text, cho phép null) cùng transaction ghi quyết định; trả trong `BookingDto` cho khách và nhân viên. Script `docs/database/phase6_6d_deposit_explanation.sql` (người dùng áp lên Neon và deploy **trước** khi deploy BE), dump lại `schema_smashcourt.sql` và chép bản sao test.
- **FE (T27):** hiện câu ở trang kết quả đặt sân (`BookingResultPage`), chi tiết đơn của khách (`customer/.../BookingDetailModal`), chi tiết đơn của nhân viên / quản lý (`shared/.../BookingDetailDrawer`, `court/staff/.../BookingDetailModal`); không có thì không hiện gì.
- **E2E:** nhóm R2, R3, R7 kiểm câu hiện đúng số.

### 3.7. Theo dõi song song trên Grafana (P6-88)

- **Metric mới trong TADSS (T28)**, khai báo ở `TadssMetricNames` / `TadssMetrics`, nhãn có giới hạn; strategy không gọi metric:
  - `tadss.decisions` thêm nhãn `reason_code` (tập mã hữu hạn của các strategy và runtime);
  - `tadss.decision.deposit_rate` histogram 0–1, nhãn `strategy`, `role` (PRIMARY / SHADOW), `execution_type` (AUTOMATED / FALLBACK / CACHE_HIT, cùng nghĩa với `tadss.decisions` để dashboard loại được fallback cọc 100 %) (T28: vai tách thành nhãn `role` thay vì dùng lại `execution_type`);
  - `tadss.shadow.comparisons` counter, nhãn `primary_strategy`, `shadow_strategy`, `result` = `higher` / `equal` / `lower` / `status_changed` / `not_comparable` (so SHADOW với PRIMARY của cùng request, tính ở `ShadowExecutor`; `ShadowWorkItem` hiện chỉ mang request ⇒ thêm trạng thái và mức cọc của PRIMARY vào work item; PRIMARY là fallback (cọc 100 % do sự cố) ⇒ `not_comparable`, nếu không thì mỗi lần TADSS chậm sẽ ra `lower` / `status_changed` giả);
  - `tadss.shadow.deposit_rate_delta` histogram (SHADOW − PRIMARY).
- **Dashboard "Vận hành" (Grafana Cloud, nguồn `SmashCourt-BE/deploy/grafana/dashboards.py`)**: hàng "Chiến lược cọc" sáu ô (tỷ lệ đơn theo strategy; số đơn bị nâng cọc / giờ; phân bố mức cọc theo strategy; so song song cao hơn / bằng / thấp hơn / đổi trạng thái; chênh mức cọc trung bình; shadow bị bỏ / lỗi); thêm tên metric vào `KNOWN_METRICS`; `grafana_cloud.py check` (CI) rồi `push`.
- **Cảnh báo "strategy khác cọc thấp hơn Default"** (G-A kiểm liên tục trên deploy). Chiều của `result` đảo theo giai đoạn: shadow (chính Default, shadow `RiskAdjusted`) vi phạm là `lower`; PRIMARY (chính `RiskAdjusted`, shadow Default) vi phạm là `higher`, còn `lower` lúc đó là **bình thường** (Default thấp hơn mức đã nâng). Biểu thức: `{primary_strategy="Default", result="lower"}` hoặc `{shadow_strategy="Default", result="higher"}` hoặc `result="status_changed"` tăng ⇒ báo ngay; `not_comparable` không tính; shadow fallback cũng là `not_comparable` (nếu không, ở PRIMARY shadow Default lỗi sẽ ra `higher` giả). T28: counter của một bộ nhãn chỉ xuất hiện ở lần tăng đầu nên `increase` không thấy lần đó ⇒ biểu thức cộng thêm số chuỗi mới trong cửa sổ (`unless … offset`); một hàm `tadss_comparison_violations` ở `SmashCourt-BE/deploy/grafana/dashboards.py` dùng chung cho luật `smashcourt-tadss-shadow-lower` (15 phút) và ô dashboard (1 giờ). Ô "so song song" trên dashboard cũng hiện theo vai "strategy khác so với Default" (nâng / bằng / thấp hơn / đổi trạng thái) thay vì shadow − chính, để người xem không phải nhớ giai đoạn.
- **Dashboard local "TADSS Runtime"** (`docker/grafana/dashboards/tadss-runtime.json`) thêm cùng các ô; `DashboardMetricReferenceTests` (OB-1) xanh.

## 4. Cổng (P6-82)

### 4.1. Cổng an toàn: bắt buộc đạt trước PRIMARY, sửa mã rồi chạy lại được

| Cổng | Tiêu chí |
| :--- | :--- |
| **G-A** Bất biến | Trên lưới đầu vào của unit test, replay 215 đơn và 255 quyết định thật, **với cấu hình định tuyến cuối**: 0 đơn cọc thấp hơn Default, 0 đơn đổi `REJECTED` / `NEED_APPROVAL`, đơn điệu theo bộ đếm, trong [0, 1], xác định; MockAlternative không là đích của luật nào; bộ đếm định tuyến khớp bộ đếm của bảng |
| **G-E** Hiệu năng | p95 tăng ≤ 5 ms so với Default (SP-11: LT-01 A/B trực tiếp trên stack perf, cùng máy) |
| **G-F** Shadow trên deploy | ≥ 300 quyết định (phát lại 255 + E2E + đơn thật): bản SHADOW trùng **100 %** với tính lại offline từ cùng request; 0 lỗi strategy; 0 bản bị bỏ (`dropped`); ghép cặp PRIMARY / SHADOW ≥ 99 % (PT-04); số đơn bị nâng > 0 và đúng dự báo offline |

### 4.2. Cổng hiệu quả: chạy một lần trên tập kiểm tra khách sạn

| Cổng | Chỉ số (trên **nhóm được định tuyến sang `RiskAdjusted`**, tức thành viên có `Cancelled > 0`: khách vãng lai không bao giờ vào `RiskAdjusted`; toàn bộ khách chỉ để mô tả; định nghĩa đầy đủ ở đăng ký trước) |
| :--- | :--- |
| **G-B** Học được | AUC của p̂_khách so với nhãn L2, KTC 95 %; BSS so với **tỷ lệ chung của toàn tập học** ("mọi khách như nhau", A.1 E1; sửa 13/12 ở T11: tham chiếu cũ "tỷ lệ của cùng nhóm trên phần học" bị trôi nền thổi phồng, chỉ còn để mô tả) |
| **G-C** Đánh đổi | NB = ΔCoverage − ΔBurden (Coverage không trọng số, Phụ lục A.3) so với Default, KTC 95 % |
| **G-D** Linh hoạt | Tỷ lệ đơn có cọc khác Default, số mức cọc, entropy, Spearman(r, p̂) |

**Luật quyết định (commit có hash trước khi mở tập kiểm tra):**

- Cận trên KTC 95 % của NB < 0 (tệ hơn Default một cách chắc chắn) ⇒ **không PRIMARY**, giữ shadow, báo trung thực. Đây là trường hợp duy nhất không lên PRIMARY.
- NB > 0 và cận dưới KTC > 0 và ΔCoverage ≥ 0,5 điểm % ⇒ PRIMARY, báo cáo ghi "tốt hơn".
- Còn lại (KTC chứa 0) ⇒ PRIMARY, báo cáo ghi "chưa chứng minh được tốt hơn; an toàn đã chứng minh (G-A, G-F)".
- Nhóm được định tuyến trên tập kiểm tra < 300 đơn hoặc < 30 sự kiện ⇒ báo "không đủ mẫu", xử lý như trường hợp KTC chứa 0.

Trước khi mở tập kiểm tra, dải xác nhận (05–08/2016) phải đạt cùng tiêu chí "tốt hơn"; trượt thì chọn lại trên dải phát triển (tối đa 12 bộ tham số, báo cáo đủ cả 12).

## 5. Thủ tục thống kê (sửa Phụ lục A, chốt 13/12 ở T11, P6-93; đăng ký trước: [`PREREGISTRATION_RISK_ADJUSTED.md`](../docs/research/PREREGISTRATION_RISK_ADJUSTED.md))

1. **Tập học**: đơn đặt trong 180 ngày trước mốc cắt và `ngày đến + số đêm < mốc cắt`. (Sửa 13/12, T11: bản cũ của ý này viết rằng thăm dò 29/11 dùng "outcome trước mốc cắt" thay cho điều kiện trên; sai: thăm dò đã dùng đúng điều kiện này và chỉ **thêm** "kết quả biết trước mốc cắt" (ngày trạng thái + 1 ≤ mốc), điều kiện thêm này loại 0 đơn ở cả 13 mốc (T05). Trên dataset này tập học luật cũ và mới trùng nhau; số liệu khác nhau là do cấu trúc prior, cách đóng băng và quần thể chấm.)
2. **Chia dải**: 01–04/2016 chọn tham số, 05–08/2016 xác nhận, 09/2016–02/2017 kiểm tra. Ghi đúng sự thật: thăm dò 29/11 đã nhìn cả 01–08 với luật cũ, nên dải xác nhận là **xác nhận nội bộ**, không độc lập; tập kiểm tra là "chưa dùng để chọn mô hình" (PT 17/10 đã gửi toàn bộ dữ liệu qua TADSS và `HighValueThreshold` 750 lấy từ p90 toàn bộ dataset), không phải "chưa ai xem".
3. **Đánh giá chính = bảng đóng băng** học trên dữ liệu trước 01/09/2016 (D4; đúng thứ được deploy); học lại mỗi tháng là phân tích độ nhạy (cắt đầu tiên nếu trễ).
4. **Bootstrap** theo khối tuần của `requestedAt`, 2.000 lần lặp, seed cố định.
5. **Mã thăm dò vào repo** (`tools/evidence/risk_table.py` + pytest): trước hết tái lập BSS +0,082 của A.4 với luật cũ (chứng minh mã đúng), sau đó mới chạy luật mới; con số mới có thể khác và được báo nguyên.
6. **Script mở tập kiểm tra** chỉ in các chỉ số đã đăng ký, chạy một lần, đầu ra và hash commit đi vào Evidence.
7. **Sáu câu giới hạn** cho báo cáo: miền khác (khách sạn ⇒ sân); prior SmashCourt là giả định; nhãn L2 không phải "khách tự hủy đã xác minh"; dự đoán dưới chính sách cũ, không nhân quả; chỉ số kinh tế là proxy trên outcome cố định; dữ liệu SmashCourt là dữ liệu thử.

## 6. Kiểm thử

### 6.1. Chân dung khách dùng chung (bổ sung 11/12)

Mọi tầng test dùng cùng một bộ khách mô phỏng người chơi thật, để một con số đi xuyên từ unit test tới màn hình: vector Python ↔ C#, unit, IT-17, G-F và E2E nhóm R đều có các khách này. Mức cọc tính trên bảng thật `smashcourt-v1` với tham số hiện tại của `appsettings.json` (Mục 3.2), nền STANDARD 50 %, GOLD 30 %, giờ thấp điểm 30 %. **Số kiểm chuẩn nằm ở `tests/TADSS.UnitTests/TestData/RiskAdjustedVectors.json`** (sinh bằng `tools/evidence/risk_vectors.py`); cột cuối chỉ chép lại từ file đó (13/12). T11 chọn lại tham số thì sinh lại file vector rồi chép lại cột cuối; test không viết tay số.

| Mã | Khách | Lịch sử (`n`, `k`) | Kỳ vọng (bảng thật, giờ cao điểm) |
| :--- | :--- | :--- | :--- |
| P0 | Khách mới, chưa đặt lần nào | 0, 0 | Không vào `RiskAdjusted` (định tuyến `false`); cọc Default |
| P1 | Lần đầu đặt online đã không đến | 1, 1 | p̂ 0,3993 ⇒ **79,86 %** |
| P2 | Khách quen 30 lần, lỡ 1 lần không đến | 31, 1 | p̂ 0,0666 ⇒ 50 % (không nâng; vẫn vào `RiskAdjusted`, mã lý do của nền) |
| P3 | Hay hủy sát giờ: 4 lần hủy muộn, 6 lần chơi đủ | 10, 4 | p̂ 0,3597 ⇒ **71,95 %** cả giờ cao điểm lẫn giờ thấp điểm (nền 30 % vì Default không xét hủy muộn) |
| P4 | Nhiều lần giữ chỗ không trả tiền (4 lần hết hạn, dưới ngưỡng từ chối 5), 3 lần chơi đủ | 3, 0 | Không vào `RiskAdjusted`; cọc Default; lần hết hạn thứ 5 ⇒ `REJECTED` |
| P5 | Khách GOLD, 1 lần không đến, 5 lần chơi đủ | 6, 1 | p̂ 0,2178 ⇒ **43,56 %** (nền GOLD 30 %, GOLD không có giảm giờ thấp điểm) |
| P6 | Chỉ hủy sớm, hoàn 100 % (3 lần), 2 lần chơi đủ | 5, 0 | Hủy sớm không là thiệt hại ⇒ không vào `RiskAdjusted` |
| P7 | Khách đang "sửa mình": 1 lần không đến, rồi chơi đủ thêm `c` lần | 1 + c, 1 | `c` = 0, 1, 2, 3, 4 ⇒ 79,86 %, 68,46 %, 59,9 %, 53,24 %, 50 %; câu "thêm Z lần" giảm 4, 3, 2, 1, rồi hết bị nâng |
| P8 | 2 lần không đến | 2, 2 | `NEED_APPROVAL` của nền, giữ nguyên |
| P9 | Như P1 nhưng lần không đến là sự kiện có ngày cách đây 400 ngày (cần v3; `CustomerPersonas.P9()`, vector `P9`) | 1, trọng số 0,2143 | Với `HalfLifeDays` 180: p̂ 0,2684 ⇒ **53,67 %** (ít hơn P1 79,86 %); biến thể P9b cách đây 1.000 ngày (trọng số 0,0213, vector `P9b`) ⇒ 50 % (về mức thường) |
| P10 | Như P1, đặt đơn lớn (cuối tuần, nhiều giờ, vượt `HighValueThreshold`) | 1, 1 | Nền xử lý đơn lớn trước, `RiskAdjusted` chỉ nâng phần còn lại; tiền cọc đúng tới đồng |

### 6.2. Danh mục test

| Mã | Nội dung |
| :--- | :--- |
| **UT-18** | Ma trận strategy: nền `APPROVED` / `REJECTED` / `NEED_APPROVAL`, 0 % / 100 %; khách sạch, vãng lai, lịch sử null; 1 không đến; 1 hủy muộn; chỉ hủy đúng hạn; chỉ hết hạn thanh toán; bộ đếm rất lớn; p̂ đúng ở `PLo`, `PHi`, dưới, trên; ranh giới đặt trước 7/8, 30/31, 90/91, 180/181 ngày, đặt sau giờ chơi; giảm cọc giờ thấp điểm của nền rồi bị nâng; chạm `RHi`; làm tròn 4 chữ số; khác tiền tệ; tiền cọc tính lại đúng; mã lý do (nâng / không nâng); `reasons` có id + SHA-256 bảng; hồ sơ rủi ro: cùng `k` khác `n` (tần suất), hủy muộn và không đến cùng mức, các dòng "còn bao nhiêu lần nữa" đúng ở ngưỡng −1 / 0, Z đúng ở biên làm tròn và chặn 50, `lastCompletedAt` null / có giá trị chỉ đổi `reasons` không đổi cọc; hủy (cancellation token). **Thêm:** từng chân dung P0…P10 (Mục 6.1) đúng mức cọc, mã lý do và câu "còn bao nhiêu lần"; P7 chạy cả chuỗi `c` = 0…5 và kiểm Z bằng cách chạy lại thật Z lần (không tin công thức Z); nền ném lỗi ⇒ lỗi lan ra, không nuốt; 1.000 lời gọi song song trên một instance cho đúng kết quả tuần tự (thread-safe). **Phần thời gian (T26):** không đến 3 ngày trước so với 2 năm trước; 20 sự kiện toàn `COMPLETED` gần đây còn lần không đến nằm ngoài danh sách (lấy trọng số sự kiện cũ nhất); sự kiện sát `requestedAt`; cùng thời điểm viết `+07:00` và `Z` ⇒ cùng kết quả; `HalfLifeDays` rất lớn ⇒ trùng kết quả không suy giảm; request không có sự kiện ⇒ trùng hệt kết quả trước T26; "cách đây N ngày" khi N = 0 |
| **UT-19** | `Validate()` từng lỗi (Mục 3.2), khóa lạ (fail-fast), `ActiveTable` sai; fingerprint đổi khi đổi ô / tham số / tham số Default / `HalfLifeDays`; không có khóa cache, TTL 0; `CreateRiskAdjusted` dùng Default riêng không bọc decorator. **Thêm:** cấu hình đè bằng biến môi trường đúng kiểu compose deploy (`Tadss__Strategies__RiskAdjusted__ActiveTable`, tham số ánh xạ) cho đúng bảng; SHA-256 bảng không đổi khi đổi thứ tự khóa hoặc khoảng trắng, đổi khi sửa một `k` |
| **UT-20** | Test thuộc tính (lưới đầu vào sinh tất định): không bao giờ < nền, cùng trạng thái với nền, đơn điệu tăng theo `k`, **đơn điệu giảm theo số lần chơi đủ**, thêm sự kiện `COMPLETED` không làm tăng cọc **khi danh sách < 20 sự kiện** (danh sách đầy là giới hạn đã biết, Mục 11.3; ghim bằng vector `time-full-list-push-out-before` / `-after`), đẩy mọi sự kiện lùi xa hơn không làm tăng cọc, xác định; định tuyến `HasAdverseHistory` (khớp / không khớp / vãng lai / bộ đếm tùy chọn), validator, `Signature` |
| **IT-15** (mở rộng) | Mã R1 ghi và đọc quyết định được trên database dừng ở `PolicySetsAndDecisionProvenance` (cơ sở của deploy hai bước) |
| **CT-05** | Contract v3: JSON schema v3 khớp DTO, OpenAPI v3 không lệch (drift), baseline v3; request dạng v2 cũ (không có `events`) trên `/api/v3` cho cùng quyết định và cùng hash; `/api/v2/...` ⇒ 404 problem+json; `riskAssessment` đúng dạng, null khi không nâng; sự kiện sai thứ tự / quá 20 / sau `requestedAt` / vượt bộ đếm ⇒ 400. **Thêm:** loại sự kiện lạ, `occurredAt` không có offset ⇒ 400; hai sự kiện cùng thời điểm được nhận; `events: []` và không có `events` cho cùng `request_hash` và cùng kết quả; cùng idempotency key, lần đầu không có sự kiện, lần sau có sự kiện ⇒ 409; mã problem+json của lỗi giữ như trước khi đổi phiên bản. BE: DTO v3 khớp bản sao schema, `CustomerHistoryCalculator` ra đúng sự kiện (kiểm cả trên PostgreSQL thật, ca ở T25) |
| **OB-1 / OB-5 / OB-BE-3** (mở rộng) | Metric mới có instrument và có trong dashboard local; `KNOWN_METRICS` + `grafana_cloud.py check` xanh; `MetricRecorder`: so sánh shadow ra đúng `higher` / `equal` / `lower` / `status_changed` (shadow `NEED_APPROVAL` khi chính `APPROVED`, và ngược lại), `deposit_rate_delta` đúng giá trị, mã lý do lạ gom về một nhãn cố định (không nổ số chuỗi nhãn), quyết định fallback có `reason_code` đúng. **Đối soát sau T17:** tổng từng `result` trên Grafana Cloud bằng số cặp PRIMARY / SHADOW tính từ database deploy cùng khoảng thời gian. **Diễn tập cảnh báo:** trên stack local đặt shadow là `MockAlternative` (giờ thấp điểm 30 % < Default) ⇒ biểu thức cảnh báo > 0; đảo vai (chính `MockAlternative`, shadow Default) ⇒ vẫn > 0 (kiểm cả hai chiều); PRIMARY bị tiêm lỗi chậm ⇒ `not_comparable`, cảnh báo không bắn; trên deploy biểu thức = 0 ở cả giai đoạn shadow lẫn PRIMARY |
| **BE (T25)** | `CustomerHistoryCalculator` trên PostgreSQL thật với lịch sử giống thật: khách 25 đơn ⇒ đúng 20 sự kiện mới nhất, đếm vẫn đủ 25; đơn tương lai và đơn đang chơi không tính; hủy hoàn 100 % ⇒ `CANCELLED`, hoàn 50 % ⇒ `LATE_CANCELLED`; khách hủy và nhân viên hủy; hết hạn thanh toán ⇒ `PAYMENT_EXPIRED` lấy `cancelled_at`; đơn ở nhiều chi nhánh; đơn kết thúc 23:30 giờ Việt Nam ngày 31/12 ra đúng thời điểm UTC; thuộc tính: mỗi loại ≤ bộ đếm, giảm dần. Client: JSON gửi đi khớp mẫu v3 (WireMock); TADSS trả 400 hoặc 404 ⇒ coi như TADSS lỗi ⇒ cọc 100 %, có log cảnh báo |
| **BE (T27)** | Câu giải thích từ `riskAssessment`: null ⇒ không câu; `completionsToBaseRate` = 1, lớn, null ("hơn 50 lần"); không có `lastAdverseAt` (request v2) ⇒ bỏ cụm thời gian; ngày in theo giờ Việt Nam (lần không đến lúc 23:30 giờ Việt Nam ra đúng ngày đó, không lùi một ngày theo UTC); phần trăm lẻ in "53,33 %", tròn in "80 %". Lưu cùng transaction (quyết định lỗi ⇒ không có câu mồ côi); đơn fallback 100 %, đơn tắt cờ, đơn tại quầy (không qua TADSS, BE-IT-16) ⇒ không câu; đơn đã hủy vẫn giữ câu; `BookingDto`: chủ đơn thấy, khách khác không xem được đơn, nhân viên / quản lý đúng chi nhánh thấy; test trên PostgreSQL thật với cột mới |
| **IT-17** | Trên Testcontainers (PostgreSQL + Redis), dùng đúng `appsettings.json` và bảng thật, theo các hành trình: (1) **giai đoạn shadow**: P0…P10 qua `POST /api/v3/decisions` (contract duy nhất từ P6-89; `/api/v2` trả 404) ⇒ quyết định thật là Default cho mọi khách, bản SHADOW `RiskAdjusted` đúng mức Mục 6.1; (2) **giai đoạn PRIMARY**: cùng các khách ⇒ khách sạch đi Default, khách có thiệt hại đi `RiskAdjusted`, chỉ nhóm này có shadow Default; (3) gửi lại y hệt ⇒ cùng quyết định, một bản ghi; cùng khách khác `requestedAt` ⇒ tính lại, Redis không có khóa của `RiskAdjusted`; (4) vòng đời: quyết định bị nâng ⇒ báo outcome `NO_SHOW` / `COMPLETED` ⇒ đọc chi tiết; P8 ⇒ hàng chờ duyệt ⇒ override; (5) 50 request đồng thời của nhiều khách ⇒ mỗi khách đúng strategy, không lẫn; (6) đổi `ActiveTable` bằng biến môi trường ⇒ `reasons` ghi id bảng mới; audit ghi `strategyName`, `strategyVersion`, `reasonCode`, `reasons` |
| **FI-15** (mới) | Lỗi riêng của `RiskAdjusted` bằng decorator tiêm lỗi (môi trường `Testing`): là PRIMARY của luật định tuyến mà ném lỗi ⇒ `APPROVED` cọc 100 %, `FALLBACK`; chậm quá ngân sách ⇒ fallback 100 %; là SHADOW mà ném lỗi hoặc chậm ⇒ quyết định thật không đổi, không chậm thêm, metric shadow ghi lỗi |
| Vector đối chiếu | Cùng tập đầu vào: Python (`risk_table.py`) và C# cho cùng mức cọc, trùng 100 % (file vector trong `tests/` dùng chung). Gồm: P0…P10 đặt tên; ca biên làm tròn; 500 mẫu ngẫu nhiên có seed (T26 thêm 200 mẫu có sự kiện có ngày và các ca thời gian có tên); **mọi đơn replay được của dữ liệu SmashCourt: 536 đơn** (P6-91; T26 thêm 340 bản kèm sự kiện có ngày tương đối). File vector đơn thật làm thô (lead ⇒ mốc ô, tiền làm tròn 10.000 đ, bộ đếm chặn 10, sự kiện chỉ loại + số ngày trước `requestedAt`); việc commit dữ liệu dẫn xuất từ DB deploy của nhóm do người dùng chốt (P6-92); đã commit 14/12 (`c2719fe`, P6-94) |
| **MT-02** | Thêm `stryker/mt02-strategies-riskadjusted.json`, `mutation_step.py`; điểm ≥ 70 %; mỗi mutant sống được xem và ghi "tương đương" kèm lý do hoặc thêm test giết nó. Kết quả T14 (15/12): **92,97 %** trên `TADSS.Strategies.RiskAdjusted` (472 mutant). Đọc số này kèm lưu ý: 89 mutant trong `RiskReasonWriter.Write` (phần soạn câu lý do) là `CompileError` mà Stryker Safe Mode loại khỏi mẫu số, nên 92,97 % **không** đo phần soạn lý do. Phần đó được UT-18 bảo vệ bằng cách so **nguyên danh sách** `reasons` với số Python của file vector (`RiskAdjustedDecisionStrategyVectorTests`) |
| **RP-03 / RP-04** | Phát lại 255 quyết định (lọc `correlation_id NOT LIKE '6d-%'`, `created_at < 2026-12-08`) trước / sau; G-F tính lại offline |
| **PT-05 / 06 / 07** | Dải chọn / dải xác nhận / tập kiểm tra (offline trên toàn CSV, không qua stack PT) |
| **SP-11** | G-E. Tải theo **hỗn hợp thật**: tỷ lệ khách có thiệt hại, phân bố hạng, giờ cao / thấp điểm lấy từ dữ liệu SmashCourt (`data/private`); kèm hai biến thể báo riêng: mọi khách đều có thiệt hại (xấu nhất cho `RiskAdjusted`) và v3 với đủ 20 sự kiện (payload lớn nhất). G-E xét trên hỗn hợp thật |
| **OPS-12 / OPS-13** | Deploy R1 hai bước; đổi giai đoạn định tuyến bằng tạo lại container |
| **E2E nhóm R** (E2E-26…38, cấu hình PRIMARY, cọc kỳ vọng tính độc lập bằng helper TypeScript từ bảng đóng băng; khách lấy từ Mục 6.1) | R1 khách sạch (P0): bằng Default, giờ thấp điểm vẫn giảm 30 %, không có câu giải thích. R2 1 không đến (P1), cao điểm ngày thường: nâng đúng giá trị tính trước, câu giải thích đúng số. R3 hay hủy muộn (P3): nâng, kể cả giờ thấp điểm. R4 chỉ hủy đúng hạn (P6): không nâng. R5 ≥ 2 không đến (P8): vẫn chờ duyệt; quản lý duyệt ⇒ khách trả đúng mức được duyệt. R6 bị nâng ⇒ trả tiền VNPay sandbox đúng số tiền mới ⇒ hủy ở mốc 50 % ⇒ hoàn đúng 50 % cọc mới, K-SC6 sạch. R7 không đến từ lâu (P9) ⇒ bị nâng ít hơn R2 (53,67 % so với 79,86 % với bảng và tham số hiện tại). **R8 khách sửa mình (P7)**: đặt ⇒ bị nâng ⇒ seed thêm một đơn chơi đủ ⇒ đặt đơn mới ⇒ cọc giảm và "thêm Z lần" giảm đúng 1. **R9 khách GOLD (P5)**: nền GOLD, bị nâng, không có giảm giờ thấp điểm. **R10 đặt tại quầy** cho khách P1: không qua TADSS, không có câu giải thích. **R11 bị nâng rồi không trả tiền**: hết hạn thanh toán, slot được nhả; đơn kế tiếp cùng mức (hết hạn không phải thiệt hại). **R12 bị nâng rồi hủy sớm** (hoàn 100 %): không thành hủy muộn; đơn kế tiếp **giảm như khách có thêm một lượt (`n` + 1)** vì `Cancelled` thuộc `ExposureCounters` (tăng `n`, không tăng `k`); chỉ hết hạn thanh toán (R11) giữ nguyên mức. Khách chân dung dùng chung phải dọn đơn bằng quyền nhân viên (không để khách tự hủy: tự hủy làm tăng `n` và đổi mức cọc kỳ vọng của kịch bản sau). **R13 nhân viên và quản lý** xem đơn bị nâng: thấy mức cọc và câu giải thích như khách thấy; nhân viên chi nhánh khác không thấy đơn |

## 7. Task và review từng task

Cột "Review" ghi những gì đã đối chiếu trên mã thật ngày 11/12 và điểm phải để ý khi làm.

| # | Việc | Xong khi | Review (đã kiểm / lưu ý) | Giờ | Ngày |
| :---: | :--- | :--- | :--- | :---: | :---: |
| T01 | Ghi plan này + P6-80…84 vào spec; memory; xin phép thêm dòng Proposal Mục 10 | `check_docs` không lỗi mới | Proposal là tài liệu nộp, chỉ sửa khi người dùng cho phép | 1,5 | 11/12 |
| T02 | Bật Docker; integration toàn bộ (IT-15 gồm ca mới "mã R1 trên schema đợt A"); smoke image R1 | Integration xanh; một lượt đánh giá nhanh chạy hết | Kiểm `gh run list` trước khi bật Docker (runner tự chạy theo Docker, job xếp hàng tới 24 giờ có thể deploy ngoài ý muốn). Không chạy build trong lúc E2E đang chạy | 3 | 11/12 |
| T03 | **R1 bước 1** (Mục 9 bước 1) | Deploy chạy mã R1 trên schema cũ; phát lại 255 quyết định trùng kết quả cũ | Đã kiểm: TADSS không chặn khởi động khi còn migration chờ (`StartupTasks.cs:60` chỉ áp khi bật); năm cột nguồn gốc nullable, mã R1 không ghi chúng. Cần người dùng cho phép và báo bạn nhóm (tắt cờ khoảng 30 phút) | 2,5 | 11/12 |
| T04 | **R1 bước 2** (Mục 9 bước 2) | `__EFMigrationsHistory` có `RemovePolicyEngineSchema`; BE đã push | Quay về sau bước này chỉ bằng tay (script Down / `pg_restore`); không dùng `cd.sh` quay về image đợt A | 2 | 12/12 |
| T05 | `tools/evidence/risk_table.py` + pytest: tái lập A.4, rồi luật mới (tập học, prior theo ô đặt trước, bộ đếm theo miền); xuất bảng `hotel-v1`, `smashcourt-v1` | pytest xanh; BSS cũ tái lập được (sai số làm tròn) | Dùng lại `hotel_adapter.load_rows`, `policy_metrics` (auc, ci95, delta_r), `dataset_analysis`; chỉ thư viện chuẩn (không numpy). **SC7: commit sửa `hotel_adapter.py` không được đụng `src/TADSS.Runtime.Api/**`** ⇒ tách commit. `policy_economics.py` gán cứng hai cột TADSS ⇒ đánh giá offline trên toàn CSV, không qua PT (PT lấy mẫu 10k, không lọc quần thể đăng ký) | 10 | 11–12/12 |
| T06 | `HasAdverseHistory` (Mục 3.3) + UT-20 phần định tuyến | Unit xanh, DOC-4 xanh | Đã kiểm: `RoutingTable.cs` 178 dòng (còn chỗ dưới 250), `Matches` + `BuildSignature` là hai chỗ thêm; `RoutingConditionOptions.cs` 46 dòng; BE đã gửi `noShowCount`, `lateCancelledCount` (`TadssDecisionRequestMapper.cs:49-51`) nên không sửa BE | 4 | 12/12 |
| T07 | Project `RiskAdjusted` + options + validator + bảng trong `appsettings.json` | Build `--warnaserror` 0 cảnh báo | Mỗi file một kiểu public, ≤ 250 dòng (tách `RiskTable`, `RiskTableOptions`, `RiskScorer`); `MaxRateDecimals = 4`; không thêm hằng vào `ReasonCodes` của SDK | 6 | 13/12 |
| T08 | Nối project vào mọi chỗ | Unit + kiến trúc xanh; `docker build` qua `restore --locked-mode` | Danh sách đối chiếu bằng grep `MockAlternative` 11/12: `TADSS.slnx`; `Dockerfile` (COPY csproj + lock); `Runtime.Api.csproj`; `UnitTests.csproj`; ba `packages.lock.json` (Runtime.Api, UnitTests, IntegrationTests); `SourceTree.cs`; `ProjectReferenceRulesTests`; `StrategyDependencyPurityTests`; `RateScaleInvariantTests`; `SdkLayeringTests`; `NoLegacyV1Tests`; `ConfigurationDocumentationTests`; `FaultInjectionRegistrationTests` (dòng 73); `StrategyRegistrations` + `StrategyServiceCollectionExtensions`; `StrategyRegistrationsTests`, `StrategyRegistryStartupTests`; `appsettings.json`; `perf/stack/docker-compose.yml` + `perf/stack/tests/test_compose.py`; `docker-compose.yml` (stack đánh giá) | 3,5 | 13/12 |
| T09 | UT-18, UT-19, UT-20 (thuộc tính), gồm chân dung P0…P10 (Mục 6.1) | Unit xanh; mọi ca của Mục 6.2 có test | Lưới thuộc tính sinh tất định (không thêm NuGet); chân dung khách đặt một chỗ trong `TestData/` để IT-17 dùng lại; số kỳ vọng lấy từ file vector, không viết tay | 11 | 13/12 |
| T10 | Vector đối chiếu Python ↔ C# | Trùng 100 % | Vector dựng từ bảng thật: P0…P10, ca biên làm tròn, 500 mẫu có seed, 536 đơn thật SmashCourt (mọi đơn replay được, P6-91; file vector không chứa định danh khách, làm thô: lead ⇒ mốc ô, tiền làm tròn 10.000 đ, bộ đếm chặn 10; việc commit dữ liệu dẫn xuất từ DB deploy của nhóm do người dùng chốt, P6-92; đã commit 14/12, P6-94) | 2,5 | 14/12 |
| T11 | Chọn tham số (01–04), xác nhận (05–08); viết **đăng ký trước** (tham số, luật Mục 4.2, script mở tập kiểm tra) và commit có hash | Commit đăng ký trước tồn tại **trước** T12 | Tối đa 12 bộ tham số, báo đủ; nếu dải xác nhận trượt mọi bộ thì ghi trung thực rồi vẫn đi tiếp theo luật Mục 4.2. **Kết quả 13/12 (P6-93):** lưới 12 bộ ở `tools/evidence/risk_selection.py`; dải phát triển không bộ nào đủ điều kiện (NB điểm âm cả 12 bộ), dải xác nhận trượt mọi bộ vì nhóm được định tuyến chỉ 70 đơn / 11 sự kiện ⇒ giữ **S01 = tham số khởi điểm** (cấu hình, vector không đổi); đăng ký trước [`PREREGISTRATION_RISK_ADJUSTED.md`](../docs/research/PREREGISTRATION_RISK_ADJUSTED.md) + script `tools/evidence/preregistered_test.py`, chờ người dùng commit | 3 | 14/12 |
| T12 | Mở tập kiểm tra một lần (PT-07) | Có kết quả G-B/C/D + kết luận theo luật | Chạy đúng script đã commit ở T11, không sửa | 2 | 14/12 |
| T13 | IT-17 (sáu hành trình) + FI-15 | Integration xanh | Tiêm cấu hình bằng biến môi trường của factory như các test định tuyến có sẵn (`RoutingEndpointTests`); FI-15 dùng decorator tiêm lỗi sẵn có (`Tadss:Testing:FaultInjection`) | 6 | 14/12 |
| T14 | MT-02 cho project mới | ≥ 70 % | `mutation_step.py` khai báo `MT-02` là tuple các config; thêm `mt02-strategies-riskadjusted`; sửa `tests/test_stryker_report.py` nếu kiểm danh sách | 3 | 14/12 |
| T15 | Tài liệu: SAS, `CONFIGURATION_REFERENCE`, INTEGRATION_SPEC viết lại thành contract v3 duy nhất (`history.events`, `riskAssessment`, route `/api/v3`, mã lý do mới; v2 chỉ còn ở mục lịch sử, P6-89), BE `DEPOSIT_APPROVAL_API` (trường giải thích cọc trong `BookingDto`), RUNBOOK (đổi giai đoạn shadow / PRIMARY, hàng "Chiến lược cọc", xử lý khi cảnh báo), ADR-015, methodology (mã mới) + `board.py catalog`, `E2E_TEST_SPECIFICATION` (nhóm R, khách riêng), DEVELOPER_GUIDE, CLAUDE.md, skill `tadss-architecture`, `KNOWN_METRICS` nếu dashboard dùng `tadss_shadow_*` | `check_docs` + `board.py check` + DOC-4 xanh | Sửa methodology ⇒ phải sinh lại catalog (07/11 quên ⇒ CI đỏ); đã kiểm 11/12: tài liệu còn nhắc bộ máy chính sách chỉ ở dạng lịch sử (R1 đã dọn), skill `tadss-architecture` không còn `TADSS.Policy` | 6 | 14–18/12 |
| T16 | **Cách ly dữ liệu E2E** (phát hiện 11/12, Mục 11.3): E2E-16 dùng khách riêng `CUS-REFUND`; mỗi chân dung Mục 6.1 một khách seed sẵn (`CUS-P1`, `CUS-P3`, `CUS-P5` hạng GOLD, `CUS-P6`, `CUS-P7`, `CUS-P9`…); **kịch bản nào làm đổi lịch sử (R6, R8, R11, R12) dùng khách riêng của nó**; `insertPastBooking` thêm `COMPLETED`, hủy muộn, hủy sớm, ngày chơi tùy ý (P9: 400 ngày trước); helper `expectedRiskRate` | Nhóm A, B, C chạy lại đạt trên cấu hình PRIMARY; `expectedRiskRate` khớp file vector T10 ở P0…P10 (test `node:test`) | Khách đã tạo mới theo từng lượt (`newRunId`) nên lượt sau không bị lượt trước làm bẩn; chỉ cần tách khách **trong** một lượt. `seed.ts:250` chỉ lấy 2 hạng thấp nhất ⇒ sửa để lấy GOLD. BE đếm hủy muộn là "có thanh toán thành công và hoàn < 100 %" (`CustomerHistoryCalculator.cs:73-74`) ⇒ seed hủy muộn / hủy sớm phải chèn cả thanh toán và hoàn tiền, ghi sổ khớp để bộ kiểm K-SC6 sau mỗi lượt vẫn sạch. `expectedRiskRate` viết độc lập (không gọi TADSS), số kỳ vọng đối chiếu với vector T10 | 5 | 15/12 |
| T17 | Deploy shadow (OPS-13 lần 1) bằng image có `RiskAdjusted` + v3, **cùng đợt** với BE v3 (T25), cờ tắt trong lúc đổi (Mục 3.4, P6-89); phát lại ≥ 300; G-F (RP-03/04) | G-F đạt | Quay về phải quay cả TADSS lẫn BE. Shadow `QueueCapacity` 256 trong bộ nhớ: phát lại theo nhịp để không tràn (`dropped = 0` là tiêu chí). Báo bạn nhóm | 4 | 16/12 tối |
| T18 | SP-11 (G-E) ban đêm, tải hỗn hợp thật + hai biến thể xấu nhất | p95 tăng ≤ 5 ms trên hỗn hợp thật | Stack perf chưa có cấu hình giảm cọc giờ thấp điểm, định tuyến, shadow ⇒ thêm vào lượt A/B; hỗn hợp lấy từ `data/private` như lượt 2B; thứ tự ABBA như SP-06 (A = cấu hình hiện tại chỉ Default, B = cấu hình PRIMARY có định tuyến + shadow), mỗi lượt LT-01 50 RPS × 10 phút, chỉ so lượt cùng dải xung nhịp; tắt deploy + runner lúc đo, không chạy việc nặng | 3,5 | 17/12 đêm |
| T19 | E2E nhóm R (E2E-26…38) | 13 ca đạt trên PRIMARY | Đặt giờ chơi ngày thường giờ cao điểm cho R2 (19/12 là thứ Bảy: cả ngày cao điểm); R7 cần seed đơn không đến có ngày chơi cũ; R8 seed đơn chơi đủ bằng `insertPastBooking` (check-in thật cần giờ chơi gần hiện tại); R11 chờ hết hạn thanh toán thật nên xếp cuối lượt; R10 dùng màn đặt tại quầy của nhân viên. Kịch bản nhận biến giai đoạn (`shadow` / `primary`): 17/12 chạy thử dưới shadow với kỳ vọng Default (kiểm seed, đường đi, thanh toán), 18/12 sau T20 chạy thật với `expectedRiskRate` | 13 | 17–18/12 |
| T20 | **PRIMARY** (OPS-13 lần 2): luật `HasAdverseHistory`, shadow Default; kiểm 2 giờ | Phát lại + E2E nhóm R đạt; 2 giờ theo dõi không chạm điều kiện quay về | Chỉ sau G-A, G-E, G-F đạt và luật Mục 4.2 cho phép; báo bạn nhóm trước (khách thử có lịch sử xấu sẽ bị nâng cọc và thấy câu giải thích). **Chỉ đổi biến môi trường, dùng lại đúng image đã qua G-F** (không build mới). **Quay về ngay** (định tuyến trả về Default + shadow `RiskAdjusted`, tạo lại container; khẩn thì `tadss-flag.sh off`) khi: cảnh báo "strategy khác cọc thấp hơn Default" bắn (Mục 3.7; lúc này Default là shadow nên vi phạm là `higher`, còn `lower` là bình thường); lỗi strategy hoặc fallback tăng; đơn khách sạch đi `RiskAdjusted`; số đơn bị nâng lệch dự báo; câu giải thích sai số trên E2E | 3 | 18/12 sáng |
| T21 | Đóng băng: điền mục kết quả của plan (G-A…G-F, T12, PRIMARY), spec, memory; `board.py update`; ghi lại SHA cuối của 4 repo và digest image đang chạy trên deploy | 22:00 18/12: 4 repo không còn thay đổi mã chưa commit (trừ file riêng của người dùng), commit cuối đã push, CI xanh, nhãn revision của image trên deploy = SHA cuối | Đã kiểm 11/12: CI TADSS và BE chạy với **mọi** push lên `develop` / `master`, không lọc theo đường dẫn ⇒ push cả commit chỉ có tài liệu cũng build image mới và deploy lại. Vì vậy sau mốc: không push `develop` / `master`; bằng chứng và tài liệu của T22 commit tại máy, tới T23 chỉ đẩy **tag** (CI chỉ chạy theo nhánh nên tag không kích hoạt deploy). Sửa lỗi phát hiện khi chạy lại ⇒ ghi trung thực vào báo cáo, không sửa mã (trừ lỗi làm sai bằng chứng, khi đó hỏi người dùng) | 2 | 18/12 |
| T22 | Chạy lại toàn bộ bằng chứng trên đúng SHA / digest của T21, theo thứ tự: **đêm 18/12** unit + integration (TADSS, BE, FE `npm test`), MT-02, rồi lượt đánh giá đầy đủ (khoảng 3 giờ 25, Evidence Pack mới); **ngày 19/12** E2E nhóm A, B, C (nhóm C trước 16:30), R; **đêm 19/12** k6, FI-13 dưới tải (tắt deploy + runner); **ngày 20/12** nhóm D cũ (E2E-05/06/11/20), SC1–SC8, `board.py update` | Mục 2 ý 9; mọi kết quả gắn SHA / digest của T21 | Không chồng việc nặng: không build / test khi E2E hoặc k6 đang chạy, không chạy MT-02 cùng lượt đánh giá. Trước mỗi nhóm kiểm nhãn revision image trên deploy vẫn là SHA của T21. E2E-20 dùng `expectedRiskRate` cho bước chuẩn bị (Mục 11.3); E2E-05 tắt / bật cờ thật ⇒ báo bạn nhóm. Ca đỏ: chạy lại tối đa một lần cho lỗi hạ tầng (mạng, VNPay sandbox), ghi cả hai lần; đỏ do mã ⇒ ghi trung thực (quy tắc T21) | — | 18/12 đêm – 20/12 |
| T23 | Niêm phong: (1) commit tại máy kết quả T22 (xin phép), kiểm `git diff <SHA T21> HEAD` chỉ có tài liệu / bằng chứng, không có mã, cấu hình, `deploy/`; (2) tag có chú thích `phase6-final` ở 4 repo (theo kiểu tag cũ `phase4-baseline`), nội dung tag ghi SHA mã đã đo + digest image; (3) digest image TADSS, BE, AI trên deploy (`docker inspect`); (4) sha256 từng file Evidence Pack; (5) `pg_dump -Fc` cuối database `tadss` và `smashcourt` trên deploy, chép ra ngoài repo, ghi sha256, `pg_restore --list` đọc được | Tag có trên GitHub ở cả 4 repo; một file niêm phong (SHA, digest, hash) nằm trong Evidence Pack | **Chỉ đẩy tag** (xin phép): CI lọc theo nhánh nên tag không kích hoạt deploy. Nhánh `develop` chứa commit bằng chứng đẩy từ 21/12 (CI sẽ build lại đúng mã cũ; ghi digest mới vào báo cáo). File dump không vào repo, không gửi ra ngoài | 1,5 | 20/12 tối |
| T24 | **TADSS contract v3 thay v2** (Mục 3.4, P6-89): DTO, domain, mapping + kiểm sự kiện sửa tại chỗ, route `api/v3`, `schemas/v3/` thay `schemas/v2/`, `openapi-v3.yaml` thay `openapi-v2.yaml`, baseline sinh lại cho v3, `NoLegacyV2Tests`, `riskAssessment` trong phản hồi (P6-88), CT-05 | Unit + integration xanh; request dạng v2 cũ trên `/api/v3` cho cùng quyết định | **Đã kiểm 11/12:** SDK `TadssJson` ghi cả trường null và đặt `UnmappedMemberHandling.Disallow`, route gắn cứng trên bốn controller (`DecisionsController`, `DecisionApprovalsController`, `DecisionOutcomesController`, `UnmatchedDecisionRoutesController`). Người dùng chốt 11/12 xóa hẳn v2 (P6-89) ⇒ sửa tại chỗ, không có kiểu song song; không có tên `V3` (quy ước như khi gỡ v1). Công cụ đánh giá chuyển ở T29, tài liệu ở T15 | 14 | 11–14/12 |
| T25 | **BE chuyển v3**: sự kiện trong `CustomerHistoryCalculator`, DTO + mapper v3, `TadssClient` gọi `api/v3`, bản sao schema v3, test BE (T25) ở Mục 6.2; export SQL + `verify-export.sh` + `replay.py` | BE build + toàn bộ suite xanh; `verify-export.sh` đạt | Đổi BE ⇒ chạy toàn bộ suite BE (giới hạn service provider EF); deploy BE sau TADSS. **Đã kiểm 11/12:** (a) sự kiện phải sinh **trong cùng vòng lặp** với bộ đếm ở `CustomerHistoryCalculator.Calculate` (cùng luật: chỉ hủy do khách, bỏ hủy do chi nhánh / hệ thống / TADSS từ chối, bỏ đơn chưa kết thúc trước `requestedAt`); tách hai nơi mà lệch thì số sự kiện vượt bộ đếm ⇒ TADSS trả 400 ⇒ khách bị cọc 100 %; (b) thứ tự giảm dần có khóa phụ khi trùng thời điểm (loại rồi id đơn) để cùng lịch sử luôn ra cùng request; `TadssClient` dựng request một lần rồi dùng lại khi thử lại (`allowRetry`), nên khóa chống trùng không bị đổi nội dung; (c) `DecisionsPath = "api/v2/decisions"` dùng chung cho cả 4 lời gọi (đánh giá, override, chi tiết, outcome) ⇒ chuyển cả 4 sang v3 cùng lúc, DTO phản hồi v3 có `riskAssessment` (T27 dùng); (d) `export_smashcourt_bookings.sql` là bản thứ hai của cùng luật bằng SQL ⇒ xuất sự kiện đúng luật (a), `verify-export.sh` so với fixture; `replay.py` gửi sự kiện, thiếu thì G-F tính lại offline không có sự kiện, lệch với shadow trên deploy | 9 | 15/12 |
| T26 | `RiskAdjusted` dùng thời gian (suy giảm theo `HalfLifeDays`, `reasons` thời gian) + test + bảng độ nhạy | UT-18 thêm ca thời gian xanh; vector Python ↔ C# có sự kiện trùng 100 % | `HalfLifeDays` vào fingerprint; request không có sự kiện ⇒ kết quả giống hệt khi chưa có T26. **Kết quả 13/12:** bảng độ nhạy sinh bằng `cd tools && python -m evidence.risk_vector_time` (4 chân dung × `HalfLifeDays` {30, 90, 180, 365, 730, ∞} × tuổi {0, 30, 90, 180, 400, 1.000} ngày); T11 giữ tham số khởi điểm nên bảng không đổi; đã đặt vào đăng ký trước Mục 8 ([`PREREGISTRATION_RISK_ADJUSTED.md`](../docs/research/PREREGISTRATION_RISK_ADJUSTED.md)) | 4 | 15/12 |
| T27 | **Giải thích mức cọc cho khách** (Mục 3.6): BE soạn câu + cột `deposit_explanation` + script DB + dump schema; FE hiện câu; test BE (T27) ở Mục 6.2 | BE toàn bộ suite xanh; FE `tsc` + eslint + build xanh; câu hiện đúng trên trang | Script DB phải áp lên Neon và deploy **trước** khi deploy BE (người dùng áp): entity có cột mới mà database chưa có ⇒ mọi truy vấn đọc `bookings` lỗi, không chỉ đơn bị nâng; BE cũ chạy được với cột thừa (nullable) nên quay về an toàn. **Đã kiểm 11/12:** `BookingDto` được dựng ở bốn chỗ (`BookingService` hai chỗ qua `WithDepositFields` và dòng ~551, `BookingApprovalService` ~381, `PaymentService` ~142) ⇒ gán câu ở cả bốn, test mỗi đường; đơn chờ duyệt do nền (`NEED_APPROVAL`) không có `riskAssessment` nên không có câu. Đổi DTO BE ⇒ sửa type FE cùng đợt | 8 | 15–16/12 |
| T28 | **Metric + Grafana** (Mục 3.7): metric TADSS, dashboard local, hàng "Chiến lược cọc" trên dashboard Vận hành, cảnh báo; diễn tập cảnh báo và đối soát Grafana ↔ database (Mục 6.2) | OB-1, OB-5 xanh; `grafana_cloud.py check` xanh; sau T17 số trên Grafana Cloud khớp database | Metric phải lên cùng image shadow (T17) để theo dõi ngay từ đầu; push dashboard lên Grafana Cloud cần người dùng cho phép | 7 | 15–16/12 |
| T29 | **Công cụ sang v3** (P6-89): `tools/evaluation` (evaluator, Schemathesis CT-03 trên `openapi-v3.yaml`), `tools/evidence` (`replay.py`, `contract_check.py`, PT `hotel_adapter`, Evidence Pack), `tests/load` + `perf/k6`, script `verify-*`, `docker/`; bản sao schema của BE ở T25 | pytest ba bộ xanh; `verify-expose.sh`, `verify-observability.sh` đạt; lượt đánh giá nhanh chạy hết | Request đã lưu dạng v2 hợp lệ nguyên văn trên v3 (chỉ đổi đường dẫn); script phát lại trong `perf/evidence/` là bằng chứng lịch sử, giữ nguyên | 5 | 12–13/12 |

Ước lượng ban đầu khoảng 85 giờ, cộng khoảng 6 giờ cho hồ sơ rủi ro (P6-85, chia vào T05, T07, T09), khoảng 24 giờ cho contract v3 (T24–T26, P6-86) và khoảng 16 giờ cho giải thích + Grafana (T27, T28, phần `riskAssessment` trong T24, P6-88) cộng khoảng 12 giờ bổ sung ngày 11/12 (kiểm thử: chân dung khách Mục 6.1, IT-17 sáu hành trình, FI-15, E2E R8…R13, seed từng chân dung trong T16; tài liệu v3 + giải thích cọc trong T15) ⇒ khoảng **145 giờ (gồm 1,5 giờ niêm phong T23) trong 8 ngày (11–18/12)**; tối 11/12 người dùng chốt xóa hẳn v2 (P6-89) ⇒ thêm T29 khoảng 5 giờ, tổng khoảng **150 giờ**. Các task độc lập chạy song song bằng tác tử con (người dùng đồng ý 11/12); sơ đồ phụ thuộc lập khi bắt đầu làm.

## 8. Lịch, mốc, cắt giảm

| Ngày | Mốc bắt buộc |
| :--- | :--- |
| T6 11/12 | R1 bước 1 chạy trên deploy (R1 chưa xong thì dừng R2: deploy đang chạy mã đã thu hồi) |
| T7 12/12 | R1 bước 2 xong; BSS cũ tái lập được (T05); `HasAdverseHistory` (T06) |
| CN 13/12 | `RiskAdjusted` + nối project (T07, T08); bắt đầu contract v3 TADSS (T24) |
| T2 14/12 | Unit xanh, vector trùng 100 % (T09, T10); T24 xong; commit đăng ký trước rồi mới mở tập kiểm tra (T11, T12) |
| T3 15/12 | BE chuyển v3 (T25), thời gian trong `RiskAdjusted` (T26), IT-17, MT-02, cách ly E2E (T13, T14, T16); bắt đầu T27, T28 |
| T4 16/12 | T27, T28 xong; tối: shadow + v3 + metric lên deploy (T17) |
| T5 17/12 | G-F đạt (T17), Grafana có số liệu thật; E2E nhóm R chạy thử (T19); đêm SP-11 (T18) |
| T6 18/12 | Sáng PRIMARY (T20); E2E nhóm R trên PRIMARY; tài liệu (T15); **22:00 đóng băng mã** (T21); đêm: lượt đánh giá đầy đủ (khoảng 3 giờ 25) |
| T7 19/12 | Ngày: E2E nhóm A, B, C (nhóm C trước 16:30), R (mốc giờ thấp điểm của R1 đặt vào ngày thường kế tiếp: thứ Bảy, Chủ nhật cả ngày cao điểm). Đêm: k6, FI-13 (tắt deploy và runner) |
| CN 20/12 | Ngày: nhóm D cũ (E2E-05/06/11/20, chờ thật khoảng 1 giờ); `board.py update`; tối: tag 4 repo, digest, hash Evidence Pack, `pg_dump` cuối (T23). **Hoàn tất toàn bộ** |

**Không cắt mục bắt buộc nào (P6-87).** Cột so sánh thứ ba trong evaluator thay bằng báo cáo offline PT-05…07 (cùng bằng chứng, không chạy thêm TADSS thứ ba trong stack PT). **Nếu một mốc trượt quá nửa ngày, cắt theo thứ tự:** (1) học lại mỗi tháng; (2) G-E chỉ một mức tải; (3) bảng độ nhạy `HalfLifeDays` chỉ hai giá trị (180, ∞); (4) nhóm R rút còn R2, R4, R5, R6, R7, R8, R10.
**Không bao giờ cắt:** PRIMARY, contract v3 (T24–T26), giải thích cho khách (T27), Grafana (T28), G-A, G-F, ca đặc biệt của unit test, integration, MT-02 ≥ 70 %, đăng ký trước, cách ly dữ liệu E2E (T16).

## 9. Runbook deploy R1 hai bước (P6-83, OPS-12)

0. `gh run list` (TADSS, BE) không còn job deploy xếp hàng ⇒ bật Docker ⇒ T02 xanh.
1. **Bước 1, mã trước:**
   1. BE: `deploy/docker-compose.yml` đặt `Tadss__Database__ApplyMigrationsOnStartup: "false"`, commit cùng `65b98bc` (chưa push).
   2. TADSS: mở PR `feat/phase-6d-risk-strategy` ⇒ `develop`; CI chạy integration.
   3. Báo bạn nhóm; trên máy deploy `tadss-flag.sh off`.
   4. Push BE (compose mới) rồi merge PR TADSS (push `develop` = CI image ⇒ CD tạo lại container). Image R1 chạy trên schema còn `policy_sets` và năm cột.
   5. Kiểm log khởi động, `/health/ready`; phát lại 255 quyết định (đã lọc) trùng kết quả cũ; `tadss-flag.sh on`; đặt thử một đơn.
   - Quay về ở bước này: `deploy.sh tadss sha-<đợt A>` (schema chưa đổi nên an toàn).
2. **Bước 2, schema sau:**
   1. `pg_dump -Fc` database `tadss` và `smashcourt` (lệnh trong container `smashcourt-postgres`, `MSYS_NO_PATHCONV=1`), chép ra **ngoài** thư mục repo, ghi sha256.
   2. Thử khôi phục vào `postgres:17.6-alpine` dùng một lần; so số dòng; Up / Down / Up trên bản sao bằng script `dotnet ef migrations script --idempotent`.
   3. `tadss-flag.sh off` ⇒ áp script Up lên database `tadss` của deploy ⇒ kiểm `__EFMigrationsHistory`, `\d tadss.decision_executions` ⇒ phát lại 255 ⇒ `on`.
   4. BE: compose trả `ApplyMigrationsOnStartup` về `"true"` (không còn migration chờ nên không làm gì), push.
   - Quay về ở bước này: script Down hoặc `pg_restore`; **không** quay về image đợt A bằng `cd.sh` (image đó vẫn ghi năm cột đã gỡ mà health vẫn tốt, `cd.sh` sẽ báo "đã quay về" sai).
3. Neon dev: chỉ áp migration khi người dùng cho phép.

## 10. Rủi ro

| Rủi ro | Xử lý |
| :--- | :--- |
| Luật mới (tập học, prior theo ô đặt trước, chỉ nhóm thiệt hại) làm BSS thấp hơn +0,082 | Báo nguyên; luật PRIMARY (Mục 4.2) chỉ chặn khi có bằng chứng gây hại |
| Nhóm `Cancelled > 0` trên tập kiểm tra nhỏ | Ngưỡng "không đủ mẫu" chốt trước (Mục 4.2) |
| Lịch sử khách thử bị E2E / LT-04 làm bẩn | T16 cách ly khách; LT-04 chỉ hủy đơn chưa trả (đếm `Cancelled`, không phải `LateCancelled`) nên không làm khách bị nâng |
| Bạn nhóm thấy cọc khác khi thử trên deploy | Báo trước T17, T20; giải thích nhóm bị nâng |
| Hết giờ | Thứ tự cắt Mục 8; chạy song song các task độc lập; hạn cứng 20/12 (P6-87) |
| v3 thay v2 làm đổi quyết định | Request dạng v2 cũ trên `/api/v3` phải cho cùng quyết định (CT-05); phát lại 255 quyết định qua `/api/v3` phải trùng như trước (T17); TADSS và BE lên cùng đợt, cờ tắt trong lúc đổi (P6-89) |
| Migration bước 2 lỗi giữa chừng | Script idempotent; `pg_dump` đã thử khôi phục; quay về bằng tay |

## 11. Lịch sử review

### 11.1. Review 10/12 (sau commit R1): lỗi sự thật đã sửa

V1 nạp nóng định tuyến chỉ khi cấu hình từ file, deploy dùng biến môi trường ⇒ tạo lại container (D3). V2 mã lý do mới không vào `ReasonCodes` của SDK. V3 giảm cọc giờ thấp điểm chỉ STANDARD / SILVER. V4 lưới 44.400 ca thuộc đợt A đã gỡ. V5 Default cho chờ duyệt từ 2 lần không đến; GOLD không được giảm; FE chỉ hiện lý do đơn chờ duyệt. V6 push `develop` là deploy. V7 dùng lại PT-03, PT-04.

### 11.2. D1…D5 (chốt 11/12)

D1 ⇒ P6-80. D2: hai bảng, SmashCourt prior mượn miền kèm độ nhạy (Mục 3.2). D3: tạo lại container (Mục 3.4). D4: đánh giá bảng đóng băng (Mục 5 ý 3). D5: chỉ phân tích chiều có dữ liệu; khách sạn luôn hạng STANDARD, không có giờ trong ngày; SmashCourt không có khách vãng lai qua TADSS (BE luôn gửi `isGuest = false`, `TadssDecisionRequestMapper.cs:43`) ⇒ chiều định tuyến có căn cứ duy nhất là lịch sử khách (P6-81); luật theo hạng / giờ nếu có là quyết định nghiệp vụ.

### 11.3. Phát hiện khi review task 11/12

- **E2E-16 làm bẩn `CUS-STD`**: kịch bản trả cọc ba đơn của `CUS-STD` rồi hủy ở mốc 50 % và 0 %; BE đếm hủy muộn là "đã trả, hoàn < 100 %" (`CustomerHistoryCalculator.cs:69-70`) ⇒ `lateCancelledCount = 2`. Các kịch bản sau trong cùng lượt (`workers: 1`, `fullyParallel: false`) vẫn tính cọc kỳ vọng theo Default (`expectedRate("STANDARD")`) ⇒ đỏ khi lên PRIMARY. Xử lý: T16.
- **E2E-20** (nhóm D cũ, chưa viết bằng Playwright): đơn `PAID_ONLINE` ban đầu của `CUS-NOSHOW` (1 lần không đến) sẽ bị nâng cọc; bước 4 vẫn ra `NEED_APPROVAL` vì nền quyết định trước. Khi viết E2E-20 dùng `expectedRiskRate` cho bước chuẩn bị.
- Khách có hủy muộn nhưng không có không đến vẫn được Default giảm cọc giờ thấp điểm (điều kiện "sạch" của Default chỉ xét không đến và hết hạn thanh toán); dưới PRIMARY khách này đi `RiskAdjusted`, mức cọc là `max(0,3, r_risk)`. Đúng ý "chỉ nâng", ghi vào E2E R3.

- **Suy giảm thời gian làm nhẹ cả `n` là sai** (tính thử khi review T26, người dùng đồng ý sửa): với nền 50 %, `HalfLifeDays` 180, một lần không đến cách đây 27 năm vẫn bị nâng 56 % (không bao giờ về mức thường); khách 30 lần chơi đủ + 1 lần không đến, mọi đơn cách đây 5,5 năm bị nâng 55,9 %. Nguyên nhân: `n` suy giảm ⇒ khách thành "không rõ" ⇒ p̂ về prior 0,28 > `PLo`. Vi phạm thuộc tính UT-20 "đẩy mọi sự kiện lùi xa hơn không làm tăng cọc". Sửa: chỉ suy giảm thiệt hại `k`, `n` giữ nguyên (Mục 3.2, P6-86).

- **Công thức "còn Y lần bị từ chối" sai với khách chơi nhiều** (review T07 12/12): plan viết `ngưỡng − hết hạn`, nhưng `DefaultDecisionStrategy` chỉ từ chối khi hết hạn ≥ ngưỡng **và** hết hạn > số lần chơi đủ, nên khách đã chơi ≥ ngưỡng lần bị báo "còn Y lần" sai. Sửa: `max(ngưỡng, chơi đủ + 1) − hết hạn`. Số chân dung Mục 3.2 và 6.1 tính với p̂ gốc làm tròn 0,28; bảng thật 0,2792 cho P1 79,86 %, P3 71,95 %, P5 43,56 %, P7 68,46 / 59,9 / 53,24 %, P9 53,67 % (trọng số 0,2143) — đã chép vào Mục 3.2 và 6.1 ngày 13/12 (fix T26); T11 chọn lại tham số thì sinh lại, test lấy số từ file vector T10.

- **"Thêm `COMPLETED` không tăng cọc" không đúng khi danh sách sự kiện đã đầy 20** (review T26 13/12; controller chốt **giữ** quy tắc Mục 3.2 "thiệt hại ngoài danh sách lấy trọng số của sự kiện cũ nhất", không đổi mã; P6-92). Hệ quả: khi danh sách đã đủ 20, một lượt chơi mới đẩy sự kiện cũ nhất ra ngoài; nếu đó là thiệt hại cũ, mọi thiệt hại ngoài danh sách chuyển sang trọng số của sự kiện cũ nhất mới (trẻ hơn) ⇒ cọc **tăng**, câu "thêm Z lần" cũng chỉ đúng khi danh sách không bị đẩy. Phản ví dụ (nền 50 %, `HalfLifeDays` 180): 19 `COMPLETED` trong 19 ngày gần đây + 1 hủy muộn cách 1.000 ngày, bộ đếm hủy muộn 10 ⇒ 50 %; chơi thêm 1 lần ⇒ 10 lần hủy muộn lấy trọng số của sự kiện 19 ngày ⇒ **61,09 %**. Hiếm (cần nhiều thiệt hại hơn số còn trong danh sách) và là hệ quả của cách bảo thủ (thiếu ngày thì coi như mới hơn). UT-20 sửa thành "khi danh sách < 20 sự kiện"; vector `time-full-list-push-out-before` / `-after` (Python sinh, C# trùng) và test `EvaluateAsync_FullListPushOut_RaisesDepositAsKnownLimit` ghim ngoại lệ. Đóng hẳn cần BE ưu tiên gửi sự kiện thiệt hại, tức đổi ngữ nghĩa contract v3.0.0 đã đóng băng: không làm trong Phase 6.

- **Tham chiếu BSS của G-B và nhóm được định tuyến** (T05 nêu, chốt 13/12 ở T11, P6-93): BSS so với "tỷ lệ của cùng nhóm trên phần học" bị trôi nền thổi phồng (khách có hủy trước trong tập học cuối 2015 hủy 65 %, ở dải phát triển chỉ 12,5 %), nên BSS cũ +0,59 trong khi AUC 0,54 có KTC chứa 0,5. Tham chiếu chính đổi sang tỷ lệ chung của toàn tập học; BSS cũ chỉ để mô tả. Nhóm được định tuyến chỉ tính thành viên (`is_repeated_guest = 1`) vì khách vãng lai không vào `RiskAdjusted`; T05 tính cả khách vãng lai. Cỡ nhóm: 112 / 14 (phát triển), 70 / 11 (xác nhận) đơn / sự kiện, dưới 300 / 30 ⇒ kết luận dự kiến trên tập kiểm tra là "không đủ mẫu" (ghi trước trong [đăng ký trước](../docs/research/PREREGISTRATION_RISK_ADJUSTED.md) Mục 5).

- **Cảnh báo so song song bị ngược chiều ở PRIMARY** (review T28): plan cũ báo khi `result = lower`, nhưng khi `RiskAdjusted` là chính và Default là shadow thì `lower` là bình thường, vi phạm thật lại là `higher` ⇒ ở PRIMARY cảnh báo sẽ bắn liên tục với đơn bị nâng và im với lỗi thật. Thêm: PRIMARY fallback (cọc 100 %) so với shadow cho `lower` giả. Sửa: biểu thức theo vai Default, nhãn `not_comparable` (Mục 3.7, T20, OB).

## Phụ lục A. Nền thống kê (chuyển từ thiết kế 6D cũ, duyệt 28–29/11; sửa ở Mục 3.2 và Mục 5)

### A.1. Hai dòng bằng chứng tách riêng

| Dòng | Dữ liệu | Chứng minh | **Không** chứng minh |
| :--- | :--- | :--- | :--- |
| **E1** Học được tín hiệu rủi ro | Hotel Booking Demand (`tools/evidence/hotel_adapter.py`, tidytuesday 2020-02-11, SHA-256 `7c2ae42a…fc06`) | Ước lượng rủi ro tốt hơn "mọi khách như nhau" trên dữ liệu tương lai **thuộc miền khách sạn** | Dự đoán tốt cho khách đặt sân; tối ưu kinh tế; nhân quả cọc ⇒ hành vi |
| **E2** Tương thích trên hệ mục tiêu | Replay 215 đơn SmashCourt + quyết định thật trên deploy | `RiskAdjusted` không hạ cọc, không đổi trạng thái; định tuyến, đường lùi, audit đúng | Khả năng dự đoán trên SmashCourt (dữ liệu thử Đồ án 1, sinh dưới cọc 100 %) |

E2 phải đủ mạnh độc lập: TADSS có giá trị kỹ thuật kể cả khi E1 chỉ ra "chưa chứng minh được tốt hơn".

### A.2. Nhãn, ước lượng rủi ro, công thức cọc

- **Nhãn chính L2 = [không đến, hủy]** (nhãn `Canceled` của dataset khách sạn). L1 = [không đến] chỉ là phân tích độ nhạy (A.4: không học được).
- Ước lượng Beta–Binomial theo tầng, `M = 20`, `MCustomer = 5`; cấu trúc ô và bộ đếm theo miền **đã sửa ở Mục 3.2** (prior của khách từ ô đặt trước, không từ ô nhóm lịch sử).
- **C2: rủi ro chỉ đẩy cọc lên**; giảm cọc cho khách thân thiết đã có ở Default (P6-59).
- Mô hình dự đoán rủi ro **dưới chính sách cũ**; không học lại trên dữ liệu do chính `RiskAdjusted` sinh ra khi chưa có nhánh đối chứng (vòng phản hồi). Học liên tục là hướng phát triển (Proposal Mục 9).

### A.3. Đăng ký trước tập dữ liệu (chốt 29/11; chia dải chọn sửa ở Mục 5)

| Mục | Chốt |
| :--- | :--- |
| Quần thể | `deposit_type = No Deposit`, `lead_time ≤ 180` ngày, cả hai khách sạn, bỏ dòng thiếu ngày |
| Trục thời gian | `requestedAt` = ngày đến − `lead_time` |
| Khởi động | `requestedAt ∈ [01/07/2015, 01/01/2016)` |
| Chọn tham số | `requestedAt ∈ [01/01/2016, 01/09/2016)`: chia 01–04 chọn, 05–08 xác nhận (Mục 5) |
| **Kiểm tra cuối** | `requestedAt ∈ [01/09/2016, 01/03/2017)`: **chạy một lần** với cấu hình đã đóng băng |
| Cửa sổ học | 180 ngày; điều kiện vào tập học sửa ở Mục 5 ý 1 |

Không chọn lại nhãn, không sửa ngưỡng sau khi thấy kết quả tập kiểm tra.

**Chỉ số.** Brier, BSS, ECE (10 bin), AUC; **Deposit Coverage Proxy** = tỷ lệ cọc trung bình (không trọng số) trên đơn gây thiệt hại; **Good-Customer Deposit Burden Proxy** = tỷ lệ cọc trung bình trên đơn không gây thiệt hại. Ghi nguyên văn trong báo cáo: *"Đây là chỉ số mô phỏng chính sách trên outcome cố định của dữ liệu lịch sử, không phải doanh thu thu hồi, tiền phạt thực tế hay tác động kinh tế quan sát được."*

### A.4. Kết quả thăm dò (29/11, chỉ dải phát triển, luật cũ)

Mã thăm dò viết ngoài repo (T05 đưa vào repo và tái lập). 119.390 dòng gốc ⇒ giữ **45.968 đơn**.

| 8 tháng chọn tham số (01–08/2016) | L1 = [không đến] | L2 = [không đến, hủy] |
| :--- | :--- | :--- |
| Số đơn chấm / positive | 22.439 / 447 | 30.510 / 8.518 |
| BSS từng tháng | âm cả 8 tháng | **dương cả 8 tháng** (+0,051 … +0,118) |
| BSS gộp (KTC 95 %, bootstrap 500) | −0,020 | **+0,082 (+0,077; +0,088)** |
| AUC gộp | 0,515 | 0,666 |

Bộ ánh xạ thử `PLo 0,10 / PHi 0,40 / RLo 0,2 / RHi 0,8` cho tỷ lệ tăng Coverage / tăng Burden 1,72 **dưới luật cũ (nâng mọi khách)**; không còn hiệu lực với P6-80. T11 (13/12) chạy lại lưới 12 bộ theo luật mới và giữ bộ này (P6-93).

Đặc trưng dùng được (có lúc đặt, có trong request): `lead_time`, ngày đến, số đêm, số lần hủy / hoàn tất trước. Không có trong dataset: giờ trong ngày, lấp đầy, hạng (luôn STANDARD).
