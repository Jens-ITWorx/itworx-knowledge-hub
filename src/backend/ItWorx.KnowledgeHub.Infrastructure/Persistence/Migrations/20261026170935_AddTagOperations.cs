using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddTagOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tag_operations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    kind = table.Column<short>(type: "smallint", nullable: false),
                    source_tags = table.Column<string[]>(type: "text[]", nullable: false),
                    target_tag = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    affected_page_count = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    undone_by = table.Column<Guid>(type: "uuid", nullable: true),
                    undone_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tag_operations", x => x.id);
                    table.ForeignKey(
                        name: "fk_tag_operations_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tag_operations_users_undone_by",
                        column: x => x.undone_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_tag_operations_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tag_operation_items",
                columns: table => new
                {
                    operation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tags_before = table.Column<string[]>(type: "text[]", nullable: false),
                    tags_after = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_tag_operation_items", x => new { x.operation_id, x.page_id });
                    table.ForeignKey(
                        name: "fk_tag_operation_items_pages_page_id",
                        column: x => x.page_id,
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_tag_operation_items_tag_operations_operation_id",
                        column: x => x.operation_id,
                        principalTable: "tag_operations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_tag_operation_items_page_id",
                table: "tag_operation_items",
                column: "page_id");

            migrationBuilder.CreateIndex(
                name: "ix_tag_operations_created_by",
                table: "tag_operations",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_tag_operations_undone_by",
                table: "tag_operations",
                column: "undone_by");

            migrationBuilder.CreateIndex(
                name: "ix_tag_operations_workspace_id_created_at",
                table: "tag_operations",
                columns: new[] { "workspace_id", "created_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tag_operation_items");

            migrationBuilder.DropTable(
                name: "tag_operations");
        }
    }
}
