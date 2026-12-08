using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBranchOperationsAndSyncRetry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "consecutive_failures",
                table: "git_document_sources",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "branch_operations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    root_page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    root_title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    target_status = table.Column<short>(type: "smallint", nullable: true),
                    labels = table.Column<string[]>(type: "text[]", nullable: false),
                    affected_page_count = table.Column<int>(type: "integer", nullable: false),
                    skipped_page_count = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    undone_by = table.Column<Guid>(type: "uuid", nullable: true),
                    undone_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_branch_operations", x => x.id);
                    table.ForeignKey(
                        name: "fk_branch_operations_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_branch_operations_users_undone_by",
                        column: x => x.undone_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_branch_operations_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "branch_operation_items",
                columns: table => new
                {
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status_before = table.Column<short>(type: "smallint", nullable: false),
                    status_after = table.Column<short>(type: "smallint", nullable: true),
                    revision_after = table.Column<long>(type: "bigint", nullable: true),
                    tags_before = table.Column<string[]>(type: "text[]", nullable: false),
                    tags_after = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_branch_operation_items", x => new { x.operation_id, x.page_id });
                    table.ForeignKey(
                        name: "fk_branch_operation_items_branch_operations_operation_id",
                        column: x => x.operation_id,
                        principalTable: "branch_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_branch_operation_items_pages_page_id",
                        column: x => x.page_id,
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_branch_operation_items_page_id",
                table: "branch_operation_items",
                column: "page_id");

            migrationBuilder.CreateIndex(
                name: "ix_branch_operations_created_by",
                table: "branch_operations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_branch_operations_undone_by",
                table: "branch_operations",
                column: "undone_by");

            migrationBuilder.CreateIndex(
                name: "ix_branch_operations_workspace_id_created_at",
                table: "branch_operations",
                columns: new[] { "workspace_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "branch_operation_items");

            migrationBuilder.DropTable(
                name: "branch_operations");

            migrationBuilder.DropColumn(
                name: "consecutive_failures",
                table: "git_document_sources");
        }
    }
}
