import * as Dialog from "@radix-ui/react-dialog";
import { BookOpenText, Box, Database, ExternalLink, GitBranch, HardDrive, Pencil, ShieldCheck, X } from "lucide-react";
import { useEffect, useMemo, useState, type FormEvent } from "react";
import { Link, useOutletContext, useParams, useSearchParams } from "react-router";
import { apiGet, apiPut, ifMatchHeader } from "../../api/client";
import { useQueryClient } from "@tanstack/react-query";
import { useService } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { DeploymentEvidence } from "../../components/DeploymentEvidence";
import type { InfrastructureServiceDetail } from "../../api/infrastructureTypes";
import type { ProjectListResponse } from "../../api/projectTypes";
import type { SessionResponse } from "../../api/types";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { overrideDisplayValue } from "../../components/infrastructureFormat";
import { OwnerPicker } from "../../components/OwnerPicker";
import { ServiceOverrideManager } from "../../components/ServiceOverrideManager";
import {
  infrastructureBackupStatusLabels,
  infrastructureBackupStatusOptions,
  infrastructureCategoryLabels,
  infrastructureCategoryOptions,
} from "../../components/statusLabels";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { usePublishActiveEntity, type ActiveEntitySummary } from "../../layouts/active-entity-context";
import { ServiceTopology } from "../../visualizations/ServiceTopology";
import { ErrorState, LoadingState } from "./RouteStates";

const tabs = ["overview", "facts", "storage", "deployments", "documentation"] as const;
type Tab = typeof tabs[number];
type ServiceSummarySnapshot = {
  title: string;
  presence: string;
  health: string;
  favorite: boolean;
  category: string;
  confidence: string;
  backupStatus: string;
  lastSeenAt: string | null;
  tags: string[];
  repositoryUrl: string | null;
  liveUrl: string | null;
  monitoringUrl: string | null;
};

export default function ServiceDetailPage() {
  const { serviceId } = useParams();
  const [params, setParams] = useSearchParams();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  const query = useService(serviceId);
  const queryClient = useQueryClient();
  const state: { kind: "loading" } | { kind: "error" } | { kind: "ready"; detail: InfrastructureServiceDetail } = query.data ? { kind: "ready", detail: query.data } : query.isError ? { kind: "error" } : { kind: "loading" };
  const activeTab = tabs.includes(params.get("tab") as Tab) ? params.get("tab") as Tab : "overview";
  const detail = state.kind === "ready" ? state.detail : null;
  useDocumentTitle(detail?.service.name ?? "Servicedetail");
  // Context inspector (V2-R3): publishes this service's compact summary into the
  // persistent right-rail context panel every route already had — see
  // active-entity-context.ts. Called unconditionally (before the loading/error early
  // returns below) so the rules of hooks are never violated; `entitySummary` is null
  // while there is nothing real to show yet.
  const summarySnapshot = detail ? JSON.stringify({
    title: detail.service.name,
    presence: detail.service.presence,
    health: detail.service.health,
    favorite: detail.editorialProfile?.isFavorite ?? false,
    category: (detail.editorialProfile?.category && (infrastructureCategoryLabels[detail.editorialProfile.category] ?? detail.editorialProfile.category)) || detail.service.runtimeKind || "Onbekend",
    confidence: detail.service.confidence,
    backupStatus: (detail.editorialProfile?.backupStatus && (infrastructureBackupStatusLabels[detail.editorialProfile.backupStatus] ?? detail.editorialProfile.backupStatus)) || "Niet vastgesteld",
    lastSeenAt: detail.service.lastSeenAt,
    tags: detail.editorialProfile?.tags ?? [],
    repositoryUrl: detail.editorialProfile?.repositoryUrl ?? null,
    liveUrl: detail.editorialProfile?.liveUrl ?? null,
    monitoringUrl: detail.editorialProfile?.monitoringUrl ?? null
  }) : null;
  // Keep the published value stable between unrelated renders; React Query replaces snapshots rather than mutating them, but the compiler cannot prove the serialized dependency is immutable.
  // eslint-disable-next-line react-hooks/preserve-manual-memoization
  const entitySummary = useMemo<ActiveEntitySummary | null>(() => {
    if (!summarySnapshot) return null;
    const summary = JSON.parse(summarySnapshot) as ServiceSummarySnapshot;
    return {
      kind: "Service",
      title: summary.title,
      badges: (
        <>
          <StatusBadge value={summary.presence === "Missing" ? summary.presence : summary.health} />
          {summary.favorite && <span className="source-chip automated">Favoriet</span>}
        </>
      ),
      facts: [
        { label: "Categorie", value: summary.category },
        { label: "Confidence", value: summary.confidence },
        { label: "Back-upstatus", value: summary.backupStatus },
        { label: "Laatst gezien", value: summary.lastSeenAt ? new Date(summary.lastSeenAt).toLocaleString("nl-BE") : "Onbekend" }
      ],
      tags: summary.tags,
      links: [
        summary.repositoryUrl ? { label: "Repository", href: summary.repositoryUrl } : null,
        summary.liveUrl ? { label: "Live openen", href: summary.liveUrl } : null,
        summary.monitoringUrl ? { label: "Monitoring", href: summary.monitoringUrl } : null
      ].filter((link): link is { label: string; href: string } => link !== null)
    };
  // eslint-disable-next-line react-hooks/preserve-manual-memoization
  }, [summarySnapshot]);
  usePublishActiveEntity(entitySummary);

  function load() { void query.refetch(); }
  function saved(updated: InfrastructureServiceDetail) {
    queryClient.setQueryData(["infrastructure", "service", serviceId], updated);
    void queryClient.invalidateQueries({ queryKey: ["infrastructure", "services"] });
    void queryClient.invalidateQueries({ queryKey: ["infrastructure", "overview"] });
  }
  if (state.kind === "loading") return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Serviceworkspace wordt geladen…" /></main>;
  if (state.kind === "error") return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Deze service kon niet worden geladen." onRetry={load} /></main>;
  const { service, editorialProfile } = state.detail;
  const canEdit = session.role === "Editor" || session.role === "Administrator";
  return <main id="main-content" tabIndex={-1} className="workspace-page service-workspace">
    <CachedDataNotice failed={query.isError} onRetry={load} />
    <nav className="breadcrumb-line" aria-label="Broodkruimel"><Link to="/infrastructure">Infrastructuur</Link><span>/</span><Link to="/infrastructure/services">Services</Link><span>/</span><span aria-current="page">{service.name}</span></nav>
    <PageHeader eyebrow={(editorialProfile?.category && (infrastructureCategoryLabels[editorialProfile.category] ?? editorialProfile.category)) || service.runtimeKind || "Service"} title={service.name} description={service.summary || "Voeg een redactionele samenvatting toe om doel, eigenaar en operationele context vast te leggen."} actions={<>{editorialProfile?.liveUrl && <a className="button secondary" href={editorialProfile.liveUrl} target="_blank" rel="noreferrer">Live openen<ExternalLink size={15} /></a>}{canEdit && <EditServiceDialog detail={state.detail} onSaved={saved} />}</>} />
    <div className="service-status-row"><StatusBadge value={service.presence} /><StatusBadge value={service.health} /><span className="source-chip automated">Inventaris · {service.confidence}</span>{state.detail.overrides.length > 0 && <span className="source-chip overridden">{state.detail.overrides.length} override{state.detail.overrides.length === 1 ? "" : "s"}</span>}</div>
    <div className="workspace-tabs" role="tablist" aria-label="Serviceonderdelen">{tabs.map((tab) => <button key={tab} type="button" role="tab" aria-selected={activeTab === tab} onClick={() => { const next = new URLSearchParams(params); next.set("tab", tab); setParams(next, { replace: true }); }}>{tabLabels[tab]}</button>)}</div>
    {activeTab === "overview" && <div className="service-overview-grid"><section className="surface-panel topology-panel"><div className="section-heading"><div><p className="eyebrow">Interactieve relatiekaart</p><h2>Topologie</h2></div><span>{state.detail.components.length + state.detail.databases.length + state.detail.endpoints.length} knooppunten</span></div><ServiceTopology detail={state.detail} /></section><section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Operationeel profiel</p><h2>Kerninformatie</h2></div></div><dl className="fact-list"><div><dt>Doel</dt><dd>{editorialProfile?.purpose || "Nog niet beschreven"}</dd></div><div><dt>Repository</dt><dd>{editorialProfile?.repositoryUrl ? <a href={editorialProfile.repositoryUrl} target="_blank" rel="noreferrer">Repository openen</a> : "Niet gekoppeld"}</dd></div><div><dt>Back-upstatus</dt><dd>{(editorialProfile?.backupStatus && (infrastructureBackupStatusLabels[editorialProfile.backupStatus] ?? editorialProfile.backupStatus)) || (state.detail.backups.length ? "Automatisch vastgesteld" : "Niet vastgesteld")}</dd></div><div><dt>Monitoring</dt><dd>{editorialProfile?.monitoringUrl ? <a href={editorialProfile.monitoringUrl}>Dashboard openen</a> : "Niet gekoppeld"}</dd></div><div><dt>Laatste inventaris</dt><dd>{new Date(service.lastSeenAt).toLocaleString("nl-BE")}</dd></div></dl></section><section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Runtime</p><h2>Componenten</h2></div><Box size={18} /></div><ul className="entity-list">{state.detail.components.map((component) => <li key={component.id}><span className="entity-icon"><Box size={16} /></span><div><strong>{component.name}</strong><small>{component.imageReference || component.kind}</small></div><StatusBadge value={component.status} /></li>)}</ul>{state.detail.components.length === 0 && <div className="empty-inline">Geen componenten vastgesteld.</div>}</section><section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Continuïteit</p><h2>Risico en herstel</h2></div><ShieldCheck size={18} /></div><div className="prose-compact"><h3>Bekende risico’s</h3><p>{editorialProfile?.knownRisks || "Nog geen redactionele risicoanalyse."}</p><h3>Rollback</h3><p>{editorialProfile?.rollbackProcedure || "Nog geen rollbackprocedure vastgelegd."}</p></div></section></div>}
    {activeTab === "facts" && <div className="facts-workspace"><FactsMatrix detail={state.detail} />{canEdit && <ServiceOverrideManager serviceId={service.id} overrides={state.detail.overrides} onChanged={load} />}</div>}
    {activeTab === "storage" && <section className="data-surface"><div className="table-toolbar"><strong>Volumes en databases</strong></div><div className="fact-card-grid">{state.detail.volumes.map((volume) => <article key={volume.id} className="fact-card"><HardDrive size={18} /><strong>{volume.name}</strong><code>{volume.mountPath}</code><span>{volume.storageClass || "Opslag"}</span></article>)}{state.detail.databases.map((database) => <article key={database.id} className="fact-card"><Database size={18} /><strong>{database.name}</strong><code>{database.engine} {database.version}</code><span>{database.host}:{database.port ?? "intern"}</span></article>)}</div></section>}
    {activeTab === "deployments" && <section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Repository → image → runtime</p><h2>Deploymentflow</h2></div><GitBranch size={18} /></div><DeploymentEvidence detail={state.detail} /></section>}
    {activeTab === "documentation" && <section className="surface-panel documentation-panel"><BookOpenText size={28} /><h2>Redactionele servicedocumentatie</h2><p>{editorialProfile?.maintenanceNotes || "Voeg onderhoudsnotities, update- en rollbackprocedures toe via Bewerken."}</p><div className="two-column-prose"><div><h3>Updateprocedure</h3><p>{editorialProfile?.updateProcedure || "Nog niet beschreven."}</p></div><div><h3>Rollbackprocedure</h3><p>{editorialProfile?.rollbackProcedure || "Nog niet beschreven."}</p></div></div></section>}
  </main>;
}

const tabLabels: Record<Tab, string> = { overview: "Overzicht", facts: "Live facts", storage: "Opslag & data", deployments: "Deployments", documentation: "Documentatie" };

function FactsMatrix({ detail }: { detail: InfrastructureServiceDetail }) {
  const overrides = new Map(detail.overrides.map((override) => [override.fieldName, override]));
  const fact = (label: string, field: string, automaticValue: string) => {
    const override = overrides.get(field);
    return [label, override ? overrideDisplayValue(override.value) : automaticValue, override ? "Override" : "Inventaris", override ? "handmatig" : detail.service.confidence];
  };
  const rows = [
    fact("Gedetecteerde naam", "detectedName", detail.service.detectedName),
    fact("Runtimecategorie", "runtimeKind", detail.service.runtimeKind),
    fact("Runtime status", "runtimeStatus", detail.service.runtimeStatus),
    fact("Image", "imageReference", detail.service.imageReference),
    fact("Health", "health", detail.service.health),
    ["Presence", detail.service.presence, "Inventaris", detail.service.confidence],
    ...detail.endpoints.map((endpoint) => ["Endpoint", endpoint.url || `${endpoint.host}:${endpoint.publishedPort ?? endpoint.targetPort ?? "—"}`, "Inventaris", endpoint.provenance.confidence]),
    ...detail.networks.map((network) => ["Netwerk", `${network.name} · ${network.driver}`, "Inventaris", network.provenance.confidence])
  ];
  {/* tabIndex={0} on .table-scroll: a real axe "scrollable-region-focusable"
      (WCAG 2.1.1/2.1.3) violation found on a narrow viewport during the V2-M4 audit —
      see the identical fix/note in components/DataTable.tsx. */}
  return <section className="data-surface"><div className="table-toolbar"><strong>Live en inventarisfacts</strong><span>{rows.length} facts</span></div><div className="table-scroll" tabIndex={0}><table className="data-table"><thead><tr><th>Fact</th><th>Waarde</th><th>Bron</th><th>Confidence</th></tr></thead><tbody>{rows.map((row, index) => <tr key={`${row[0]}-${index}`}><td><strong>{row[0]}</strong></td><td><code>{row[1]}</code></td><td><span className={row[2] === "Override" ? "source-chip overridden" : "source-chip automated"}>{row[2]}</span></td><td>{row[3]}</td></tr>)}</tbody></table></div></section>;
}

function EditServiceDialog({ detail, onSaved }: { detail: InfrastructureServiceDetail; onSaved: (detail: InfrastructureServiceDetail) => void }) {
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [projects, setProjects] = useState<ProjectListResponse["items"]>([]);
  const profile = detail.editorialProfile;
  useEffect(() => { if (!open) return; let cancelled = false; apiGet<ProjectListResponse>("/api/v1/projects?limit=100").then((response) => { if (!cancelled) setProjects(response.items); }).catch(() => undefined); return () => { cancelled = true; }; }, [open]);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setSaving(true); setError(null);
    const form = new FormData(event.currentTarget);
    const text = (name: string) => { const value = form.get(name); return typeof value === "string" ? value : ""; };
    try {
      const updated = await apiPut<InfrastructureServiceDetail>(`/api/v1/infrastructure/services/${detail.service.id}/editorial-profile`, {
        displayName: text("displayName"), summary: text("summary"), category: text("category"), purpose: text("purpose"), ownerId: text("ownerId") || null, projectId: text("projectId") || null,
        repositoryUrl: text("repositoryUrl"), liveUrl: text("liveUrl"), backupStatus: text("backupStatus"), monitoringUrl: text("monitoringUrl"),
        maintenanceNotes: text("maintenanceNotes"), knownRisks: text("knownRisks"), updateProcedure: text("updateProcedure"), rollbackProcedure: text("rollbackProcedure"),
        tags: text("tags").split(",").map((tag) => tag.trim()).filter(Boolean), isFavorite: form.get("isFavorite") === "on", isHidden: form.get("isHidden") === "on", isArchived: form.get("isArchived") === "on"
      }, ifMatchHeader(detail.editorialETag));
      onSaved(updated); setOpen(false);
    } catch (caught) { setError(caught instanceof Error ? caught.message : "Opslaan is mislukt."); } finally { setSaving(false); }
  }
  return <Dialog.Root open={open} onOpenChange={setOpen}><Dialog.Trigger asChild><button className="button primary" type="button"><Pencil aria-hidden="true" size={15} />Bewerken</button></Dialog.Trigger><Dialog.Portal><Dialog.Overlay className="dialog-overlay" /><Dialog.Content className="editorial-dialog"><div className="dialog-heading"><div><p className="eyebrow">Redactionele laag</p><Dialog.Title>Serviceprofiel bewerken</Dialog.Title><Dialog.Description>Inventarisfacts blijven ongewijzigd; dit is menselijke context.</Dialog.Description></div><Dialog.Close className="icon-button" aria-label="Sluiten"><X size={18} /></Dialog.Close></div>{error && <div className="form-error-summary" role="alert">{error}</div>}<form onSubmit={(event) => { void submit(event); }}><div className="form-grid"><label>Menselijke naam<input name="displayName" defaultValue={profile?.displayName || detail.service.detectedName} /></label><label>Categorie<select name="category" defaultValue={profile?.category ?? ""}><option value="">Niet ingesteld</option>{infrastructureCategoryOptions.map((value) => <option key={value} value={value}>{infrastructureCategoryLabels[value]}</option>)}</select></label><label className="full">Samenvatting<textarea name="summary" rows={3} defaultValue={profile?.summary} /></label><label className="full">Doel<textarea name="purpose" rows={2} defaultValue={profile?.purpose} /></label><label>Project<select name="projectId" defaultValue={profile?.projectId ?? ""}><option value="">Niet gekoppeld</option>{projects.map((project) => <option key={project.id} value={project.id}>{project.name}</option>)}</select></label><label>Eigenaar<OwnerPicker name="ownerId" defaultValue={profile?.ownerId} aria-label="Eigenaar zoeken op naam of e-mail" /></label><label>Repository<input name="repositoryUrl" type="url" defaultValue={profile?.repositoryUrl} /></label><label>Live URL<input name="liveUrl" type="url" defaultValue={profile?.liveUrl} /></label><label>Back-upstatus<select name="backupStatus" defaultValue={profile?.backupStatus ?? ""}><option value="">Niet ingesteld</option>{infrastructureBackupStatusOptions.map((value) => <option key={value} value={value}>{infrastructureBackupStatusLabels[value]}</option>)}</select></label><label>Monitoring URL<input name="monitoringUrl" type="url" defaultValue={profile?.monitoringUrl} /></label><label className="full">Onderhoudsnotities<textarea name="maintenanceNotes" rows={3} defaultValue={profile?.maintenanceNotes} /></label><label className="full">Bekende risico’s<textarea name="knownRisks" rows={3} defaultValue={profile?.knownRisks} /></label><label className="full">Updateprocedure<textarea name="updateProcedure" rows={3} defaultValue={profile?.updateProcedure} /></label><label className="full">Rollbackprocedure<textarea name="rollbackProcedure" rows={3} defaultValue={profile?.rollbackProcedure} /></label><label className="full">Tags<input name="tags" defaultValue={profile?.tags.join(", ")} /></label><label className="checkbox-label"><input type="checkbox" name="isFavorite" defaultChecked={profile?.isFavorite} />Favoriet</label><label className="checkbox-label"><input type="checkbox" name="isHidden" defaultChecked={profile?.isHidden} />Verbergen in catalogus</label><label className="checkbox-label"><input type="checkbox" name="isArchived" defaultChecked={profile?.isArchived} />Archiveren</label></div><div className="dialog-actions"><Dialog.Close className="button secondary" type="button">Annuleren</Dialog.Close><button className="button primary" type="submit" disabled={saving}>{saving ? "Opslaan…" : "Wijzigingen opslaan"}</button></div></form></Dialog.Content></Dialog.Portal></Dialog.Root>;
}
