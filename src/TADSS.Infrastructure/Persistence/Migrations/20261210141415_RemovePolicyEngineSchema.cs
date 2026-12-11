using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TADSS.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Gỡ phần schema của bộ máy chính sách dạng dữ liệu: bảng <c>policy_sets</c> (kèm hai trigger chỉ ghi thêm) và năm cột nguồn gốc của
    /// <c>decision_executions</c>. Quyết định do strategy C# ra nên không cột nào trong số này còn được ghi. <c>Down</c> dựng lại đúng schema cũ
    /// (dữ liệu của các cột và bảng đã bỏ không khôi phục được; muốn giữ thì sao lưu trước khi áp).
    /// </summary>
    public partial class RemovePolicyEngineSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // 1. Khóa ngoại trước, rồi bảng (DROP TABLE kéo theo trg_ps_*; hàm reject_mutation() vẫn thuộc DecisionPersistenceV2)
            migrationBuilder.DropForeignKey(
                name: "fk_decision_executions_policy_set_id",
                schema: "tadss",
                table: "decision_executions");

            migrationBuilder.DropTable(
                name: "policy_sets",
                schema: "tadss");

            // 2. Ràng buộc nhánh thí nghiệm, rồi năm cột nguồn gốc
            migrationBuilder.DropCheckConstraint(
                name: "ck_de_experiment",
                schema: "tadss",
                table: "decision_executions");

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

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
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

            migrationBuilder.Sql(@"
CREATE TRIGGER trg_ps_append_only BEFORE UPDATE OR DELETE ON tadss.policy_sets
    FOR EACH ROW EXECUTE FUNCTION tadss.reject_mutation();
CREATE TRIGGER trg_ps_no_truncate BEFORE TRUNCATE ON tadss.policy_sets
    FOR EACH STATEMENT EXECUTE FUNCTION tadss.reject_mutation();");

            migrationBuilder.AddCheckConstraint(
                name: "ck_de_experiment",
                schema: "tadss",
                table: "decision_executions",
                sql: "(experiment_id IS NULL) = (arm IS NULL) AND (experiment_id IS NULL OR policy_set_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "uq_policy_sets_content_sha256",
                schema: "tadss",
                table: "policy_sets",
                column: "content_sha256",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "fk_decision_executions_policy_set_id",
                schema: "tadss",
                table: "decision_executions",
                column: "policy_set_id",
                principalSchema: "tadss",
                principalTable: "policy_sets",
                principalColumn: "id");
        }
    }
}
