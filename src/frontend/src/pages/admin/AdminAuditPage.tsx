import { useMemo, useState } from "react";
import { Link } from "react-router";
import { useAdminAuditPage } from "../../api/adminQueries";
import type { AdminAuditItem } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

export default function AdminAuditPage() {
  useDocumentTitle("Beheeraudit");
  const [cursors, setCursors] = useState<Array<number | null>>([null]);
  const [filter, setFilter] = useState("");
  const [actorFilter, setActorFilter] = useState("all");
  const before = cursors.at(-1) ?? null;
  const audit = useAdminAuditPage(before);
  const items = useMemo(() => {
    const query = filter.trim().toLowerCase();
    return (audit.data?.items ?? []).filter((item) => (actorFilter === "all" || item.actorKind === actorFilter) && (!query || `${item.actorKind} ${item.actorId ?? ""} ${item.source} ${item.action} ${item.targetType ?? ""} ${item.targetId ?? ""} ${item.summary} ${item.correlationId ?? ""}`.toLowerCase().includes(query)));
  }, [actorFilter, audit.data?.items, filter]);

  if (audit.isPending && !audit.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Beheeraudit laden…" /></main>;
  if (audit.isError && !audit.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Beheeraudit is niet bereikbaar." onRetry={() => void audit.refetch()} /></main>;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-audit-page">
    <PageHeader eyebrow="Beheer · Audit" title="Beheeraudit" description="Append-only auditgebeurtenissen voor beveiligings- en beheeracties, rechtstreeks uit de beheer-API." />
    {audit.isError && <p role="alert" className="form-error-summary">Vernieuwen is mislukt. De zichtbare gebeurtenissen komen uit de laatst geladen serverpagina.</p>}
    <section className="surface-panel admin-section" aria-labelledby="audit-events-title">
      <div className="section-heading"><div><p className="eyebrow">Beveiligings- en beheertrail</p><h2 id="audit-events-title">Gebeurtenissen</h2><p>Maximaal 100 gebeurtenissen per serverpagina. Alleen velden uit het auditcontract worden getoond.</p></div><button type="button" className="secondary-action" disabled={audit.isFetching} onClick={() => void audit.refetch()}>{audit.isFetching ? "Vernieuwen…" : "Vernieuwen"}</button></div>
      <div className="admin-audit-filters"><div className="field"><label htmlFor="audit-actor-filter">Actortype</label><select id="audit-actor-filter" value={actorFilter} onChange={(event) => setActorFilter(event.target.value)}><option value="all">Alle actors</option><option value="User">Gebruiker</option><option value="ServiceAccount">Serviceaccount</option><option value="System">Systeem</option></select></div><div className="field admin-audit-filter"><label htmlFor="audit-filter">Zoek actor, bron, actie of doel</label><input id="audit-filter" value={filter} onChange={(event) => setFilter(event.target.value)} /></div></div>
      {items.length === 0 ? <div className="large-empty"><h3>{audit.data?.items.length ? "Geen gebeurtenissen gevonden" : "Geen auditgebeurtenissen"}</h3><p>{audit.data?.items.length ? "Pas de filtertekst aan." : "De server heeft geen gebeurtenissen op deze pagina geregistreerd."}</p></div> : <ol className="admin-audit-list">
        {items.map((item) => <AuditRow key={item.id} item={item} />)}
      </ol>}
      <nav className="admin-pagination" aria-label="Auditpagina's">
        <button type="button" className="secondary-action" disabled={cursors.length <= 1 || audit.isFetching} onClick={() => setCursors((current) => current.slice(0, -1))}>Nieuwere gebeurtenissen</button>
        <span>Pagina {cursors.length}</span>
        <button type="button" className="secondary-action" disabled={audit.isFetching || audit.data?.nextCursor == null} onClick={() => audit.data?.nextCursor != null && setCursors((current) => [...current, audit.data.nextCursor])}>Oudere gebeurtenissen</button>
      </nav>
    </section>
  </main>;
}

function AuditRow({ item }: { item: AdminAuditItem }) {
  const href = targetHref(item);
  return <li className="admin-audit-row">
    <div className="admin-audit-main"><strong>{item.summary}</strong><p>{item.action}{item.targetType ? ` · ${item.targetType}` : ""}</p>{href ? <Link to={href}>Doel openen: {item.targetType}</Link> : item.targetType && <span>Doel: {item.targetType}{item.targetId ? ` · ${item.targetId}` : ""}</span>}</div>
    <dl className="admin-audit-meta"><div><dt>Actor</dt><dd>{item.actorKind}{item.actorId ? ` · ${item.actorId}` : ""}</dd></div><div><dt>Bron</dt><dd>{item.source}</dd></div><div><dt>Tijd</dt><dd><time dateTime={item.occurredAt}>{new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(item.occurredAt))}</time></dd></div>{item.correlationId && <div><dt>Correlatie-ID</dt><dd><code>{item.correlationId}</code></dd></div>}</dl>
  </li>;
}

function targetHref(item: AdminAuditItem) {
  if (!item.targetId) return null;
  const id = encodeURIComponent(item.targetId);
  switch (item.targetType?.toLowerCase()) {
    case "page": return `/knowledge/${id}`;
    case "project": return `/projects/${id}`;
    case "runbook": return `/runbooks/${id}`;
    default: return null;
  }
}
