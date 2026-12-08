using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ItWorx.KnowledgeHub.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddDiscoveryAndSearch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string[]>(
                name: "tags",
                table: "pages",
                type: "text[]",
                nullable: false,
                defaultValue: Array.Empty<string>());

            // pg_trgm powers typo-tolerant title matching (docs/10-search-and-indexing.md,
            // M3-A06) via similarity()/gin_trgm_ops — not available through EF Core's
            // fluent API, so added as raw SQL.
            migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS pg_trgm;");

            // A weighted full-text search vector: title (A) outranks tags (B) outranks
            // body text (C), per docs/10-search-and-indexing.md. Maintained by a
            // BEFORE INSERT OR UPDATE trigger rather than a PostgreSQL
            // GENERATED ALWAYS AS (...) STORED column: `to_tsvector(regconfig, text)` is
            // marked STABLE, not IMMUTABLE, in PostgreSQL's own catalog (a text search
            // configuration can be altered later even when referenced by name), so
            // PostgreSQL rejects it inside a generated-column expression at migration
            // time with "generation expression is not immutable" — confirmed by actually
            // running this migration against real PostgreSQL, not assumed from
            // documentation. A trigger has no such restriction and is the standard,
            // documented PostgreSQL pattern for weighted full-text columns. The 'simple'
            // text-search configuration is deliberate (avoid aggressive stemming that
            // would damage code, commands and bilingual terms). Markdown is lightly
            // stripped of common syntax noise so heading/emphasis markers do not pollute
            // matched tokens — a best-effort strip, not a full Markdown parse.
            migrationBuilder.Sql("ALTER TABLE pages ADD COLUMN search_vector tsvector;");

            migrationBuilder.Sql(
                """
                CREATE OR REPLACE FUNCTION pages_search_vector_update() RETURNS trigger AS $$
                BEGIN
                    NEW.search_vector :=
                        setweight(to_tsvector('simple', coalesce(NEW.title, '')), 'A') ||
                        setweight(to_tsvector('simple', array_to_string(NEW.tags, ' ')), 'B') ||
                        setweight(to_tsvector('simple', regexp_replace(coalesce(NEW.markdown, ''), '[#*_`>\[\]()~|-]', ' ', 'g')), 'C');
                    RETURN NEW;
                END
                $$ LANGUAGE plpgsql;
                """);

            migrationBuilder.Sql(
                """
                CREATE TRIGGER trg_pages_search_vector
                BEFORE INSERT OR UPDATE OF title, tags, markdown ON pages
                FOR EACH ROW EXECUTE FUNCTION pages_search_vector_update();
                """);

            // Backfill: the trigger above only fires on future INSERT/UPDATE, so pages
            // that already existed before this migration (e.g. an in-place upgrade of a
            // running deployment) need their search_vector populated once, immediately.
            migrationBuilder.Sql(
                """
                UPDATE pages SET search_vector =
                    setweight(to_tsvector('simple', coalesce(title, '')), 'A') ||
                    setweight(to_tsvector('simple', array_to_string(tags, ' ')), 'B') ||
                    setweight(to_tsvector('simple', regexp_replace(coalesce(markdown, ''), '[#*_`>\[\]()~|-]', ' ', 'g')), 'C');
                """);

            migrationBuilder.Sql("CREATE INDEX ix_pages_search_vector ON pages USING GIN (search_vector);");
            migrationBuilder.Sql("CREATE INDEX ix_pages_title_trgm ON pages USING GIN (title gin_trgm_ops);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_pages_title_trgm;");
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_pages_search_vector;");
            migrationBuilder.Sql("DROP TRIGGER IF EXISTS trg_pages_search_vector ON pages;");
            migrationBuilder.Sql("DROP FUNCTION IF EXISTS pages_search_vector_update();");
            migrationBuilder.Sql("ALTER TABLE pages DROP COLUMN IF EXISTS search_vector;");

            migrationBuilder.DropColumn(
                name: "tags",
                table: "pages");
        }
    }
}
