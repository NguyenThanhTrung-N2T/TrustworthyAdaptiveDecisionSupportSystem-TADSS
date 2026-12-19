# ADR-015: Strategy C# `RiskAdjusted` chọn theo định tuyến, PRIMARY bắt buộc cho khách có thiệt hại

> Epic 6D-C (Phase 6). Thay hướng của [ADR-014](ADR-014-policy-as-data.md) (bộ máy chính sách dạng dữ liệu, **thu hồi** 10/12/2026). Các mã P6-xx dưới đây là quyết định trong [`spec/PHASE6_DESIGN_SPEC.md`](../../../spec/PHASE6_DESIGN_SPEC.md) Mục quyết định; thiết kế, cổng và task ở plan 6D-C (đã gộp vào spec tổng ngày 19/12/2026; bản cũ `spec/PHASE6_PLAN_6D-C_RISK_STRATEGY.md` tra bằng `git show eb00df3:<đường dẫn>`).

## Trạng thái
**Đã duyệt, đã hiện thực (13/12/2026) và đang chạy trên bản deploy (từ 16/12/2026).** `RiskAdjustedDecisionStrategy` 1.0.0, điều kiện định tuyến `HasAdverseHistory` và contract v3.0.0 nằm trên `develop` (PR #22, gộp 19/12). Giai đoạn shadow chạy 15/12 (OPS-13 lần 1, cổng G-F đạt); từ 16/12 luật `adverse-history` đưa `RiskAdjusted` lên PRIMARY cho khách có thiệt hại, khách còn lại dùng Default, cả ba strategy chạy song song (MockAlternative chỉ ở shadow, P6-95). Diễn tập quay về shadow rồi trở lại PRIMARY trên deploy đạt 19/12 (OPS-13), lượt đánh giá đầy đủ `EV-20261218-EVAL-full-r1` đạt; chi phí hiệu năng của shadow (SP-11) chấp nhận đạt theo P6-98. Cách đổi giai đoạn: [RUNBOOK mục 2.7](../../guides/RUNBOOK.md#27-đổi-giai-đoạn-chiến-lược-cọc-shadow--primary).

## Bối cảnh
- **Mức cọc không phân biệt rủi ro.** `DefaultDecisionStrategy` 2.2.0 là bảng tra tĩnh theo hạng khách và giờ; trên 118.674 đơn khách sạn của lượt đánh giá thực tế mọi đơn được duyệt ra đúng một mức cọc 50 % (bằng chứng ở ADR-014 Mục Bối cảnh). Khách đã từng không đến hay hủy sát giờ trả cùng mức cọc với khách sạch, trừ khi đủ nhiều lần để bị chờ duyệt / từ chối.
- **ADR-014 thu hồi (P6-79).** Đợt A làm hai cơ chế chọn quyết định song song (file chính sách và strategy C#), trái với Proposal (chính sách là strategy C# chọn theo cấu hình định tuyến), và file chính sách chỉ tương đương Default. Mã, bảng `policy_sets` và năm cột nguồn gốc đã gỡ (migration `RemovePolicyEngineSchema`); định tuyến `Tadss:Routing` (ADR-011) là cơ chế chọn strategy duy nhất.
- **Người dùng chốt (P6-79):** không bỏ strategy nào; nhóm khách nào sang strategy nào do phân tích quyết định, viết thành luật định tuyến, không cứng trong mã.
- **Lịch sử khách không có ngày trong contract v2.0.0** (đóng băng, chặn trường lạ), nên một lần không đến cách đây hai năm nặng bằng tuần trước (P6-85, P6-86).

## Quyết định

| Mã | Nội dung |
| :--- | :--- |
| P6-79, P6-84 | **Strategy C# mới `RiskAdjustedDecisionStrategy` 1.0.0** trong project `TADSS.Strategies.RiskAdjusted` (chỉ phụ thuộc SDK như hai strategy kia). Nhận một bản `DefaultDecisionStrategy` riêng làm nền qua hàm khởi tạo (composition root dựng ở `StrategyRegistrations.CreateRiskAdjusted`, không bọc decorator tiêm lỗi); bảng rủi ro học offline, đóng băng trong `appsettings.json` của image, chọn bằng `Tadss:Strategies:RiskAdjusted:ActiveTable`; id và SHA-256 bảng ghi vào `reasons`. Không cache (kết quả phụ thuộc `requestedAt`) |
| P6-80 | **Chỉ nâng cọc, chỉ vì thiệt hại của chính khách:** mỗi bảng khai báo bộ đếm thiệt hại (SmashCourt: không đến + hủy muộn; khách sạn: `Cancelled`). Khách sạch, hoặc nền `REJECTED` / `NEED_APPROVAL`, ⇒ trả nguyên quyết định nền; nâng thì mã lý do `RISK_ADJUSTED_DEPOSIT` (hằng trong project strategy, không thêm vào `ReasonCodes` của SDK) |
| P6-85, P6-92 | **Hồ sơ rủi ro:** tần suất thiệt hại trên số đơn đã kết thúc, kéo về mức chung khi ít đơn; mỗi sự kiện thiệt hại có ngày được giảm trọng số `0,5^(tuổi / HalfLifeDays)` (mặc định 180 ngày), số đơn không suy giảm; `reasons` ghi số lần đến chơi đầy đủ thêm để cọc về mức nền |
| P6-81 | **Điều kiện định tuyến `HasAdverseHistory`** trong `Tadss:Routing` (bộ đếm `Tadss:Routing:AdverseHistoryCounters`): khách có thiệt hại ⇒ `RiskAdjusted`, khách còn lại ⇒ Default; audit ghi rõ strategy nào quyết định |
| P6-82 | **PRIMARY là bắt buộc cho khách có thiệt hại** sau khi qua cổng an toàn (G-A bất biến "không bao giờ thấp hơn Default, không đổi trạng thái", G-E độ trễ p95 tăng ≤ 5 ms, G-F shadow trên deploy trùng 100 % tính lại offline). Cổng hiệu quả trên tập kiểm tra khách sạn (mở một lần, đăng ký trước ở [`PREREGISTRATION_RISK_ADJUSTED.md`](../../research/PREREGISTRATION_RISK_ADJUSTED.md)) chỉ chặn PRIMARY khi chắc chắn tệ hơn Default (cận trên KTC 95 % của NB < 0, NB là lợi ích ròng định nghĩa ở plan Phụ lục A.3) |
| P6-79 | **Triển khai qua shadow:** chỉ Default ⇒ shadow (Default chính, `RiskAdjusted` chạy nền) ⇒ PRIMARY (luật `HasAdverseHistory`, Default chạy nền). Đổi giai đoạn chỉ bằng biến môi trường và tạo lại container, dùng lại image đã qua G-F |
| P6-79, P6-82 | **Ba strategy cùng tồn tại:** Default là strategy mặc định và mốc so sánh; MockAlternative giữ để thử định tuyến / shadow, **không bao giờ** là đích của luật trên deploy; `RiskAdjusted` chỉ cho nhóm được định tuyến |
| P6-86, P6-89 | **Contract v3.0.0 thay hẳn v2** (phiên bản lớn theo INTEGRATION_SPEC Mục 6): request thêm `customer.history.events` (tối đa 20 sự kiện có ngày), phản hồi thêm `riskAssessment` (chỉ `RiskAdjusted` điền, chỉ khi nâng cọc); request dạng v2 cũ vẫn hợp lệ trên `/api/v3` và cho cùng quyết định |
| P6-88 | **Giải thích và theo dõi:** BE soạn câu tiếng Việt từ `riskAssessment`, lưu `bookings.deposit_explanation`, khách và nhân viên thấy; TADSS xuất metric so song song (`tadss.shadow.comparisons`, `tadss.shadow.deposit_rate_delta`, `tadss.decision.deposit_rate`), dashboard Vận hành có nhóm "Chiến lược cọc" và cảnh báo "Strategy khác cọc thấp hơn Default" tính theo vai của Default |

Chi tiết công thức, tham số và bảng: [SAS Mục 4.3](../SOFTWARE_ARCHITECTURE_SPECIFICATION.md#43-strategy-v2-tham-số-mặc-định-chỉnh-qua-cấu-hình), [`CONFIGURATION_REFERENCE.md`](../../guides/CONFIGURATION_REFERENCE.md#tadssstrategiesriskadjusted), plan 6D-C Mục 3 (đã gộp).

## Hệ quả
**Tích cực**
- Thêm chiến lược vẫn theo một cơ chế duy nhất của Proposal: strategy C# + luật `Tadss:Routing`; ranh giới tầng không đổi (project strategy chỉ phụ thuộc SDK, UT-14 khóa).
- An toàn theo thiết kế: `RiskAdjusted` không bao giờ cho cọc thấp hơn hay trạng thái khác Default (UT-20 kiểm thuộc tính trên lưới đầu vào, G-A trên replay, cảnh báo trên deploy); lỗi của nó đi qua pipeline chịu lỗi riêng như mọi strategy (fallback cọc 100 %, FI-15).
- Tái lập được: mỗi quyết định ghi `strategyName`, `strategyVersion`, `reasonCode`, `reasons` (id + SHA-256 bảng); fingerprint gồm tham số, bảng và tham số của nền nên đổi cấu hình không đọc nhầm kết quả cũ.
- Khách hiểu vì sao bị cọc cao hơn và còn bao nhiêu lần chơi đủ nữa thì về mức thường.

**Ràng buộc và đánh đổi**
- **Đổi contract:** v3.0.0 là phiên bản lớn mới; TADSS và BE phải lên deploy cùng đợt với cờ `EnableTadssDecision` tắt trong lúc đổi, quay về phải quay cả hai (P6-89). v2 chỉ tra lại qua git (`8e14c41`), `NoLegacyV2Tests` chặn quay lại.
- **Bảng đóng băng trong image:** đổi bảng hay tham số là build image mới; không học trực tuyến từ outcome (ngoài phạm vi Phase 6).
- **Prior của SmashCourt mượn từ dữ liệu khách sạn** (giả định chủ quan, có bảng độ nhạy `HalfLifeDays` ở đăng ký trước Mục 8); chọn tham số trên dải phát triển không tìm được bộ nào tốt hơn rõ rệt nên giữ tham số khởi điểm (P6-93). Báo cáo phải ghi đúng kết luận của cổng hiệu quả, kể cả "chưa chứng minh được tốt hơn".
- **Giới hạn đã biết của danh sách 20 sự kiện:** khi danh sách đầy, một lượt chơi mới có thể đẩy thiệt hại cũ ra ngoài và làm cọc tăng (P6-92); đóng hẳn cần đổi ngữ nghĩa contract đã đóng băng.
- **Không cache:** mỗi request tính lại (chi phí đo ở SP-11, cổng G-E).
- **Shadow theo từng instance:** hàng đợi 256 việc trong bộ nhớ (deploy đặt 512 vì mỗi request sinh tới hai việc, P6-95); tràn thì bản `SHADOW` bị bỏ (G-F đòi 0 bản bị bỏ).

## Phương án thay thế đã cân nhắc
1. **Giữ bộ máy chính sách dạng dữ liệu (ADR-014) và thêm bảng rủi ro vào đó (đợt B cũ):** hai cơ chế song song, cần thời gian không còn trong lịch. Loại (P6-79).
2. **Thay hẳn Default bằng `RiskAdjusted` cho mọi khách:** khách sạch không có căn cứ để đổi mức cọc, và mất mốc so sánh. Loại: định tuyến theo `HasAdverseHistory` giữ khách sạch ở Default.
3. **Định tuyến theo hạng khách hay giờ:** dữ liệu SmashCourt không đủ để phân tích theo các chiều này; mọi đơn online là thành viên. Loại (P6-81).
4. **Chỉ chạy shadow, không lên PRIMARY:** không tạo được thay đổi thật cho khách và không kiểm được luồng giải thích cọc đầu-cuối. Loại (P6-82), trừ khi cổng hiệu quả cho thấy chắc chắn tệ hơn.
5. **Giữ v2 và thêm trường ngày vào v2:** v2.0.0 đóng băng, chặn trường lạ; sửa tại chỗ phá cam kết đóng băng. Loại (P6-86, P6-89).
