using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddInfrastructureServicesDetectedNameIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_services_workspace_id_detected_name_id",
                table: "infrastructure_services",
                columns: new[] { "workspace_id", "detected_name", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_infrastructure_services_workspace_id_detected_name_id",
                table: "infrastructure_services");
        }
    }
}
