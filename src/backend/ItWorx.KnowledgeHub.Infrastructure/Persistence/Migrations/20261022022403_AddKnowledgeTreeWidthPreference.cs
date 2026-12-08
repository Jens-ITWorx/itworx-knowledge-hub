using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeTreeWidthPreference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing preference rows get the product default (340 px), never 0,
            // which the application would reject as outside 260-500.
            migrationBuilder.AddColumn<int>(
                name: "knowledge_tree_width",
                table: "user_preferences",
                type: "integer",
                nullable: false,
                defaultValue: 340);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "knowledge_tree_width",
                table: "user_preferences");
        }
    }
}
