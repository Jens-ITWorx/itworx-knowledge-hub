using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIngestionProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ingestion_proposals",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    submitted_by_user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    manifest = table.Column<string>(type: "text", nullable: false),
                    idempotency_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    analysis = table.Column<string>(type: "text", nullable: true),
                    reviewer_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    revision_number = table.Column<long>(type: "bigint", nullable: false),
                    approved_revision_number = table.Column<long>(type: "bigint", nullable: true),
                    approved_by_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    retry_count = table.Column<int>(type: "integer", nullable: false),
                    max_publish_retries = table.Column<int>(type: "integer", nullable: false),
                    failed_processing_stage = table.Column<short>(type: "smallint", nullable: true),
                    failed_lifecycle_status = table.Column<short>(type: "smallint", nullable: true),
                    failure_error_type = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: true),
                    failure_message = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_retry_eligible = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ingestion_proposals", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "ingestion_proposal_revisions",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    revision_number = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<short>(type: "smallint", nullable: false),
                    operation = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    actor_id = table.Column<Guid>(type: "uuid", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    manifest = table.Column<string>(type: "text", nullable: false),
                    analysis = table.Column<string>(type: "text", nullable: true),
                    reviewer_comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    failed_lifecycle_status = table.Column<short>(type: "smallint", nullable: true),
                    failed_processing_stage = table.Column<short>(type: "smallint", nullable: true),
                    failure_error_type = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: true),
                    failure_message = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                    is_retry_eligible = table.Column<bool>(type: "boolean", nullable: false),
                    ingestion_proposal_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ingestion_proposal_revisions", x => x.id);
                    table.ForeignKey(
                        name: "fk_ingestion_proposal_revisions_ingestion_proposals_ingestion_",
                        column: x => x.ingestion_proposal_id,
                        principalTable: "ingestion_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ingestion_proposal_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    file_name = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: false),
                    mime_type = table.Column<string>(type: "character varying(127)", unicode: false, maxLength: 127, nullable: false),
                    byte_size = table.Column<long>(type: "bigint", nullable: false),
                    digest_sha256 = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    scan_result = table.Column<string>(type: "character varying(64)", unicode: false, maxLength: 64, nullable: false),
                    attachment_reference_id = table.Column<Guid>(type: "uuid", nullable: false),
                    ingestion_proposal_id = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ingestion_proposal_sources", x => x.id);
                    table.ForeignKey(
                        name: "fk_ingestion_proposal_sources_ingestion_proposals_ingestion_pr",
                        column: x => x.ingestion_proposal_id,
                        principalTable: "ingestion_proposals",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_ingestion_proposal_revisions_ingestion_proposal_id_revision",
                table: "ingestion_proposal_revisions",
                columns: new[] { "ingestion_proposal_id", "revision_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_ingestion_proposal_sources_ingestion_proposal_id_digest_sha",
                table: "ingestion_proposal_sources",
                columns: new[] { "ingestion_proposal_id", "digest_sha256" });

            migrationBuilder.CreateIndex(
                name: "ix_ingestion_proposals_workspace_id_idempotency_key",
                table: "ingestion_proposals",
                columns: new[] { "workspace_id", "idempotency_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ingestion_proposal_revisions");

            migrationBuilder.DropTable(
                name: "ingestion_proposal_sources");

            migrationBuilder.DropTable(
                name: "ingestion_proposals");
        }
    }
}
