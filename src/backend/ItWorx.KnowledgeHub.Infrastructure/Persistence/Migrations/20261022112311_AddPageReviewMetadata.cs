using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddPageReviewMetadata : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "reviewed_at",
                table: "pages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "reviewed_by",
                table: "pages",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "reviewed_revision_number",
                table: "pages",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "reviewed_at",
                table: "pages");

            migrationBuilder.DropColumn(
                name: "reviewed_by",
                table: "pages");

            migrationBuilder.DropColumn(
                name: "reviewed_revision_number",
                table: "pages");
        }
    }
}
