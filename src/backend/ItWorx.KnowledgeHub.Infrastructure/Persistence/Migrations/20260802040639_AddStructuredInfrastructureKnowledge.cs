using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddStructuredInfrastructureKnowledge : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "backup_coverages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    method = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    schedule = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    last_successful_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    restore_tested = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_backup_coverages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "deployment_references",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    repository_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    commit = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    image_reference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    image_digest = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    deployed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_deployment_references", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "health_observations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<short>(type: "smallint", nullable: false),
                    check_kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    response_time_milliseconds = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_health_observations", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_databases",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    engine = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    version = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    host = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    port = table.Column<int>(type: "integer", nullable: true),
                    host_port_published = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_infrastructure_databases", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_editorial_profiles",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<short>(type: "smallint", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    display_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    summary = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    category = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    purpose = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    project_id = table.Column<Guid>(type: "uuid", nullable: true),
                    repository_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    live_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    backup_status = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    monitoring_url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    maintenance_notes = table.Column<string>(type: "text", nullable: false),
                    known_risks = table.Column<string>(type: "text", nullable: false),
                    update_procedure = table.Column<string>(type: "text", nullable: false),
                    rollback_procedure = table.Column<string>(type: "text", nullable: false),
                    tags = table.Column<string[]>(type: "text[]", nullable: false),
                    is_favorite = table.Column<bool>(type: "boolean", nullable: false),
                    is_hidden = table.Column<bool>(type: "boolean", nullable: false),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_infrastructure_editorial_profiles", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_endpoints",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    scheme = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    host = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    published_port = table.Column<int>(type: "integer", nullable: true),
                    target_port = table.Column<int>(type: "integer", nullable: true),
                    url = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    is_public = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_infrastructure_endpoints", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_hosts",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    hostname = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    operating_system = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    kernel_version = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    architecture = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    logical_cpu_count = table.Column<int>(type: "integer", nullable: false),
                    total_memory_bytes = table.Column<long>(type: "bigint", nullable: false),
                    presence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_infrastructure_hosts", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_manual_overrides",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<short>(type: "smallint", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    field_name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    value_json = table.Column<string>(type: "jsonb", nullable: false),
                    reason = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_infrastructure_manual_overrides", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_networks",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    driver = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    scope = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    @internal = table.Column<bool>(name: "internal", type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_infrastructure_networks", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_services",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    host_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    detected_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    runtime_kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    runtime_status = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    health = table.Column<short>(type: "smallint", nullable: false),
                    image_reference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    image_digest = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    runtime_user = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    read_only_root_filesystem = table.Column<bool>(type: "boolean", nullable: false),
                    no_new_privileges = table.Column<bool>(type: "boolean", nullable: false),
                    privileged = table.Column<bool>(type: "boolean", nullable: false),
                    presence = table.Column<short>(type: "smallint", nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    first_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    last_seen_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_infrastructure_services", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "infrastructure_volumes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    mount_path = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    storage_class = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    read_only = table.Column<bool>(type: "boolean", nullable: false),
                    size_bytes = table.Column<long>(type: "bigint", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_infrastructure_volumes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inventory_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_kind = table.Column<short>(type: "smallint", nullable: false),
                    target_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    change_kind = table.Column<short>(type: "smallint", nullable: false),
                    changed_fields = table.Column<string[]>(type: "text[]", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_changes", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inventory_snapshots",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source_hash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    imported_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    host_count = table.Column<int>(type: "integer", nullable: false),
                    service_count = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inventory_snapshots", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_components",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    runtime_id = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    image_reference = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_components", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "service_dependencies",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    workspace_id = table.Column<Guid>(type: "uuid", nullable: false),
                    service_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    confidence = table.Column<short>(type: "smallint", nullable: false),
                    last_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    observed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    depends_on_service_id = table.Column<Guid>(type: "uuid", nullable: true),
                    depends_on_source_key = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_service_dependencies", x => x.id);
                });

            migrationBuilder.CreateIndex(
                name: "ix_backup_coverages_last_snapshot_id",
                table: "backup_coverages",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_backup_coverages_service_id_source_key",
                table: "backup_coverages",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_deployment_references_last_snapshot_id",
                table: "deployment_references",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_deployment_references_service_id_source_key",
                table: "deployment_references",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_health_observations_last_snapshot_id",
                table: "health_observations",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_health_observations_service_id_source_key",
                table: "health_observations",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_databases_last_snapshot_id",
                table: "infrastructure_databases",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_databases_service_id_source_key",
                table: "infrastructure_databases",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_editorial_profiles_workspace_id_is_favorite",
                table: "infrastructure_editorial_profiles",
                columns: new[] { "workspace_id", "is_favorite" });

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_editorial_profiles_workspace_id_target_kind_",
                table: "infrastructure_editorial_profiles",
                columns: new[] { "workspace_id", "target_kind", "target_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_endpoints_last_snapshot_id",
                table: "infrastructure_endpoints",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_endpoints_service_id_source_key",
                table: "infrastructure_endpoints",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_hosts_workspace_id_presence",
                table: "infrastructure_hosts",
                columns: new[] { "workspace_id", "presence" });

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_hosts_workspace_id_source_key",
                table: "infrastructure_hosts",
                columns: new[] { "workspace_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_manual_overrides_workspace_id_target_kind_ta",
                table: "infrastructure_manual_overrides",
                columns: new[] { "workspace_id", "target_kind", "target_id", "field_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_networks_last_snapshot_id",
                table: "infrastructure_networks",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_networks_service_id_source_key",
                table: "infrastructure_networks",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_services_host_id",
                table: "infrastructure_services",
                column: "host_id");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_services_workspace_id_presence_health",
                table: "infrastructure_services",
                columns: new[] { "workspace_id", "presence", "health" });

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_services_workspace_id_source_key",
                table: "infrastructure_services",
                columns: new[] { "workspace_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_volumes_last_snapshot_id",
                table: "infrastructure_volumes",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_infrastructure_volumes_service_id_source_key",
                table: "infrastructure_volumes",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_inventory_changes_target_kind_target_id",
                table: "inventory_changes",
                columns: new[] { "target_kind", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_changes_workspace_id_snapshot_id",
                table: "inventory_changes",
                columns: new[] { "workspace_id", "snapshot_id" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_snapshots_workspace_id_captured_at",
                table: "inventory_snapshots",
                columns: new[] { "workspace_id", "captured_at" });

            migrationBuilder.CreateIndex(
                name: "ix_inventory_snapshots_workspace_id_source_hash",
                table: "inventory_snapshots",
                columns: new[] { "workspace_id", "source_hash" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_components_last_snapshot_id",
                table: "service_components",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_components_service_id_source_key",
                table: "service_components",
                columns: new[] { "service_id", "source_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_dependencies_depends_on_service_id",
                table: "service_dependencies",
                column: "depends_on_service_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_dependencies_last_snapshot_id",
                table: "service_dependencies",
                column: "last_snapshot_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_dependencies_service_id_source_key",
                table: "service_dependencies",
                columns: new[] { "service_id", "source_key" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "backup_coverages");

            migrationBuilder.DropTable(
                name: "deployment_references");

            migrationBuilder.DropTable(
                name: "health_observations");

            migrationBuilder.DropTable(
                name: "infrastructure_databases");

            migrationBuilder.DropTable(
                name: "infrastructure_editorial_profiles");

            migrationBuilder.DropTable(
                name: "infrastructure_endpoints");

            migrationBuilder.DropTable(
                name: "infrastructure_hosts");

            migrationBuilder.DropTable(
                name: "infrastructure_manual_overrides");

            migrationBuilder.DropTable(
                name: "infrastructure_networks");

            migrationBuilder.DropTable(
                name: "infrastructure_services");

            migrationBuilder.DropTable(
                name: "infrastructure_volumes");

            migrationBuilder.DropTable(
                name: "inventory_changes");

            migrationBuilder.DropTable(
                name: "inventory_snapshots");

            migrationBuilder.DropTable(
                name: "service_components");

            migrationBuilder.DropTable(
                name: "service_dependencies");
        }
    }
}
