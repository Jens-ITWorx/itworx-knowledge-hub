import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router";
import { apiGet } from "../../api/client";
import { adminQueryKeys } from "../../api/adminQueries";
import type { InfrastructureServiceListResponse, ManualOverrideFieldCatalogResponse } from "../../api/infrastructureTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

const overrideTargets = ["Service", "Host", "Component", "Endpoint", "Network", "Volume", "Database", "Deployment", "Backup"] as const;

export default function AdminTaxonomiesPage() {
  useDocumentTitle("Classificaties");
  const data = useQuery({
    queryKey: adminQueryKeys.taxonomies,
    queryFn: async ({ signal }) => {
      const params = new URLSearchParams({ limit: "100" });
      const [services, catalogs] = await Promise.all([
        apiGet<InfrastructureServiceListResponse>(`/api/v1/infrastructure/services?${params}`, signal),
        Promise.all(overrideTargets.map((target) => apiGet<ManualOverrideFieldCatalogResponse>(`/api/v1/infrastructure/overrides/catalog?targetKind=${target}`, signal)))
      ]);
      return { services, catalogs };
    }
  });

  if (data.isPending) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Classificatiecatalogi laden…" /></main>;
  if (data.isError) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Classificatiecatalogi konden niet worden geladen." onRetry={() => void data.refetch()} /></main>;

  const categories = new Map<string, number>();
  for (const service of data.data.services.items) {
    const category = service.category.trim() || "Geen categorie";
    categories.set(category, (categories.get(category) ?? 0) + 1);
  }
  const enumFields = data.data.catalogs.flatMap((catalog) => catalog.fields.filter((field) => field.valueKind === "Enum").map((field) => ({ ...field, targetKind: catalog.targetKind })));

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-taxonomies-page">
    <PageHeader eyebrow="Beheer · Classificaties" title="Classificaties en vocabularia" description="Inspecteer bestaande classificaties uit de servercatalogi en de waarden die handmatige fact-correcties accepteren." />
    <section className="surface-panel admin-section" aria-labelledby="service-categories-title">
      <div className="section-heading"><div><p className="eyebrow">Gelezen uit infrastructuurcatalogus</p><h2 id="service-categories-title">Servicecategorieën</h2><p>Waarden komen van de eerste geladen pagina in de servicecatalogus; categorieën blijven vrije profieltekst.</p></div><Link to="/infrastructure/services">Servicecatalogus openen</Link></div>
      {categories.size === 0 ? <div className="large-empty"><h3>Geen servicecategorieën gevonden</h3><p>De geladen catalogus bevat nog geen servicegegevens.</p></div> : <div className="admin-taxonomy-grid">{[...categories.entries()].sort(([left], [right]) => left.localeCompare(right, "nl-BE")).map(([category, count]) => <article className="admin-taxonomy-item" key={category}><strong>{category}</strong><span>{count} van {data.data.services.items.length} geladen services</span></article>)}</div>}
      {data.data.services.nextCursor && <p className="context-callout" role="note">Er zijn meer services dan deze pagina toont; de aantallen hierboven zijn alleen voor de geladen pagina.</p>}
    </section>
    <section className="surface-panel admin-section" aria-labelledby="override-vocab-title">
      <div className="section-heading"><div><p className="eyebrow">Servervalidatie</p><h2 id="override-vocab-title">Vaste classificatiewaarden</h2><p>Deze enumwaarden komen rechtstreeks uit de backend catalogus. Ze zijn onderdeel van fact-contracten en zijn niet als operatorbeleid bewerkbaar.</p></div></div>
      {enumFields.length === 0 ? <p>De servercatalogus bevat geen enumwaarden.</p> : <div className="admin-taxonomy-grid">{enumFields.map((field) => <article className="admin-taxonomy-item" key={`${field.targetKind}-${field.fieldName}`}><strong>{field.displayLabel}</strong><span>{field.targetKind} · {field.allowedEnumValues?.join(", ") ?? "geen toegestane waarden geretourneerd"}</span></article>)}</div>}
    </section>
    <p className="context-callout" role="note">De huidige API biedt geen algemene taxonomy CRUD. Servicecategorieën wijzig je in het betreffende servicedossier; stabiele enumwaarden blijven serverbeheerd.</p>
  </main>;
}
