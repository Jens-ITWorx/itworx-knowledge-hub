import { Activity, AlertTriangle, ArchiveRestore, BookOpenText, Box, CircleHelp, DatabaseBackup, FolderKanban, Server, Star } from "lucide-react";
import { useEffect, useState, type ReactNode } from "react";
import { Link, useOutletContext } from "react-router";
import { apiGet } from "../../api/client";
import type { InfrastructureOverview, InfrastructureServiceListResponse, InfrastructureServiceSummary } from "../../api/infrastructureTypes";
import { runbookRiskLabels, type ProjectCatalogTotals, type ProjectListResponse, type RunbookListResponse } from "../../api/projectTypes";
import type { ActivityListResponse } from "../../api/activityTypes";
import type { SessionResponse } from "../../api/types";
import { MetricCard, PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { infrastructureCategoryLabels } from "../../components/statusLabels";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ServerMap } from "../../visualizations/ServerMap";
import { shortHostLabel } from "../../visualizations/hostLabel";
import { ErrorState, LoadingState } from "./RouteStates";
import { usePreferences } from "../../preferences/preferences-context";

type DashboardData = { overview: InfrastructureOverview; services: InfrastructureServiceSummary[]; projects: ProjectListResponse; projectTotals: ProjectCatalogTotals; runbooks: RunbookListResponse; activity: ActivityListResponse };

const dashboardRequests = () => Promise.all([
  apiGet<InfrastructureOverview>("/api/v1/infrastructure/overview"),
  // Dashboard only surfaces top-5 attention/favorite services, so a single generous
  // first page is enough — no "load more" UI needed here (V2-R2).
  apiGet<InfrastructureServiceListResponse>("/api/v1/infrastructure/services?limit=100").then((response) => response.items),
  // Preview data and KPI totals have separate contracts: a cursor page is never an
  // authoritative total, even when today's workspace happens to fit in one page.
  apiGet<ProjectListResponse>("/api/v1/projects?limit=4"),
  apiGet<ProjectCatalogTotals>("/api/v1/projects/totals"),
  apiGet<RunbookListResponse>("/api/v1/runbooks?limit=6"),
  apiGet<ActivityListResponse>("/api/v1/activity?limit=8"),
]);

export default function DashboardPage() {
  const preferences = usePreferences();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  const canCreateKnowledge = session.role === "Editor" || session.role === "Administrator";
  useDocumentTitle("Home");
  const [state, setState] = useState<{ kind: "loading" } | { kind: "error" } | { kind: "ready"; data: DashboardData }>({ kind: "loading" });

  function loadDashboard() {
    setState({ kind: "loading" });
    dashboardRequests().then(([overview, services, projects, projectTotals, runbooks, activity]) => setState({ kind: "ready", data: { overview, services, projects, projectTotals, runbooks, activity } }))
      .catch(() => setState({ kind: "error" }));
  }

  function load() {
    loadDashboard();
  }

  useEffect(() => {
    let cancelled = false;
    dashboardRequests().then(([overview, services, projects, projectTotals, runbooks, activity]) => {
      if (!cancelled) setState({ kind: "ready", data: { overview, services, projects, projectTotals, runbooks, activity } });
    }).catch(() => { if (!cancelled) setState({ kind: "error" }); });
    return () => { cancelled = true; };
  }, []);
  if (state.kind === "loading") return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Operationeel overzicht wordt opgebouwd…" /></main>;
  if (state.kind === "error") return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Dashboardgegevens zijn niet bereikbaar." onRetry={load} /></main>;

  const { overview, services, projects, projectTotals, runbooks, activity } = state.data;
  const attention = services.filter((service) => ["Unhealthy", "Degraded", "Missing"].includes(service.health) || service.presence === "Missing");
  // Without an inventory snapshot every count below is 0 because nothing was ever
  // measured -- not because everything is fine. Say so rather than rendering a
  // reassuring zero (OUX-4: "toon een expliciete onbekend/degraded state wanneer
  // databronnen ontbreken").
  const hasInventory = overview.latestSnapshot !== null;
  const host = overview.hosts[0];
  const hostKnown = host?.presence === "Present";
  const favoriteServices = services.filter((service) => service.isFavorite);
  const widgets: Record<string, ReactNode> = {
    server: <section key="server" className="surface-panel server-overview-panel"><div className="section-heading"><div><p className="eyebrow">Live systeembeeld</p><h2>Unraid-overzicht</h2></div><Link to="/infrastructure">Open infrastructuur</Link></div><ServerMap overview={overview} /><div className="snapshot-strip"><span><Activity aria-hidden="true" size={15} />Laatste inventaris</span><strong>{overview.latestSnapshot ? new Date(overview.latestSnapshot.capturedAt).toLocaleString("nl-BE") : "Nog niet gesynchroniseerd"}</strong></div></section>,
    attention: <section key="attention" className="surface-panel attention-panel"><div className="section-heading"><div><p className="eyebrow">Aandacht</p><h2>Operationele signalen</h2></div><span className="count-badge">{hasInventory ? attention.length : "—"}</span></div>{!hasInventory ? <div className="neutral-empty"><CircleHelp aria-hidden="true" size={24} /><strong>Nog geen inventaris</strong><span>Synchroniseer eerst een inventaris voordat de operationele toestand kan worden beoordeeld.</span></div> : attention.length === 0 ? <div className="positive-empty"><ArchiveRestore aria-hidden="true" size={24} /><strong>Geen kritieke signalen</strong><span>Geen kritieke signalen in de laatste inventaris.</span></div> : <ul className="signal-list">{attention.slice(0, 5).map((service) => <li key={service.id}><AlertTriangle aria-hidden="true" size={16} /><Link to={`/infrastructure/services/${service.id}`}><strong>{service.name}</strong><span>{service.presence === "Missing" ? "Niet aangetroffen in laatste snapshot" : `Health: ${service.health}`}</span></Link><StatusBadge value={service.presence === "Missing" ? service.presence : service.health} /></li>)}</ul>}</section>,
    projects: <section key="projects" className="surface-panel project-panel"><div className="section-heading"><div><p className="eyebrow">Voortgang</p><h2>Projecten</h2></div><Link to="/projects">Alle projecten</Link></div>{projects.items.length === 0 ? <div className="empty-inline">Maak je eerste projectworkspace.</div> : <div className="project-compact-grid">{projects.items.slice(0, 4).map((project) => <Link key={project.id} to={`/projects/${project.id}`} className="compact-project"><span className="project-orb" aria-hidden="true" /><div><strong>{project.name}</strong><small>{project.summary || "Nog geen samenvatting"}</small></div><StatusBadge value={project.status} /></Link>)}</div>}</section>,
    activity: <section key="activity" className="surface-panel dashboard-list-panel"><div className="section-heading"><div><p className="eyebrow">Traceerbaarheid</p><h2>Recente wijzigingen</h2></div><Link to="/activity">Alle activiteit</Link></div>{activity.items.length === 0 ? <div className="empty-inline">Nog geen wijzigingen geregistreerd.</div> : <ol className="dashboard-activity-list">{activity.items.slice(0, 5).map((item) => <li key={item.id}><Activity aria-hidden="true" size={15} /><div><strong>{item.summary}</strong><small>{new Date(item.occurredAt).toLocaleString("nl-BE")}</small></div></li>)}</ol>}</section>,
    runbooks: <section key="runbooks" className="surface-panel dashboard-list-panel"><div className="section-heading"><div><p className="eyebrow">Herstelbaarheid</p><h2>Belangrijke runbooks</h2></div><Link to="/runbooks">Alle runbooks</Link></div>{runbooks.items.length === 0 ? <div className="empty-inline">Nog geen runbooks beschikbaar.</div> : <ul className="dashboard-link-list">{runbooks.items.slice(0, 5).map((runbook) => <li key={runbook.id}><BookOpenText aria-hidden="true" size={16} /><Link to={`/runbooks/${runbook.id}`}><strong>{runbook.title}</strong><small>{runbook.isStale ? "Herziening nodig" : `Risico: ${runbookRiskLabels[runbook.riskLevel] ?? runbook.riskLevel}`}</small></Link><StatusBadge value={runbook.isStale ? "NeedsReview" : runbook.status} /></li>)}</ul>}</section>,
    favorites: <section key="favorites" className="surface-panel dashboard-list-panel"><div className="section-heading"><div><p className="eyebrow">Persoonlijk</p><h2>Favoriete services</h2></div><Link to="/infrastructure/services">Catalogus</Link></div>{favoriteServices.length === 0 ? <div className="empty-inline">Markeer services als favoriet voor snelle toegang.</div> : <ul className="dashboard-link-list">{favoriteServices.slice(0, 5).map((service) => <li key={service.id}><Star aria-hidden="true" size={16} /><Link to={`/infrastructure/services/${service.id}`}><strong>{service.name}</strong><small>{(service.category && (infrastructureCategoryLabels[service.category] ?? service.category)) || service.runtimeKind}</small></Link><StatusBadge value={service.health} /></li>)}</ul>}</section>,
    "quick-actions": <section key="quick-actions" className="surface-panel quick-actions"><div className="section-heading"><div><p className="eyebrow">Snel starten</p><h2>Dagelijkse acties</h2></div></div><div className="action-grid">{canCreateKnowledge && <Link to="/knowledge/new">Nieuwe kennispagina</Link>}<Link to="/projects">Project bijwerken</Link><Link to="/runbooks">Runbook raadplegen</Link><Link to="/search">Globaal zoeken</Link></div></section>,
  };

  return <main id="main-content" tabIndex={-1} className="workspace-page dashboard-page">
    <PageHeader eyebrow="Operations workspace" title="Operationeel overzicht" description="De actuele toestand van je infrastructuur, projecten en herstelbaarheid in één overzicht." actions={<><Link className="button secondary" to="/runbooks">Naar runbooks</Link><Link className="button primary" to="/infrastructure/services">Services bekijken</Link></>} />
    <section className="metric-grid" aria-label="Kernmetingen">
      <MetricCard
        label="Server"
        value={hostKnown ? "Online" : "Onbekend"}
        detail={host?.hostname ? shortHostLabel(host.hostname) : "Nog geen hostdata"}
        icon={Server}
        tone={hostKnown ? "positive" : "default"}
        to="/infrastructure"
      />
      <MetricCard
        label="Services"
        value={hasInventory ? overview.serviceCount : "—"}
        detail={hasInventory ? `${overview.unhealthyServiceCount} vragen aandacht` : "Nog geen inventaris"}
        icon={Box}
        tone={!hasInventory ? "default" : overview.unhealthyServiceCount ? "warning" : "positive"}
        to="/infrastructure/services"
      />
      <MetricCard
        label="Back-updekking"
        value={hasInventory ? Math.max(0, overview.serviceCount - overview.unprotectedServiceCount) : "—"}
        detail={hasInventory ? `${overview.unprotectedServiceCount} zonder dekking` : "Nog geen inventaris"}
        icon={DatabaseBackup}
        tone={!hasInventory ? "default" : overview.unprotectedServiceCount ? "warning" : "positive"}
      />
      <MetricCard
        label="Actieve projecten"
        value={projectTotals.activeCount}
        detail={`${projectTotals.totalCount} totaal`}
        icon={FolderKanban}
        to="/projects"
      />
    </section>
    <div className="dashboard-grid">
      {preferences.dashboardWidgetOrder.filter((id) => !preferences.hiddenDashboardWidgets.includes(id)).map((id) => widgets[id]).filter(Boolean)}
    </div>
  </main>;
}
