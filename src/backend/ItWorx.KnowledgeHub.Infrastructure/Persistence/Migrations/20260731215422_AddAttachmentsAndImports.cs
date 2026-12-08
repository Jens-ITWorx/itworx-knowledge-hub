using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAttachmentsAndImports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attachment_blobs",
                columns: table => new
                {
                    sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    byte_length = table.Column<long>(type: "bigint", nullable: false),
                    detected_media_type = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    delivery_policy = table.Column<short>(type: "smallint", nullable: false),
                    storage_state = table.Column<short>(type: "smallint", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    verified_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment_blobs", x => x.sha256);
                });

            migrationBuilder.CreateTable(
                name: "import_items",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    import_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_identity = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    source_kind = table.Column<short>(type: "smallint", nullable: false),
                    source_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    diagnostic = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    target_page_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_items", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_jobs",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    adapter_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source_fingerprint_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    plan_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    discovered_count = table.Column<int>(type: "integer", nullable: false),
                    planned_count = table.Column<int>(type: "integer", nullable: false),
                    imported_count = table.Column<int>(type: "integer", nullable: false),
                    skipped_count = table.Column<int>(type: "integer", nullable: false),
                    failed_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_jobs", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "import_provenance",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    import_job_id = table.Column<Guid>(type: "uuid", nullable: false),
                    import_item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_entity_type = table.Column<short>(type: "smallint", nullable: false),
                    target_entity_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_import_provenance", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "attachment_references",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    blob_sha256 = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    original_filename = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    description = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    alt_text = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    caption = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    uploaded_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    trashed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment_references", x => x.id);
                    table.ForeignKey(
                        name: "fk_attachment_references_attachment_blobs_blob_sha256",
                        column: x => x.blob_sha256,
                        principalTable: "attachment_blobs",
                        principalColumn: "sha256",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "attachment_usages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    attachment_reference_id = table.Column<Guid>(type: "uuid", nullable: false),
                    page_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attachment_usages", x => x.id);
                    table.CheckConstraint("ck_attachment_usages_exactly_one_owner", "page_id IS NOT NULL");
                    table.ForeignKey(
                        name: "fk_attachment_usages_attachment_references_attachment_referenc",
                        column: x => x.attachment_reference_id,
                        principalTable: "attachment_references",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attachment_references_blob_sha256",
                table: "attachment_references",
                column: "blob_sha256");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_references_workspace_id_blob_sha256",
                table: "attachment_references",
                columns: new[] { "workspace_id", "blob_sha256" });

            migrationBuilder.CreateIndex(
                name: "ix_attachment_usages_attachment_reference_id",
                table: "attachment_usages",
                column: "attachment_reference_id");

            migrationBuilder.CreateIndex(
                name: "ix_attachment_usages_page_id",
                table: "attachment_usages",
                column: "page_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_items_import_job_id_source_identity",
                table: "import_items",
                columns: new[] { "import_job_id", "source_identity" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_import_jobs_workspace_id_idempotency_key",
                table: "import_jobs",
                columns: new[] { "workspace_id", "idempotency_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_import_provenance_import_job_id",
                table: "import_provenance",
                column: "import_job_id");

            migrationBuilder.CreateIndex(
                name: "ix_import_provenance_target_entity_type_target_entity_id",
                table: "import_provenance",
                columns: new[] { "target_entity_type", "target_entity_id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "attachment_usages");

            migrationBuilder.DropTable(
                name: "import_items");

            migrationBuilder.DropTable(
                name: "import_jobs");

            migrationBuilder.DropTable(
                name: "import_provenance");

            migrationBuilder.DropTable(
                name: "attachment_references");

            migrationBuilder.DropTable(
                name: "attachment_blobs");
        }
    }
}
