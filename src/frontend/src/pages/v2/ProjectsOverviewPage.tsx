import {
  ArrowUpRight,
  FolderKanban,
  Grid2X2,
  List,
  Search,
  X,
} from "lucide-react";
import { useMemo, useState } from "react";
import { Link, useNavigate, useOutletContext, useSearchParams } from "react-router";
import { useQueryClient } from "@tanstack/react-query";
import { queryKeys, useProjectCatalog, useProjectTotals, useWorkspaceMembers } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { projectPriorityLabels, projectStatusLabels } from "../../api/projectTypes";
import type { SessionResponse } from "../../api/types";
import { ProjectCreateDialog } from "../../components/ProjectDialogs";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { usePreferences } from "../../preferences/preferences-context";
import { ProjectArtwork } from "../../visualizations/ProjectArtwork";
import { ErrorState, LoadingState } from "./RouteStates";

export default function ProjectsOverviewPage() {
  useDocumentTitle("Projecten");
  const navigate = useNavigate();
  const [params, setParams] = useSearchParams();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  // A portfolio of dozens of projects is primarily scanned, compared and filtered.
  // Keep the visual card mode available, but make the denser operational list the
  // default rather than making every project consume a large illustrated card.
  const preferences = usePreferences();
  const client = useQueryClient();
  const members = useWorkspaceMembers().data?.items ?? [];
  const catalogTotal = useProjectTotals().data?.totalCount ?? 0;
  const query = params.get("q") ?? "";
  // The URL stays authoritative so a filtered portfolio stays linkable; the stored
  // preference only supplies the default when the operator arrives without one.
  const viewParam = params.get("view");
  const view = viewParam === "grid" || viewParam === "list" ? viewParam : preferences.catalogView;
  const statusFilter = params.get("status") ?? "all";
  const priorityFilter = params.get("priority") ?? "all";
  const ownerFilter = params.get("ownerId") ?? "all";
  const freshnessFilter = params.get("freshness") ?? "all";
  const [freshnessReferenceTime, setFreshnessReferenceTime] = useState(() => Date.now());
  const sort = params.get("sort") === "updatedAt" ? "updatedAt" : "name";
  const requestParams = useMemo(() => {
    const request = new URLSearchParams({ limit: "50" });
    if (query) request.set("search", query);
    if (statusFilter !== "all") request.set("status", statusFilter);
    if (priorityFilter !== "all") request.set("priority", priorityFilter);
    if (ownerFilter !== "all") request.set("ownerId", ownerFilter);
    if (freshnessFilter !== "all") request.set("updatedAfter", new Date(freshnessReferenceTime - Number(freshnessFilter) * 86_400_000).toISOString());
    if (sort === "updatedAt") request.set("sort", "updatedAt");
    return request.toString();
  }, [query, statusFilter, priorityFilter, ownerFilter, freshnessFilter, freshnessReferenceTime, sort]);
  const catalog = useProjectCatalog(requestParams);
  const state = catalog.data ? { kind: "ready" as const, data: { items: catalog.data.pages.flatMap(page => page.items), totalCount: catalog.data.pages[0]?.totalCount ?? 0 } } : { kind: catalog.isError ? "error" as const : "loading" as const };
  const nextCursor = catalog.hasNextPage;
  const loadingMore = catalog.isFetchingNextPage;
  const loadMoreError = catalog.isFetchNextPageError;
  function load() { void catalog.refetch(); }
  function loadMore() { if (!loadingMore && nextCursor) void catalog.fetchNextPage(); }
  function updateParams(mutate: (next: URLSearchParams) => void, replace = true) {
    const next = new URLSearchParams(params);
    mutate(next);
    void setParams(next, { replace });
  }
  function selectView(next: "grid" | "list") {
    preferences.setCatalogView(next);
    updateParams((search) => search.set("view", next), false);
  }
  const projects = state.kind === "ready" ? state.data.items : [];
  const totalCount = state.kind === "ready" ? state.data.totalCount : 0;
  const activeFilters = useMemo(() => {
    const entries: { key: string; label: string; clear: () => void }[] = [];
    const add = (key: string, label: string) =>
      entries.push({ key, label, clear: () => updateParams((next) => next.delete(key)) });
    if (query) add("q", `Zoekterm: "${query}"`);
    if (statusFilter !== "all")
      add("status", `Status: ${projectStatusLabels[statusFilter] ?? statusFilter}`);
    if (priorityFilter !== "all")
      add("priority", `Prioriteit: ${projectPriorityLabels[priorityFilter] ?? priorityFilter}`);
    if (ownerFilter !== "all")
      add("ownerId", `Eigenaar: ${members.find((member) => member.id === ownerFilter)?.displayName ?? "onbekend"}`);
    if (freshnessFilter !== "all")
      add("freshness", `Bijgewerkt in ${freshnessFilter} dagen`);
    return entries;
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [query, statusFilter, priorityFilter, ownerFilter, freshnessFilter, members, params]);
  if (state.kind === "loading")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState label="Projectworkspaces worden geladen…" />
      </main>
    );
  if (state.kind === "error")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState
          title="Projecten konden niet worden geladen."
          onRetry={load}
        />
      </main>
    );
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <CachedDataNotice failed={catalog.isRefetchError} onRetry={load} />
      <PageHeader
        eyebrow="Portfolio"
        title="Projecten"
        description="Ontworpen werkruimtes voor status, architectuur, services, beslissingen en releases."
        actions={session.role !== "Reader" ? (
          <ProjectCreateDialog
            currentUserId={session.userId!}
            onCreated={(project) => { void client.invalidateQueries({ queryKey: queryKeys.projects }); void navigate(`/projects/${project.id}`); }}
          />
        ) : undefined}
      />
      <div className="catalog-toolbar">
        <label className="filter-input">
          <Search size={16} />
          <span className="sr-only">Projecten zoeken</span>
          <input
            value={query}
            onChange={(event) => {
              const next = new URLSearchParams(params);
              if (event.target.value) next.set("q", event.target.value);
              else next.delete("q");
              void setParams(next, { replace: true });
            }}
            placeholder="Zoek projecten…"
          />
        </label>
        <label className="select-filter">
          <span className="sr-only">Projectstatus filteren</span>
          <select value={statusFilter} onChange={(event) => {
            const next = new URLSearchParams(params);
            if (event.target.value === "all") next.delete("status");
            else next.set("status", event.target.value);
            void setParams(next, { replace: true });
          }} aria-label="Projectstatus filteren">
            <option value="all">Alle statussen</option>
            {Object.entries(projectStatusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
        <label className="select-filter">
          <span className="sr-only">Projectprioriteit filteren</span>
          <select value={priorityFilter} onChange={(event) => {
            const next = new URLSearchParams(params);
            if (event.target.value === "all") next.delete("priority"); else next.set("priority", event.target.value);
            void setParams(next, { replace: true });
          }} aria-label="Projectprioriteit filteren">
            <option value="all">Alle prioriteiten</option>
            {Object.entries(projectPriorityLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
          </select>
        </label>
        <label className="select-filter">
          <span className="sr-only">Projecteigenaar filteren</span>
          <select value={ownerFilter} onChange={(event) => {
            const next = new URLSearchParams(params);
            if (event.target.value === "all") next.delete("ownerId"); else next.set("ownerId", event.target.value);
            void setParams(next, { replace: true });
          }} aria-label="Projecteigenaar filteren">
            <option value="all">Alle eigenaars</option>
            {members.map((member) => <option key={member.id} value={member.id}>{member.displayName}</option>)}
          </select>
        </label>
        <label className="select-filter">
          <span className="sr-only">Actualiteit filteren</span>
          <select value={freshnessFilter} onChange={(event) => {
            setFreshnessReferenceTime(Date.now());
            const next = new URLSearchParams(params);
            if (event.target.value === "all") next.delete("freshness"); else next.set("freshness", event.target.value);
            void setParams(next, { replace: true });
          }} aria-label="Actualiteit filteren">
            <option value="all">Alle actualiteit</option>
            <option value="7">Bijgewerkt in 7 dagen</option>
            <option value="30">Bijgewerkt in 30 dagen</option>
            <option value="90">Bijgewerkt in 90 dagen</option>
          </select>
        </label>
        <label className="select-filter">
          <span className="sr-only">Projecten sorteren</span>
          <select value={sort} onChange={(event) => {
            const next = new URLSearchParams(params);
            if (event.target.value === "name") next.delete("sort"); else next.set("sort", event.target.value);
            void setParams(next, { replace: true });
          }} aria-label="Projecten sorteren">
            <option value="name">Sorteer: naam</option>
            <option value="updatedAt">Sorteer: laatst bijgewerkt</option>
          </select>
        </label>
        <div className="view-toggle">
          <button
            type="button"
            className={view === "grid" ? "active" : ""}
            aria-label="Raster"
            aria-pressed={view === "grid"}
            onClick={() => selectView("grid")}
          >
            <Grid2X2 size={16} />
          </button>
          <button
            type="button"
            className={view === "list" ? "active" : ""}
            aria-label="Lijst"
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
            ? `${totalCount} van ${catalogTotal} projecten`
            : `${totalCount} ${totalCount === 1 ? "project" : "projecten"}`}
          {projects.length < totalCount ? ` \u2014 ${projects.length} geladen` : ""}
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
                    for (const key of ["q", "status", "priority", "ownerId", "freshness"]) next.delete(key);
                  })
                }
              >
                Alle filters wissen
              </button>
            </li>
          </ul>
        )}
      </div>
      {projects.length === 0 ? (
        <div className="large-empty">
          <FolderKanban aria-hidden="true" size={34} />
          <h2>{activeFilters.length > 0 ? "Geen projecten gevonden" : "Nog geen projecten"}</h2>
          <p>
            {activeFilters.length > 0
              ? "Geen project voldoet aan alle actieve filters. Pas je zoekopdracht of filters aan."
              : "Maak een project aan om services, deployments en technische keuzes samen te brengen."}
          </p>
          {activeFilters.length > 0 && (
            <button
              type="button"
              className="button secondary"
              onClick={() =>
                updateParams((next) => {
                  for (const key of ["q", "status", "priority", "ownerId", "freshness"]) next.delete(key);
                })
              }
            >
              Filters wissen
            </button>
          )}
        </div>
      ) : (
        <div
          className={
            view === "grid" ? "project-catalog-grid" : "project-catalog-list"
          }
        >
          {projects.map((project, index) => (
            <Link
              key={project.id}
              to={`/projects/${project.id}`}
              className={`project-card variant-${index % 4}`}
            >
              <div className="project-card-visual">
            <ProjectArtwork identity={project.slug} iconAttachmentId={project.iconAttachmentId} />
              </div>
              <div className="project-card-body">
                <div className="project-card-title">
                  <div>
                    <p className="eyebrow">{projectPriorityLabels[project.priority] ?? project.priority} prioriteit</p>
                    <h2>{project.name}</h2>
                  </div>
                  <ArrowUpRight size={18} />
                </div>
                <p>
                  {project.summary ||
                    "Voeg een sterke projectsamenvatting toe."}
                </p>
                <footer>
                  <StatusBadge value={project.status} label={projectStatusLabels[project.status] ?? project.status} />
                  <span className="project-link-status">{project.repositoryUrl ? "Repository" : "Geen repository"} · {project.liveUrl ? "Live URL" : "Geen live URL"}</span>
                  <span>
                    Bijgewerkt{" "}
                    {new Date(project.updatedAt).toLocaleDateString("nl-BE")}
                  </span>
                </footer>
              </div>
            </Link>
          ))}
        </div>
      )}
      {nextCursor && state.kind === "ready" && (
        <div className="catalog-load-more">
          {loadMoreError && (
            <p role="alert" className="load-more-error">
              Meer projecten konden niet worden geladen. De reeds geladen projecten blijven zichtbaar.
            </p>
          )}
          <button type="button" className="secondary-action" disabled={loadingMore} onClick={() => void loadMore()}>
            {loadingMore ? "Meer laden…" : loadMoreError ? "Opnieuw proberen" : "Meer projecten laden"}
          </button>
        </div>
      )}
    </main>
  );
}
