using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectIcons : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.AddColumn<Guid>(
                name: "icon_attachment_reference_id",
                table: "projects",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "project_id",
                table: "attachment_usages",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_projects_icon_attachment_reference_id",
                table: "projects",
                column: "icon_attachment_reference_id",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_attachment_usages_project_id",
                table: "attachment_usages",
                column: "project_id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "((page_id IS NOT NULL)::integer + (staging_session_id IS NOT NULL)::integer + (ingestion_proposal_id IS NOT NULL)::integer + (project_id IS NOT NULL)::integer) = 1");

            migrationBuilder.AddForeignKey(
                name: "fk_attachment_usages_projects_project_id",
                table: "attachment_usages",
                column: "project_id",
                principalTable: "projects",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_projects_attachment_references_icon_attachment_reference_id",
                table: "projects",
                column: "icon_attachment_reference_id",
                principalTable: "attachment_references",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_attachment_usages_projects_project_id",
                table: "attachment_usages");

            migrationBuilder.DropForeignKey(
                name: "fk_projects_attachment_references_icon_attachment_reference_id",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_projects_icon_attachment_reference_id",
                table: "projects");

            migrationBuilder.DropIndex(
                name: "ix_attachment_usages_project_id",
                table: "attachment_usages");

            migrationBuilder.DropCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages");

            migrationBuilder.DropColumn(
                name: "icon_attachment_reference_id",
                table: "projects");

            migrationBuilder.DropColumn(
                name: "project_id",
                table: "attachment_usages");

            migrationBuilder.AddCheckConstraint(
                name: "ck_attachment_usages_exactly_one_owner",
                table: "attachment_usages",
                sql: "((page_id IS NOT NULL)::integer + (staging_session_id IS NOT NULL)::integer + (ingestion_proposal_id IS NOT NULL)::integer) = 1");
        }
    }
}
