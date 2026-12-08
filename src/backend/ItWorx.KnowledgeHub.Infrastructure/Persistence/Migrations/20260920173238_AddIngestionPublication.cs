using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIngestionPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "publication_document_status",
                table: "ingestion_proposals",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "publication_document_type",
                table: "ingestion_proposals",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "publication_expected_target_etag",
                table: "ingestion_proposals",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "publication_idempotency_key",
                table: "ingestion_proposals",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "publication_markdown",
                table: "ingestion_proposals",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "publication_mutation_kind",
                table: "ingestion_proposals",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "publication_parent_page_id",
                table: "ingestion_proposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "publication_target_page_id",
                table: "ingestion_proposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "publication_title",
                table: "ingestion_proposals",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "published_page_id",
                table: "ingestion_proposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "published_page_revision_number",
                table: "ingestion_proposals",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "publication_document_status",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_document_type",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_expected_target_etag",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_idempotency_key",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_markdown",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_mutation_kind",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_parent_page_id",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_target_page_id",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "publication_title",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "published_page_id",
                table: "ingestion_proposals");

            migrationBuilder.DropColumn(
                name: "published_page_revision_number",
                table: "ingestion_proposals");
        }
    }
}
