using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TADSS.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Epic 6D đợt A (Task 7): bảng <c>policy_sets</c> lưu nguyên văn bộ chính sách đã nạp (append-only, unique theo băm nội dung)
    /// và năm cột nguồn gốc null được trên <c>decision_executions</c> (<c>policy_set_id</c> có khóa ngoại tới <c>policy_sets</c>;
    /// <c>risk_table_id</c> chưa có khóa ngoại, thêm ở đợt B). Thêm cột null được không ghi lại dòng cũ nên không chạm trigger
    /// append-only của <c>decision_executions</c>. Mã sinh tự động được chỉnh tay: thứ tự tạo bảng trước cột, và phần SQL trigger
    /// dùng lại hàm <c>tadss.reject_mutation()</c> của <c>DecisionPersistenceV2</c>.
    /// </summary>
    public partial class PolicySetsAndDecisionProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Bảng bộ chính sách
            migrationBuilder.CreateTable(
                name: "policy_sets",
                schema: "tadss",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false, defaultValueSql: "gen_random_uuid()"),
                    set_version = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    content_sha256 = table.Column<string>(type: "character(64)", fixedLength: true, maxLength: 64, nullable: false),
                    content = table.Column<string>(type: "jsonb", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_policy_sets", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "uq_policy_sets_content_sha256",
                schema: "tadss",
                table: "policy_sets",
                column: "content_sha256",
                unique: true);

            // 2. Trigger append-only (B.4) cho policy_sets, cùng hàm với ba bảng audit
            migrationBuilder.Sql(@"
CREATE TRIGGER trg_ps_append_only BEFORE UPDATE OR DELETE ON tadss.policy_sets
    FOR EACH ROW EXECUTE FUNCTION tadss.reject_mutation();
CREATE TRIGGER trg_ps_no_truncate BEFORE TRUNCATE ON tadss.policy_sets
    FOR EACH STATEMENT EXECUTE FUNCTION tadss.reject_mutation();");

            // 3. Năm cột nguồn gốc của quyết định (đều null được: bản ghi trước 6D giữ nguyên)
            migrationBuilder.AddColumn<string>(
                name: "arm",
                schema: "tadss",
                table: "decision_executions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "experiment_id",
                schema: "tadss",
                table: "decision_executions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "policy_set_id",
                schema: "tadss",
                table: "decision_executions",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "risk_fallback_reason",
                schema: "tadss",
                table: "decision_executions",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "risk_table_id",
                schema: "tadss",
                table: "decision_executions",
                type: "uuid",
                nullable: true);

            // 4. Khóa ngoại tới policy_sets (không index: policy_sets không bao giờ bị xóa, xem TadssDbContext.ConfigureConventions)
            migrationBuilder.AddForeignKey(
                name: "fk_decision_executions_policy_set_id",
                schema: "tadss",
                table: "decision_executions",
                column: "policy_set_id",
                principalSchema: "tadss",
                principalTable: "policy_sets",
                principalColumn: "id");

            // 5. Nhánh đi cùng mã thí nghiệm; thí nghiệm chỉ có trong một bộ chính sách
            migrationBuilder.AddCheckConstraint(
                name: "ck_de_experiment",
                schema: "tadss",
                table: "decision_executions",
                sql: "(experiment_id IS NULL) = (arm IS NULL) AND (experiment_id IS NULL OR policy_set_id IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_de_experiment",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropForeignKey(
                name: "fk_decision_executions_policy_set_id",
                schema: "tadss",
                table: "decision_executions");

            // DROP TABLE kéo theo hai trigger trg_ps_*; hàm reject_mutation() vẫn thuộc DecisionPersistenceV2
            migrationBuilder.DropTable(
                name: "policy_sets",
                schema: "tadss");

            migrationBuilder.DropColumn(
                name: "arm",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropColumn(
                name: "experiment_id",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropColumn(
                name: "policy_set_id",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropColumn(
                name: "risk_fallback_reason",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropColumn(
                name: "risk_table_id",
                schema: "tadss",
                table: "decision_executions");
        }
    }
}
