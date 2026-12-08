using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class ExtendDraftMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "change_summary",
                table: "drafts",
                type: "character varying(1000)",
                maxLength: 1000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "document_status",
                table: "drafts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "document_type",
                table: "drafts",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<string[]>(
                name: "tags",
                table: "drafts",
                type: "text[]",
                nullable: false,
                defaultValue: Array.Empty<string>());
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "change_summary",
                table: "drafts");

            migrationBuilder.DropColumn(
                name: "document_status",
                table: "drafts");

            migrationBuilder.DropColumn(
                name: "document_type",
                table: "drafts");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "drafts");
        }
    }
}
