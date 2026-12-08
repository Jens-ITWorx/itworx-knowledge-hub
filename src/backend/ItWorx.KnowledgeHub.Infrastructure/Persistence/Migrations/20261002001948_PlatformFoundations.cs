using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PlatformFoundations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_sources",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    display_name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    enabled = table.Column<bool>(type: "boolean", nullable: false),
                    expected_interval_hours = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_attempt_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_success_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    last_failure_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    data_observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    record_count = table.Column<long>(type: "bigint", nullable: true),
                    last_error_code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    last_correlation_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_sources", x => x.id);
                    table.ForeignKey(
                        name: "fk_data_sources_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "platform_settings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    primary_locale = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    time_zone = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ingestion_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    maximum_source_count = table.Column<int>(type: "integer", nullable: false),
                    maximum_source_bytes = table.Column<long>(type: "bigint", nullable: false),
                    failed_retry_limit = table.Column<int>(type: "integer", nullable: false),
                    backup_expected_interval_hours = table.Column<int>(type: "integer", nullable: false),
                    backup_schedule_description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    backup_daily_retention_count = table.Column<int>(type: "integer", nullable: false),
                    backup_weekly_retention_count = table.Column<int>(type: "integer", nullable: false),
                    backup_monthly_retention_count = table.Column<int>(type: "integer", nullable: false),
                    protected_backup_count = table.Column<int>(type: "integer", nullable: false),
                    restore_verification_max_age_days = table.Column<int>(type: "integer", nullable: false),
                    inventory_warning_after_hours = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_platform_settings", x => x.id);
                    table.CheckConstraint("ck_platform_settings_backup_expectation", "backup_expected_interval_hours BETWEEN 1 AND 8760 AND backup_daily_retention_count BETWEEN 1 AND 365 AND backup_weekly_retention_count BETWEEN 1 AND 104 AND backup_monthly_retention_count BETWEEN 1 AND 120 AND protected_backup_count BETWEEN 1 AND 100 AND restore_verification_max_age_days BETWEEN 1 AND 365");
                    table.CheckConstraint("ck_platform_settings_inventory_freshness", "inventory_warning_after_hours BETWEEN 1 AND 8760");
                    table.CheckConstraint("ck_platform_settings_retry_limit", "failed_retry_limit BETWEEN 1 AND 3");
                    table.CheckConstraint("ck_platform_settings_singleton", "\"id\" = '00000000-0000-0000-0000-000000000002'");
                    table.CheckConstraint("ck_platform_settings_source_bytes", "maximum_source_bytes BETWEEN 1 AND 104857600");
                    table.CheckConstraint("ck_platform_settings_source_count", "maximum_source_count BETWEEN 1 AND 20");
                });

            migrationBuilder.CreateTable(
                name: "user_preferences",
                columns: table => new
                {
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    theme = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    density = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    primary_navigation_collapsed = table.Column<bool>(type: "boolean", nullable: false),
                    context_panel_open = table.Column<bool>(type: "boolean", nullable: false),
                    navigation_order = table.Column<string[]>(type: "text[]", nullable: false),
                    dashboard_widget_order = table.Column<string[]>(type: "text[]", nullable: false),
                    hidden_dashboard_widgets = table.Column<string[]>(type: "text[]", nullable: false),
                    default_landing_page = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    catalog_view = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    context_panel_width = table.Column<int>(type: "integer", nullable: false),
                    navigation_width = table.Column<int>(type: "integer", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_user_preferences", x => new { x.workspace_id, x.user_id });
                    table.ForeignKey(
                        name: "fk_user_preferences_users_user_id",
                        column: x => x.user_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_user_preferences_workspaces_workspace_id",
                        column: x => x.workspace_id,
                        principalTable: "workspaces",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_data_sources_workspace_id_source_key",
                table: "data_sources",
                columns: new[] { "workspace_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_user_preferences_user_id",
                table: "user_preferences",
                column: "user_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_sources");

            migrationBuilder.DropTable(
                name: "platform_settings");

            migrationBuilder.DropTable(
                name: "user_preferences");
        }
    }
}
