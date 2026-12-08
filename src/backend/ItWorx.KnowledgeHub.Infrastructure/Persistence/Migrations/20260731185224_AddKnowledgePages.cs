using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgePages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "drafts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    draft_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    base_revision_number = table.Column<long>(type: "bigint", nullable: true),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    markdown = table.Column<string>(type: "text", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_drafts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "page_links",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_revision_number = table.Column<long>(type: "bigint", nullable: false),
                    occurrence_index = table.Column<int>(type: "integer", nullable: false),
                    target_text = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    display_label = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    target_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    resolution_state = table.Column<short>(type: "smallint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_page_links", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "page_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<long>(type: "bigint", nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    slug = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    markdown = table.Column<string>(type: "text", nullable: false),
                    parent_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_key = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    document_type = table.Column<short>(type: "smallint", nullable: false),
                    document_status = table.Column<short>(type: "smallint", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    authored_by = table.Column<Guid>(type: "uuid", nullable: true),
                    change_summary = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_page_revisions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "pages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    parent_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    sort_key = table.Column<string>(type: "character varying(12)", maxLength: 12, nullable: false),
                    title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    slug = table.Column<string>(type: "character varying(320)", maxLength: 320, nullable: false),
                    markdown = table.Column<string>(type: "text", nullable: false),
                    document_type = table.Column<short>(type: "smallint", nullable: false),
                    document_status = table.Column<short>(type: "smallint", nullable: false),
                    current_revision_number = table.Column<long>(type: "bigint", nullable: false),
                    content_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    trashed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    purge_after = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_pages", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_drafts_expires_at",
                table: "drafts",
                column: "expires_at");

            migrationBuilder.CreateIndex(
                name: "ix_drafts_workspace_id_user_id_draft_key",
                table: "drafts",
                columns: new[] { "workspace_id", "user_id", "draft_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_page_links_source_page_id_occurrence_index",
                table: "page_links",
                columns: new[] { "source_page_id", "occurrence_index" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_page_links_target_page_id",
                table: "page_links",
                column: "target_page_id");

            migrationBuilder.CreateIndex(
                name: "ix_page_revisions_created_at",
                table: "page_revisions",
                column: "created_at");

            migrationBuilder.CreateIndex(
                name: "ix_page_revisions_page_id_revision_number",
                table: "page_revisions",
                columns: new[] { "page_id", "revision_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_pages_workspace_id_parent_page_id_sort_key_id",
                table: "pages",
                columns: new[] { "workspace_id", "parent_page_id", "sort_key", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_pages_workspace_id_slug",
                table: "pages",
                columns: new[] { "workspace_id", "slug" });

            migrationBuilder.CreateIndex(
                name: "ix_pages_workspace_id_title",
                table: "pages",
                columns: new[] { "workspace_id", "title" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "drafts");

            migrationBuilder.DropTable(
                name: "page_links");

            migrationBuilder.DropTable(
                name: "page_revisions");

            migrationBuilder.DropTable(
                name: "pages");
        }
    }
}
