import { Boxes, Grid2X2, List, Search, X } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { useServiceCatalog, useInfrastructureOverview, useProjects } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { infrastructureBackupStatusLabels, infrastructureCategoryLabels } from "../../components/statusLabels";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { usePreferences } from "../../preferences/preferences-context";
import { ErrorState, LoadingState } from "./RouteStates";

const SERVICES_PAGE_SIZE = 60;

const statusFilterLabels: Record<string, string> = {
  attention: "Vraagt aandacht",
  healthy: "Gezond",
  missing: "Niet aangetroffen",
};

export default function ServicesCatalogPage() {
  useDocumentTitle("Services");
  const [params, setParams] = useSearchParams();
  const preferences = usePreferences();
  const query = params.get("q") ?? "";
  // The URL stays authoritative so a filtered catalog remains linkable and
  // back/forward keeps working; the stored preference only supplies the default when
  // the operator arrives without one.
  const viewParam = params.get("view");
  const view = viewParam === "grid" || viewParam === "list" ? viewParam : preferences.catalogView;
  const statusFilter = params.get("status") ?? "all";
  const projectFilter = params.get("projectId") ?? "all";
  const [debouncedQuery, setDebouncedQuery] = useState(query);
  useEffect(() => {
    const timer = window.setTimeout(() => setDebouncedQuery(query), 300);
    return () => window.clearTimeout(timer);
  }, [query]);
  const request = new URLSearchParams({ limit: String(SERVICES_PAGE_SIZE) });
  if (debouncedQuery) request.set("search", debouncedQuery);
  if (statusFilter !== "all") request.set("status", statusFilter);
  if (projectFilter !== "all") request.set("projectId", projectFilter);
  const catalog = useServiceCatalog(request.toString());
  const overview = useInfrastructureOverview();
  const projectQuery = useProjects("limit=200&sort=name");
  const services = useMemo(() => catalog.data?.pages.flatMap(page => page.items) ?? [], [catalog.data]);
  const nextCursor = catalog.hasNextPage;
  const loadingMore = catalog.isFetchingNextPage;
  const loadMoreError = catalog.isFetchNextPageError;
  const error = catalog.isError && !catalog.data;
  const proposedServiceCount = overview.data?.proposedServiceCount ?? 0;
  const totalCount = catalog.data?.pages[0]?.totalCount ?? 0;
  const catalogTotal = overview.data?.serviceCount ?? 0;
  const projects = projectQuery.data?.items ?? [];
  function load() { void catalog.refetch(); }
  function loadMore() { if (!loadingMore) void catalog.fetchNextPage(); }
  function updateParams(mutate: (next: URLSearchParams) => void, replace = true) {
    const next = new URLSearchParams(params);
    mutate(next);
    void setParams(next, { replace });
  }
  function selectView(next: "grid" | "list") {
    preferences.setCatalogView(next);
    updateParams((search) => search.set("view", next), false);
  }
  // Search and status are both evaluated on the server before cursor pagination.
  // A result never depends on which pages the operator happened to load first.
  const filtered = useMemo(() => services ?? [], [services]);
  const activeFilters = useMemo(() => {
    const entries: { key: string; label: string; clear: () => void }[] = [];
    if (query)
      entries.push({
        key: "q",
        label: `Zoekterm: "${query}"`,
        clear: () => updateParams((next) => next.delete("q")),
      });
    if (statusFilter !== "all")
      entries.push({
        key: "status",
        label: `Status: ${statusFilterLabels[statusFilter] ?? statusFilter}`,
        clear: () => updateParams((next) => next.delete("status")),
      });
    if (projectFilter !== "all")
      entries.push({
        key: "projectId",
        label: `Project: ${projects.find((project) => project.id === projectFilter)?.name ?? "onbekend"}`,
        clear: () => updateParams((next) => next.delete("projectId")),
      });
    return entries;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [query, statusFilter, projectFilter, projects, params]);
  if (!catalog.data && !error)
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState label="Servicecatalogus wordt geladen…" />
      </main>
    );
  if (error)
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState
          title="Services konden niet worden geladen."
          onRetry={load}
        />
      </main>
    );
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <CachedDataNotice failed={catalog.isError && !!catalog.data && !loadMoreError} onRetry={load} />
      <PageHeader
        eyebrow="Infrastructuur"
        title="Services"
        description="Applicaties en stacks als beheersbare productobjecten, niet als gegenereerde Markdowndumps."
      />
      <div className="catalog-toolbar">
        <label className="filter-input">
          <Search aria-hidden="true" size={16} />
          <span className="sr-only">Services zoeken</span>
          <input
            value={query}
            onChange={(event) =>
              updateParams((next) => {
                if (event.target.value) next.set("q", event.target.value);
                else next.delete("q");
              })
            }
            placeholder="Zoek op naam, categorie of image…"
          />
        </label>
        <label className="select-filter">
          <span className="sr-only">Statusfilter</span>
          <select
            aria-label="Statusfilter"
            value={statusFilter}
            onChange={(event) =>
              updateParams((next) => {
                if (event.target.value === "all") next.delete("status");
                else next.set("status", event.target.value);
              })
            }
          >
            <option value="all">Alle statussen</option>
            <option value="attention">Vraagt aandacht</option>
            <option value="healthy">Gezond</option>
            <option value="missing">Niet aangetroffen</option>
          </select>
        </label>
        <label className="select-filter">
          <span className="sr-only">Projectfilter</span>
          <select
            aria-label="Projectfilter"
            value={projectFilter}
            onChange={(event) =>
              updateParams((next) => {
                if (event.target.value === "all") next.delete("projectId");
                else next.set("projectId", event.target.value);
              })
            }
          >
            <option value="all">Alle projecten</option>
            {projects.map((project) => (
              <option key={project.id} value={project.id}>
                {project.name}
              </option>
            ))}
          </select>
        </label>
        <div className="view-toggle" aria-label="Weergave">
          <button
            type="button"
            className={view === "grid" ? "active" : ""}
            aria-label="Rasterweergave"
            aria-pressed={view === "grid"}
            onClick={() => selectView("grid")}
          >
            <Grid2X2 size={16} />
          </button>
          <button
            type="button"
            className={view === "list" ? "active" : ""}
            aria-label="Lijstweergave"
            aria-pressed={view === "list"}
            onClick={() => selectView("list")}
          >
            <List size={16} />
          </button>
        </div>
      </div>
      <div className="result-summary">
        <p aria-live="polite">
          {activeFilters.length > 0 && catalogTotal > 0
            ? `${totalCount} van ${catalogTotal} services`
            : `${totalCount} ${totalCount === 1 ? "service" : "services"}`}
          {filtered.length < totalCount ? ` — ${filtered.length} geladen` : ""}
        </p>
        {activeFilters.length > 0 && (
          <ul className="filter-chips">
            {activeFilters.map((filter) => (
              <li key={filter.key}>
                <button type="button" onClick={filter.clear}>
                  {filter.label}
                  <X aria-hidden="true" size={13} />
                  <span className="sr-only">verwijderen</span>
                </button>
              </li>
            ))}
            <li>
              <button
                type="button"
                className="filter-chips-reset"
                onClick={() =>
                  updateParams((next) => {
                    next.delete("q");
                    next.delete("status");
                    next.delete("projectId");
                  })
                }
              >
                Alle filters wissen
              </button>
            </li>
          </ul>
        )}
      </div>
      {filtered.length === 0 ? (
        <div className="large-empty">
          <Boxes aria-hidden="true" size={34} />
          <h2>Geen services gevonden</h2>
          <p>
            {activeFilters.length > 0
              ? "Pas je zoekopdracht of filters aan."
              : proposedServiceCount > 0
                ? `${proposedServiceCount} ${proposedServiceCount === 1 ? "service wacht" : "services wachten"} nog op beoordeling en verschijnen hier pas na bevestiging.`
                : catalogTotal > 0
                  ? "De catalogus bevat services, maar de huidige selectie leverde geen resultaten op. Vernieuw de pagina of controleer de inventarisstatus."
                  : "Synchroniseer een gesanitiseerde inventaris om serviceworkspaces voor te stellen."}
          </p>
          {activeFilters.length > 0 ? (
            <button
              type="button"
              className="button secondary"
              onClick={() =>
                updateParams((next) => {
                  next.delete("q");
                  next.delete("status");
                  next.delete("projectId");
                })
              }
            >
              Filters wissen
            </button>
          ) : services.length === 0 && proposedServiceCount > 0 ? (
            <Link to="/admin/inventory" className="button secondary">
              Beoordelen in Beheer
            </Link>
          ) : null}
        </div>
      ) : (
        <div
          className={
            view === "grid" ? "service-catalog-grid" : "service-catalog-list"
          }
        >
          {filtered.map((service) => (
            <Link
              key={service.id}
              to={`/infrastructure/services/${service.id}`}
              className="service-card"
            >
              <div className="service-card-top">
                <span className="service-glyph" aria-hidden="true">
                  <Boxes size={19} />
                </span>
                <StatusBadge
                  value={
                    service.presence === "Missing"
                      ? service.presence
                      : service.health
                  }
                />
              </div>
              <div>
                <p className="eyebrow">
                  {(service.category && (infrastructureCategoryLabels[service.category] ?? service.category)) || service.runtimeKind || "Service"}
                </p>
                <h2>{service.name}</h2>
                <p>
                  {service.summary ||
                    "Voeg een menselijke samenvatting toe om functie en context direct duidelijk te maken."}
                </p>
              </div>
              <dl className="service-mini-facts">
                <div>
                  <dt>Componenten</dt>
                  <dd>{service.componentCount}</dd>
                </div>
                <div>
                  <dt>Endpoints</dt>
                  <dd>{service.endpointCount}</dd>
                </div>
                <div>
                  <dt>Volumes</dt>
                  <dd>{service.volumeCount}</dd>
                </div>
              </dl>
              <div className="service-operation-facts">
                <span>{service.projectName ? `Project: ${service.projectName}` : "Geen projectkoppeling"}</span>
                <span>{service.primaryEndpointUrl ?? "Geen endpoint geregistreerd"}</span>
                <span>
                  {service.backupStatus
                    ? `Back-up: ${infrastructureBackupStatusLabels[service.backupStatus] ?? service.backupStatus}`
                    : "Back-upstatus onbekend"}
                </span>
              </div>
              <footer>
                <code>{service.imageReference || "image onbekend"}</code>
                <span>
                  {new Date(service.lastSeenAt).toLocaleDateString("nl-BE")}
                </span>
              </footer>
            </Link>
          ))}
        </div>
      )}
      {nextCursor && (
        <div className="catalog-load-more">
          {loadMoreError && (
            <p role="alert" className="load-more-error">
              Meer services konden niet worden geladen. De reeds geladen services blijven zichtbaar.
            </p>
          )}
          <button
            type="button"
            className="secondary-action"
            disabled={loadingMore}
            onClick={() => void loadMore()}
          >
            {loadingMore ? "Meer laden…" : loadMoreError ? "Opnieuw proberen" : "Meer laden"}
          </button>
        </div>
      )}
    </main>
  );
}
