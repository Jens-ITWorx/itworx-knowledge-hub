using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddGitDocumentSources : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "git_document_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    repository = table.Column<string>(type: "character varying(201)", maxLength: 201, nullable: false),
                    branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    include_paths = table.Column<string[]>(type: "text[]", nullable: false),
                    root_page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    last_commit_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    last_branch = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    last_synced_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    last_error_code = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: true),
                    last_result_json = table.Column<string>(type: "jsonb", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_git_document_sources", x => x.id);
                    table.ForeignKey(
                        name: "fk_git_document_sources_pages_root_page_id",
                        column: x => x.root_page_id,
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_git_document_sources_users_created_by",
                        column: x => x.created_by,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_git_document_sources_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "git_document_links",
                columns: table => new
                {
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    path = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blob_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    managed_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    commit_sha = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    state = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_git_document_links", x => new { x.source_id, x.path });
                    table.ForeignKey(
                        name: "fk_git_document_links_git_document_sources_source_id",
                        column: x => x.source_id,
                        principalTable: "git_document_sources",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_git_document_links_pages_page_id",
                        column: x => x.page_id,
                        principalTable: "pages",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_git_document_links_page_id",
                table: "git_document_links",
                column: "page_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_git_document_sources_created_by",
                table: "git_document_sources",
                column: "created_by");

            migrationBuilder.CreateIndex(
                name: "ix_git_document_sources_root_page_id",
                table: "git_document_sources",
                column: "root_page_id");

            migrationBuilder.CreateIndex(
                name: "ix_git_document_sources_workspace_id_repository",
                table: "git_document_sources",
                columns: new[] { "workspace_id", "repository" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "git_document_links");

            migrationBuilder.DropTable(
                name: "git_document_sources");
        }
    }
}
