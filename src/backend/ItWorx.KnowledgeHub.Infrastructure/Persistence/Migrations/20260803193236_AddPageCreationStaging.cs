using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPageCreationStaging : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.AddColumn<Guid>(
                name: "staging_session_id",
                table: "attachment_usages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "page_creation_sessions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    committed_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_page_creation_sessions", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachment_usages_staging_session_id",
                table: "attachment_usages",
                column: "staging_session_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "(page_id IS NOT NULL) <> (staging_session_id IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "ix_page_creation_sessions_expires_at",
                table: "page_creation_sessions",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_page_creation_sessions_workspace_id_status",
                table: "page_creation_sessions",
                columns: new[] { "workspace_id", "status" });

            migrationBuilder.AddForeignKey(
                name: "fk_attachment_usages_page_creation_sessions_staging_session_id",
                table: "attachment_usages",
                column: "staging_session_id",
                principalTable: "page_creation_sessions",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_attachment_usages_page_creation_sessions_staging_session_id",
                table: "attachment_usages");

            migrationBuilder.DropTable(
                name: "page_creation_sessions");

            migrationBuilder.DropIndex(
                name: "ix_attachment_usages_staging_session_id",
                table: "attachment_usages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.DropColumn(
                name: "staging_session_id",
                table: "attachment_usages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "page_id IS NOT NULL");
        }
    }
}
