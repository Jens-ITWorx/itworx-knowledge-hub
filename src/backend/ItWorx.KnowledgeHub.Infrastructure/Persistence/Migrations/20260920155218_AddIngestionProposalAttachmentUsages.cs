using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIngestionProposalAttachmentUsages : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.AddColumn<Guid>(
                name: "ingestion_proposal_id",
                table: "attachment_usages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_attachment_usages_ingestion_proposal_id",
                table: "attachment_usages",
                column: "ingestion_proposal_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "((page_id IS NOT NULL)::integer + (staging_session_id IS NOT NULL)::integer + (ingestion_proposal_id IS NOT NULL)::integer) = 1");

            migrationBuilder.AddForeignKey(
                name: "fk_attachment_usages_ingestion_proposals_ingestion_proposal_id",
                table: "attachment_usages",
                column: "ingestion_proposal_id",
                principalTable: "ingestion_proposals",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_attachment_usages_ingestion_proposals_ingestion_proposal_id",
                table: "attachment_usages");

            migrationBuilder.DropIndex(
                name: "ix_attachment_usages_ingestion_proposal_id",
                table: "attachment_usages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.DropColumn(
                name: "ingestion_proposal_id",
                table: "attachment_usages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "(page_id IS NOT NULL) <> (staging_session_id IS NOT NULL)");
        }
    }
}
