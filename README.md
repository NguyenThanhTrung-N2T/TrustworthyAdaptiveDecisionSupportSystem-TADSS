# TADSS Runtime

Trustworthy Adaptive Decision Support System (TADSS): Decision Runtime Engine.

[![CI](https://github.com/NguyenThanhTrung-N2T/TrustworthyAdaptiveDecisionSupportSystem-TADSS/actions/workflows/ci.yml/badge.svg?branch=develop)](https://github.com/NguyenThanhTrung-N2T/TrustworthyAdaptiveDecisionSupportSystem-TADSS/actions/workflows/ci.yml)
![.NET 8](https://img.shields.io/badge/.NET-8.0-512BD4)
![Contract](https://img.shields.io/badge/contract-v3.0.0%20(frozen)-blue)

Nền tảng ra quyết định chịu lỗi cho hệ thống đặt chỗ dịch vụ. Hệ thống đặt chỗ gửi một yêu cầu quyết định (ví dụ: khách này phải đặt cọc bao nhiêu); TADSS chọn strategy phù hợp, chạy strategy trong pipeline chịu lỗi, lưu vết bất biến và cho quản lý duyệt hoặc ghi đè. Ứng dụng đối chứng là **SmashCourt** (hệ thống đặt sân cầu lông, Đồ án 1); repo này là **Đồ án 2**.

## Mục lục

- [Tổng quan](#tổng-quan)
- [Tính năng](#tính-năng)
- [Kiến trúc](#kiến-trúc)
- [Bắt đầu nhanh](#bắt-đầu-nhanh)
- [API](#api)
- [Cấu hình](#cấu-hình)
- [Kiểm thử và chất lượng](#kiểm-thử-và-chất-lượng)
- [Triển khai và vận hành](#triển-khai-và-vận-hành)
- [Cấu trúc thư mục](#cấu-trúc-thư-mục)
- [Tài liệu](#tài-liệu) ([bảng kiểm kê](#bảng-kiểm-kê))
- [Trạng thái dự án](#trạng-thái-dự-án)
- [Quy ước đóng góp](#quy-ước-đóng-góp)
- [Giấy phép](#giấy-phép)

## Tổng quan

```mermaid
flowchart LR
    BE["SmashCourt-BE"] -- "POST /api/v3/decisions<br/>X-Api-Key" --> API["TADSS Runtime API"]
    API --> Router["Định tuyến strategy"]
    Router --> Pipeline["Pipeline chịu lỗi (Polly v8)"]
    Pipeline --> Strategy["Strategy<br/>(Default 2.2.0, MockAlternative 2.0.0,<br/>RiskAdjusted 1.0.0)"]
    Pipeline -. "lỗi / quá thời gian" .-> Fallback["Fallback: cọc 100 %"]
    API --> Cache[("Redis<br/>cache quyết định")]
    API --> Audit[("PostgreSQL<br/>schema tadss, audit")]
    Manager["Quản lý chi nhánh"] -- "duyệt / ghi đè qua BE" --> API
```

Mỗi quyết định có một trong ba kết quả:

| Kết quả | Khi nào | SmashCourt xử lý |
| :--- | :--- | :--- |
| `APPROVED` + tỉ lệ cọc | Strategy xác định được mức cọc | Khách thanh toán cọc ngay |
| `NEED_APPROVAL` | Cần người xem xét (đơn giá trị cao, khách nhiều lần không đến) | Quản lý duyệt kèm mức cọc hoặc từ chối; không bao giờ tự duyệt |
| `REJECTED` | Khách nhiều lần giữ chỗ rồi bỏ thanh toán | Từ chối đơn, nhả sân |

Mọi sự cố (strategy lỗi, quá thời gian, mạch ngắt mở, TADSS không phản hồi) đều quy về **cọc 100 %**: khách vẫn đặt được sân, hệ thống không mất tiền. Đặc tả đầy đủ: [INTEGRATION_SPEC](docs/contracts/INTEGRATION_SPEC.md).

## Tính năng

- **Strategy cắm rời** qua SDK `Shared.DecisionContractSDK` (chỉ phụ thuộc BCL); chọn strategy theo từng request bằng luật cấu hình, nạp lại không cần khởi động lại.
- **Chịu lỗi**: pipeline Polly v8 riêng cho từng strategy (timeout, circuit breaker, cách ly strategy không hợp tác), fallback có kiểm soát.
- **Idempotency** theo `X-Idempotency-Key`; ghi audit đồng bộ, bất biến.
- **Quản trị**: hàng chờ duyệt, ghi đè có lý do, báo kết cục (outcome) để đánh giá chất lượng quyết định.
- **Shadow mode**: chạy strategy ứng viên ở nền, so với strategy chính mà không ảnh hưởng kết quả.
- **Bảo mật**: API key băm SHA-256, giới hạn tốc độ theo client, giới hạn kích thước body, security headers, image non-root không chứa bí mật.
- **Quan sát**: OpenTelemetry (metric, trace, log), dashboard Grafana dựng sẵn.
- **Đánh giá một lệnh**: chạy toàn bộ test, tải, tiêm lỗi, mutation, đánh giá trên dữ liệu thật và xuất Evidence Pack.

## Kiến trúc

Clean Architecture nhiều project; hướng phụ thuộc chỉ đi vào trong, được compiler và test kiến trúc (UT-14) cưỡng chế.

| Project | Vai trò | Phụ thuộc |
| :--- | :--- | :--- |
| `src/Shared.DecisionContractSDK` | Hợp đồng v3: domain `Reservation`, DTO, enum, `IReservationDecisionStrategy` | Chỉ BCL |
| `src/TADSS.Application` | Use case (quyết định, truy vấn, duyệt, outcome), port, định tuyến, shadow | SDK |
| `src/TADSS.Infrastructure` | EF Core + PostgreSQL, Redis, pipeline Polly, migration | Application |
| `src/TADSS.Runtime.Api` | Controller, middleware, xử lý lỗi RFC 7807, composition root | Tất cả |
| `src/TADSS.Strategies.*` | Ba strategy, mỗi project một: `DefaultDecisionStrategy` (cọc theo hạng, lịch sử, giá trị đơn), `MockAlternativeDecisionStrategy` (cọc theo khung giờ, chỉ để thử định tuyến / shadow), `RiskAdjustedDecisionStrategy` (nâng cọc theo rủi ro cho khách có thiệt hại, nền là Default) | SDK |

**Công nghệ:** .NET 8, ASP.NET Core, EF Core 8 + Npgsql, PostgreSQL 16, Redis 7, Polly 8, Serilog, OpenTelemetry; kiểm thử bằng xUnit, FluentAssertions, Testcontainers, Toxiproxy, Stryker.NET, Schemathesis, k6.

Chi tiết: [Software Architecture Specification](docs/architecture/SOFTWARE_ARCHITECTURE_SPECIFICATION.md) · [ADR](docs/architecture/ARCHITECTURE_DECISION_RECORDS.md) · [Phân loại lỗi](docs/architecture/RESILIENCE_AND_FAULT_TAXONOMY.md).

## Bắt đầu nhanh

**Yêu cầu:** .NET 8 SDK · Docker Desktop (integration test, chạy bằng Docker) · Python 3.12 (công cụ đánh giá, tài liệu).

```bash
dotnet restore TADSS.slnx
dotnet build TADSS.slnx -c Release --warnaserror            # bắt buộc 0 warning
dotnet test tests/TADSS.UnitTests -c Release --no-build      # unit test, không cần Docker
dotnet test tests/TADSS.IntegrationTests -c Release --no-build   # cần Docker (Testcontainers)
dotnet run --project src/TADSS.Runtime.Api                   # http://localhost:5296/swagger
```

`dotnet run` cần chuỗi kết nối PostgreSQL và ít nhất một API key trong `appsettings.Development.json` (không commit). Cách tạo API key, chạy bằng Docker và expose qua ngrok: [Developer Guide](docs/guides/DEVELOPER_GUIDE.md).

## API

Mọi endpoint `/api/*` cần header `X-Api-Key`; lỗi trả về `application/problem+json` (RFC 7807).

| Method | Endpoint | Mô tả |
| :--- | :--- | :--- |
| `POST` | `/api/v3/decisions` | Ra quyết định (idempotent theo `X-Idempotency-Key`) |
| `GET` | `/api/v3/decisions/{decisionId}` | Đọc một quyết định đã lưu |
| `GET` | `/api/v3/decisions/pending-approvals` | Hàng chờ duyệt |
| `POST` | `/api/v3/decisions/{decisionId}/override` | Duyệt kèm mức cọc / từ chối |
| `POST` | `/api/v3/decisions/{decisionId}/outcome` | Báo kết cục của đơn |
| `GET` | `/health/live`, `/health/ready` | Health (không cần API key) |

Hợp đồng: [INTEGRATION_SPEC](docs/contracts/INTEGRATION_SPEC.md) · [OpenAPI](docs/contracts/openapi-v3.yaml) (sinh từ mã, test chặn lệch) · [JSON Schema](docs/contracts/schemas/v3/).

## Cấu hình

Mọi nhóm cấu hình có validator chạy lúc khởi động: giá trị sai thì ứng dụng không chạy và báo đúng tên khóa.

| Nhóm | Dùng cho |
| :--- | :--- |
| `ConnectionStrings:DefaultConnection` | PostgreSQL (bắt buộc) |
| `Tadss:Security` | API key, giới hạn tốc độ, kích thước body |
| `Tadss:Routing` | Chọn strategy theo luật (nạp lại nóng) |
| `Tadss:Strategies:*` | Tham số từng strategy (ngưỡng duyệt, tỉ lệ cọc, giảm cọc giờ thấp điểm, bảng rủi ro và tham số của `RiskAdjusted`) |
| `Tadss:Resilience`, `Tadss:Cache`, `Tadss:Shadow` | Timeout và mạch ngắt, cache Redis, shadow mode |

Bảng khóa đầy đủ, giá trị mặc định và ràng buộc: [CONFIGURATION_REFERENCE](docs/guides/CONFIGURATION_REFERENCE.md).

## Kiểm thử và chất lượng

| Loại | Công cụ | Chạy ở |
| :--- | :--- | :--- |
| Unit, kiến trúc (UT-14), drift OpenAPI | xUnit | CI, máy dev |
| Integration (PostgreSQL, Redis, tiêm lỗi mạng) | Testcontainers, Toxiproxy | CI, máy dev |
| Contract, fuzz API | JSON Schema, Schemathesis | Chế độ đánh giá |
| Mutation | Stryker.NET | Chế độ đánh giá |
| Tải, sự cố dưới tải | k6, Toxiproxy | Chế độ đánh giá, môi trường `perf` |
| Đánh giá trên dữ liệu thật | Replay đơn SmashCourt (xuất từ DB deploy), Hotel Booking Demand | Chế độ đánh giá |

- **Danh mục test** (mã, tiêu chí, KPI SC1–SC8): [phương pháp đánh giá](docs/research/EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md), bản máy đọc ở `tests/catalog.yaml`.
- **Báo cáo tổng kết chất lượng** cho người đọc không chuyên: `python perf/board.py update` ⇒ `perf/results/BAO_CAO_MOI_NHAT.html`.
- **Kết quả đo hiệu năng toàn hệ thống:** [PERFORMANCE_REPORT](docs/report/PERFORMANCE_REPORT.md).

## Triển khai và vận hành

- **CI** (`.github/workflows/ci.yml`): restore khóa phiên bản ⇒ quét lỗ hổng ⇒ build ⇒ unit + integration test ⇒ build image, kiểm image không chứa bí mật và không chạy root ⇒ đẩy `ghcr.io/nguyenthanhtrung-n2t/tadss-runtime:sha-<7>`.
- **CD**: runner tự host triển khai đúng image vừa build vào bản deploy, kiểm health và smoke, tự quay về bản trước nếu hỏng (bộ triển khai ở repo SmashCourt-BE, thư mục `deploy/`).
- **Chế độ đánh giá một lệnh**: `docker compose up -d --build` chạy TADSS, ngrok, Grafana và một lượt đánh giá a…f trong stack cô lập.

Mọi lệnh vận hành (bản deploy, CD, Grafana Cloud, lượt đánh giá, đo hiệu năng, xử lý sự cố): [RUNBOOK](docs/guides/RUNBOOK.md).

## Cấu trúc thư mục

```text
TADSS-Runtime/
├── src/                  # 7 project: SDK, Application, Infrastructure, Runtime.Api, 3 strategy
├── tests/                # UnitTests, IntegrationTests, k6 (load/), danh mục test (catalog.yaml)
├── tools/                # evaluation, evidence, docs, ci, security, expose, observability, database, research
├── perf/                 # môi trường đo hiệu năng toàn hệ thống + báo cáo tổng kết chất lượng
├── docs/                 # tài liệu: architecture, contracts, database, guides, planning, report, research
├── spec/                 # PHASE6_DESIGN_SPEC.md: spec tổng của Phase 6 (quyết định P6-xx, thiết kế, truy vết)
├── docker/, stryker/     # cấu hình stack đánh giá, Stryker.NET
└── docker-compose.yml    # một file compose: vận hành / demo + chế độ đánh giá
```

## Tài liệu

| Cần | Tài liệu |
| :--- | :--- |
| Tổng hợp dự án để review, trình bày | [PROJECT_SUMMARY](docs/PROJECT_SUMMARY.md) |
| Hợp đồng API v3 | [INTEGRATION_SPEC](docs/contracts/INTEGRATION_SPEC.md) |
| Kiến trúc, quyết định kiến trúc | [SAS](docs/architecture/SOFTWARE_ARCHITECTURE_SPECIFICATION.md), [ADR](docs/architecture/ARCHITECTURE_DECISION_RECORDS.md) |
| Phát triển, cấu hình, bảo mật | [DEVELOPER_GUIDE](docs/guides/DEVELOPER_GUIDE.md), [CONFIGURATION_REFERENCE](docs/guides/CONFIGURATION_REFERENCE.md) |
| Chạy và vận hành | [RUNBOOK](docs/guides/RUNBOOK.md) |
| Phương pháp đánh giá, danh mục test | [EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY](docs/research/EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md) |
| Kế hoạch, lịch trình | [MASTER_EXECUTION_PLAN](docs/planning/MASTER_EXECUTION_PLAN.md) |
| Quyết định và thiết kế Phase 6 (tích hợp cọc, DevOps, hiệu năng, strategy rủi ro) | [spec Phase 6](spec/PHASE6_DESIGN_SPEC.md) |
| **Danh sách mọi tài liệu** và quy tắc tài liệu | [Bảng kiểm kê](#bảng-kiểm-kê) bên dưới |

### Quy tắc "tài liệu sở hữu thắng"

- Mỗi chủ đề (kiến trúc, contract, schema DB, chịu lỗi, danh mục kiểm thử, cấu hình, cách chạy...) có **một** tài liệu sở hữu, là một tài liệu nhóm `hiện hành` trong bảng kiểm kê; cột *Ghi chú* của dòng đó mô tả ngắn nội dung và phạm vi của file (không phải danh sách chủ đề). Các tài liệu khác chỉ tóm tắt và dẫn link tới nơi sở hữu, không chép lại thông số.
- Khi hai tài liệu mâu thuẫn, nội dung của tài liệu sở hữu thắng; tài liệu còn lại phải sửa theo.
- Khi mã, contract hoặc kế hoạch đổi, sửa tài liệu sở hữu trong cùng đợt thay đổi.

### Hai nhóm tài liệu

| Nhóm | Ý nghĩa | Yêu cầu |
| :--- | :--- | :--- |
| `hiện hành` | Sở hữu một chủ đề và phải khớp mã, contract, kế hoạch hiện tại. | Không mô tả như đang dùng những thứ đã gỡ khỏi repo (DOC-2); link và anchor phải đúng (DOC-3). |
| `lịch sử` | Ảnh chụp tại một thời điểm, không cập nhật theo mã (bản đã nộp, khảo sát tiền đề...). | File `.md` mở đầu bằng banner `> **Tài liệu lịch sử** — ảnh chụp ngày dd/mm/yyyy, không cập nhật theo mã. Nguồn hiện hành: [...](...)`; cột *Ghi chú* nêu tài liệu thay thế. Được miễn DOC-2. |

Một file chỉ là `lịch sử` khi **toàn bộ** nội dung là ảnh chụp cũ. Nếu chỉ một đoạn nói về quá khứ (ví dụ mục lưu trữ Phase 4), file vẫn là `hiện hành` và đoạn đó được viết ở thì quá khứ.

### Bảng kiểm kê

Danh sách tài liệu duy nhất của repo: mỗi tài liệu đúng một dòng, cho biết nhóm và nội dung. Cột *File* ghi đường dẫn tính từ gốc repo. Bảng này do `tools/docs/check_docs.py` đọc nên giữ nguyên tiêu đề cột `File | Nhóm` và đúng hai giá trị `hiện hành` / `lịch sử` ở cột *Nhóm*. Bản đồ tài liệu theo chủ đề: Mục III của [THESIS_DEVELOPMENT_PLAYBOOK](docs/planning/THESIS_DEVELOPMENT_PLAYBOOK.md). Tài liệu cấp workspace SmashCourt (kiến trúc hệ thống, use case, API của BE) nằm ở repo SmashCourt-BE (`docs/3.1-kien-truc-he-thong.md`, `docs/use-cases/`, `docs/api/`), không thuộc bảng này.

| File | Nhóm | Ghi chú |
| :--- | :--- | :--- |
| `README.md` | hiện hành | README duy nhất của repo: tổng quan, tính năng, kiến trúc, bắt đầu nhanh, API, kiểm thử, triển khai, cấu trúc thư mục, quy tắc tài liệu và bảng kiểm kê (DOC-1) |
| `docs/guides/DEVELOPER_GUIDE.md` | hiện hành | Hướng dẫn nhà phát triển: build/test/chạy local, API key và bảo mật, runtime thích ứng (định tuyến, shadow, cache, tiêm lỗi), observability và chế độ đánh giá, Docker + ngrok, NG-4 |
| `CLAUDE.md` | hiện hành | Hướng dẫn làm việc với repo (quy ước, quyết định D-xx đang áp dụng) |
| `docs/PROJECT_BLUEPRINT_AND_SYSTEM_OVERVIEW.md` | hiện hành | Tổng quan hệ thống và luồng nghiệp vụ, trạng thái dự án |
| `docs/PROJECT_SUMMARY.md` | hiện hành | File tổng duy nhất: Phase 6 (6A BE, 6B FE, 6C DevOps + hiệu năng, việc còn mở) và Phase 5 (gói, kiến trúc, hạ tầng, kiểm thử, cách trình bày); thay `PHASE5_SUMMARY.md` và các báo cáo gói; tài liệu sở hữu vẫn thắng |
| `docs/PROPOSAL_DO_AN_2.docx` | lịch sử | Bản đề cương đã nộp (file sửa lần cuối 07/09/2026), mô tả kiến trúc v1. Thay thế: `docs/planning/PROPOSAL_DO_AN_2.md` |
| `docs/23521683_23521709_Design_and_Development_of_a_Fault_Tolerant_Decision_Runtime_Engine_for_Service_Reservation_Systems.docx` | lịch sử | Bản đề cương đã nộp (file sửa lần cuối 05/10/2026), một số thông số chưa theo mã hiện tại. Thay thế: `docs/planning/PROPOSAL_DO_AN_2.md` |
| `docs/architecture/SOFTWARE_ARCHITECTURE_SPECIFICATION.md` | hiện hành | Cấu trúc solution, các project và quy tắc phụ thuộc |
| `docs/architecture/DECISION_PERSISTENCE_INVARIANTS.md` | hiện hành | Schema `tadss` và bất biến lưu trữ quyết định |
| `docs/architecture/RESILIENCE_AND_FAULT_TAXONOMY.md` | hiện hành | Pipeline chịu lỗi và phân loại lỗi (FI-xx) |
| `docs/architecture/ARCHITECTURE_DECISION_RECORDS.md` | hiện hành | Bảng tổng hợp ADR-001…015 |
| `docs/architecture/adr/ADR-001-why-strategy-pattern.md` | hiện hành | ADR-001, Strategy Pattern (Accepted) |
| `docs/architecture/adr/ADR-002-why-sdk-first-approach.md` | hiện hành | ADR-002, SDK-first (Accepted) |
| `docs/architecture/adr/ADR-003-why-polly-resilience.md` | hiện hành | ADR-003, Polly v8 (Accepted) |
| `docs/architecture/adr/ADR-004-why-rich-domain-model.md` | hiện hành | ADR-004, Rich Domain Model (Accepted) |
| `docs/architecture/adr/ADR-005-why-catboost-ml.md` | hiện hành | ADR-005, định hướng Khóa luận (ngoài phạm vi Đồ án 2) |
| `docs/architecture/adr/ADR-014-policy-as-data.md` | lịch sử | ADR-014, chính sách quyết định là dữ liệu (Epic 6D đợt A; thu hồi 10/12/2026, P6-79) |
| `docs/architecture/adr/ADR-015-risk-adjusted-strategy.md` | hiện hành | ADR-015, strategy C# `RiskAdjusted` chọn theo định tuyến, PRIMARY bắt buộc cho khách có thiệt hại, contract v3 (Epic 6D-C) |
| `docs/contracts/INTEGRATION_SPEC.md` | hiện hành | Contract v3 (duy nhất), luồng tích hợp BE ↔ TADSS và bộ JSON schema v3 theo endpoint |
| `docs/contracts/openapi-v3.yaml` | hiện hành | OpenAPI v3 sinh từ mã (thay `openapi-v2.yaml`), khóa bởi `OpenApiDriftTests` |
| `docs/contracts/baseline_public_api.txt` | hiện hành | Baseline bề mặt public của SDK v3.0.0, khóa bởi `PublicApiSurfaceTests` |
| `docs/contracts/schemas/v3/decision-detail.schema.json` | hiện hành | JSON schema v3, chi tiết quyết định |
| `docs/contracts/schemas/v3/decision-request.schema.json` | hiện hành | JSON schema v3, request đánh giá |
| `docs/contracts/schemas/v3/decision-result.schema.json` | hiện hành | JSON schema v3, kết quả quyết định |
| `docs/contracts/schemas/v3/outcome-request.schema.json` | hiện hành | JSON schema v3, request ghi outcome |
| `docs/contracts/schemas/v3/outcome-response.schema.json` | hiện hành | JSON schema v3, response outcome |
| `docs/contracts/schemas/v3/override-request.schema.json` | hiện hành | JSON schema v3, request override |
| `docs/contracts/schemas/v3/override-response.schema.json` | hiện hành | JSON schema v3, response override |
| `docs/contracts/schemas/v3/pending-approvals.schema.json` | hiện hành | JSON schema v3, hàng chờ duyệt |
| `docs/database/schema_smashcourt.sql` | hiện hành | Bản `pg_dump` schema DB SmashCourt (đầu vào của `tools/evidence/sql/verify-export.sh`) |
| `docs/guides/CONFIGURATION_REFERENCE.md` | hiện hành | Bảng tham chiếu khóa cấu hình `Tadss:*` (kiểu, mặc định, ràng buộc), khớp mã bởi test DOC-4 |
| `docs/guides/RUNBOOK.md` | hiện hành | Hướng dẫn chạy và vận hành duy nhất (11/11/2026, task 1.42): dev 4 repo, bản deploy + xem DB, CD và mã thoát `cd.sh`, Grafana Cloud, compose từng repo, lượt đánh giá TADSS (sáu bước, đọc kết quả, CSV RP), báo cáo tổng kết chất lượng (`python perf/board.py update` ⇒ `perf/results/BAO_CAO_MOI_NHAT.html`) và dashboard "Kiểm thử", đo hiệu năng `perf`, bảng sự cố, dọn Docker; thay `EVALUATION_RUN_GUIDE.md`, `DOCKER_COMMANDS.md`, `TEST_DASHBOARD.md`, `PERF_ENVIRONMENT.md` |
| `docs/planning/MASTER_EXECUTION_PLAN.md` | hiện hành | Kế hoạch v2.1, nguồn duy nhất về lịch trình |
| `docs/planning/BACKLOG_SPRINTS.md` | hiện hành | Backlog theo phase và trạng thái task |
| `docs/planning/PROJECT_WBS_MAPPING.md` | hiện hành | WBS, phụ thuộc và rủi ro |
| `docs/planning/PROPOSAL_DO_AN_2.md` | hiện hành | Phạm vi chính thức của Đồ án 2 |
| `docs/planning/PROPOSAL_KHOA_LUAN.md` | hiện hành | Đề cương Khóa luận (bản thảo 17/11/2026, viết lại sau đợt rà soát bảy vai, ngoài phạm vi Đồ án 2), viết cho người đọc không chuyên: lớp kiểm soát rủi ro có bảo đảm gắn lên bất kỳ cách chấm rủi ro nào (kể cả bảng luật 2.2.0), giữ phần tiền bị hở mà tiền cọc kiểm soát được trong mục tiêu khi hành vi khách thay đổi và kết cục đến trễ; bổ đề tất định mở rộng Lekeufack 2024 và Feldman 2023 cho trễ theo từng đơn, cập nhật theo ngày, trọng số theo giá, trần cọc; đánh giá ở quy mô sân trên cửa sổ trượt theo giao thức chốt trước; phép thử trước ở `tools/research/` (cách chạy lại, nguồn và SHA-256 dữ liệu ở Phụ lục C); cam kết KL1–KL7; Mục 12 liệt kê các quyết định chờ chốt |
| `docs/planning/THESIS_DEVELOPMENT_PLAYBOOK.md` | hiện hành | Thuật ngữ chuẩn, ranh giới phạm vi, bản đồ tài liệu |
| `docs/report/ARCHITECTURE_DIAGRAMS.md` | hiện hành | Sơ đồ cho báo cáo (Mermaid): ngữ cảnh, container, trước/sau khi có TADSS, cấu trúc bên trong TADSS; chỉ tóm tắt, tài liệu sở hữu thắng |
| `docs/report/USE_CASES.md` | hiện hành | Sơ đồ và đặc tả use case mới/thay đổi khi SmashCourt dùng TADSS (UC-DEPOSIT-01…12) và use case của TADSS (UC-TADSS-01…08) |
| `docs/report/SEQUENCE_DIAGRAMS.md` | hiện hành | Sơ đồ tuần tự cho báo cáo: đặt sân có cọc, duyệt/từ chối, xử lý quyết định bên trong TADSS, job hết hạn và báo outcome |
| `docs/report/ACTIVITY_AND_STATE_DIAGRAMS.md` | hiện hành | Sơ đồ hoạt động (quy trình đặt cọc, duyệt cọc, pipeline quyết định) và sơ đồ trạng thái (booking, quyết định) cho báo cáo |
| `docs/report/PERFORMANCE_REPORT.md` | hiện hành | Chương đánh giá hiệu năng SmashCourt + TADSS (Epic 6C, task 2.29): SLO, môi trường, mô hình tải, kết quả SP-01…10, nút cổ chai, trước / sau, đánh đổi, hạn chế; bằng chứng ở `perf/evidence/` |
| `docs/research/EXPERIMENTAL_DESIGN_AND_BENCHMARK_METHODOLOGY.md` | hiện hành | Danh mục kiểm thử, KPI SC1–SC8, quy tắc DOC-1…DOC-4 |
| `docs/research/E2E_TEST_SPECIFICATION.md` | hiện hành | Đặc tả từng bước các kịch bản E2E-01…E2E-38 (T5.27; nhóm R E2E-26…38 của Epic 6D-C): dữ liệu thử, bước, quan sát kỳ vọng, minh chứng, truy vết |
| `docs/research/DATASET_SCHEMA_SPECIFICATION.md` | hiện hành | Cấu trúc dataset và Evidence Pack |
| `docs/research/PREREGISTRATION_RISK_ADJUSTED.md` | hiện hành | Đăng ký trước đánh giá hiệu quả `RiskAdjusted` trên tập kiểm tra khách sạn (Epic 6D-C, T11, P6-93): dữ liệu và SHA-256, nhóm so sánh, chỉ số G-B/C/D, luật kết luận viết thành điều kiện, lưới 12 bộ tham số và luật chọn với kết quả hai dải, script mở tập kiểm tra một lần và mã băm, bảng độ nhạy `HalfLifeDays`; không sửa sau khi mở tập kiểm tra (T12) |
| `docs/research/RESEARCH_THESIS_DEFENSE.md` | lịch sử | Định hướng Khóa luận ban đầu (khung ATDA), ảnh chụp 13/11/2026. Thay thế: `docs/planning/PROPOSAL_KHOA_LUAN.md` |
| `docs/research/RESEARCH_PROBLEM_BACKLOG.md` | lịch sử | Khảo sát tiền đề trước khi khóa phạm vi, ảnh chụp 27/09/2026. Thay thế: `docs/planning/PROPOSAL_DO_AN_2.md` |
| `src/Shared.DecisionContractSDK/README.md` | hiện hành | Giới thiệu SDK `Shared.DecisionContractSDK`; chỉ để đóng gói vào NuGet (`PackageReadmeFile`), không phải tài liệu của repo |

### Cách kiểm

Từ gốc repo:

```bash
python tools/docs/check_docs.py
```

Lệnh thoát 0 khi cả ba mã đạt, ngược lại liệt kê từng vấn đề kèm đường dẫn và số dòng:

- **DOC-1:** mọi file dưới `docs/` và mọi `README.md` / `CLAUDE.md` có đúng một dòng trong bảng trên (thư mục `spec/`, `evidence/`, `data/` không thuộc phạm vi kiểm); dòng không trỏ tới file không tồn tại; file `lịch sử` dạng `.md` mở đầu bằng banner.
- **DOC-2:** tài liệu `hiện hành` không nhắc những thứ đã gỡ khỏi repo như đang dùng. Dòng nói về quá khứ hoặc điều cấm (ví dụ "đã gỡ", "không còn", "cấm") không bị tính.
- **DOC-3:** link nội bộ và anchor trong mọi file `.md` đều trỏ tới nơi tồn tại (link ra ngoài repo và `http` được bỏ qua, chỉ đếm; các link tới tài liệu workspace ở repo SmashCourt-BE nói trên thuộc loại này).

Không có cơ chế bỏ qua từng dòng: khi báo lỗi, sửa câu cho đúng hiện trạng hoặc phân loại lại file, không chèn từ khóa để lọt kiểm tra. Khi thêm tài liệu mới, thêm luôn một dòng vào bảng kiểm kê; repo chỉ giữ một README (file này) cùng README đóng gói NuGet của SDK, mô tả của thư mục con viết vào tài liệu sở hữu thay vì thêm README. Bộ kiểm này chạy trong CI và ở bước (a) của evaluator (`tools/evaluation/evaluator/steps/tests_step.py` chạy nó trên bản sao `/work`), nên tài liệu không được link tới file bị loại khỏi bản sao (`.env*`, `appsettings.Development.json`, `evidence/`, `logs/`).

## Trạng thái dự án

| Giai đoạn | Trạng thái |
| :--- | :--- |
| Phase 1–4: contract v1 | Xong; v1 đã gỡ (tra lại qua tag `phase4-baseline`) |
| Phase 5: contract v2, kiểm thử trên hạ tầng thật, chế độ đánh giá | Gate M5 đạt 18/10/2026; contract v2.0.0 đóng băng 11/10/2026, sau đó thay bằng v3.0.0 (xem dòng Epic 6D) |
| Epic 6D: contract v3 (lịch sử khách có ngày, `riskAssessment`), strategy cọc theo rủi ro | Contract v3.0.0 thay hẳn v2 ngày 12/12/2026 (P6-89); `RiskAdjustedDecisionStrategy` 1.0.0 chạy shadow rồi lên PRIMARY cho khách có thiệt hại trên bản deploy ([ADR-015](docs/architecture/adr/ADR-015-risk-adjusted-strategy.md)) |
| Phase 6: tích hợp cọc vào SmashCourt (BE, FE), DevOps, đo hiệu năng | Xong 19/12/2026: BE và FE trên `master`, TADSS `develop` trên bản deploy; mọi quyết định ở [spec Phase 6](spec/PHASE6_DESIGN_SPEC.md), kết quả đo ở [PERFORMANCE_REPORT](docs/report/PERFORMANCE_REPORT.md) |

Lịch trình và gate: [MASTER_EXECUTION_PLAN](docs/planning/MASTER_EXECUTION_PLAN.md).

## Quy ước đóng góp

- Nhánh làm việc `develop`; commit theo [Conventional Commits](https://www.conventionalcommits.org/) (`feat:`, `fix:`, `docs:`, `test:`, `refactor:`, `chore:`).
- Trước khi push: build `--warnaserror` đạt 0 warning, toàn bộ test xanh; sửa tài liệu thì chạy `python tools/docs/check_docs.py`.
- Không sửa `docs/contracts/baseline_public_api.txt`, `openapi-v3.yaml`, `schemas/v3/` để test xanh: đổi public API là một phiên bản lớn mới.
- Không commit bí mật (`appsettings.Development.json`, `.env`); thêm hoặc đổi cấu hình thì cập nhật CONFIGURATION_REFERENCE trong cùng đợt.

Quy ước chi tiết cho người làm việc trong repo: [CLAUDE.md](CLAUDE.md).

## Giấy phép

Phát triển cho mục đích học thuật trong khuôn khổ Đồ án 2 (và mở rộng cho Khóa luận tốt nghiệp).
