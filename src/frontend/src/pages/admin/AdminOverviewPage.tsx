import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { Activity, ArchiveRestore, CircleHelp, DatabaseBackup, Server, Wrench } from "lucide-react";
import { Link, useOutletContext } from "react-router";
import { apiGet } from "../../api/client";
import { adminQueryKeys, useAdminBackups, useDataSources, usePlatformSettings, useSystemInfo } from "../../api/adminQueries";
import type { PaginatedIngestionProposals } from "../../api/intakeTypes";
import { useInfrastructureOverview } from "../../api/domainQueries";
import type { SessionResponse } from "../../api/types";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { LoadingState } from "../v2/RouteStates";

export default function AdminOverviewPage() {
  useDocumentTitle("Beheer");
  const [currentTime, setCurrentTime] = useState(0);
  const { session } = useOutletContext<{ session: SessionResponse }>();
  const system = useSystemInfo();
  const backups = useAdminBackups();
  const inventory = useInfrastructureOverview();
  const dataSources = useDataSources();
  const platform = usePlatformSettings();
  const intake = useQuery({
    queryKey: [...adminQueryKeys.all, "intake-overview"],
    queryFn: ({ signal }) => apiGet<PaginatedIngestionProposals>("/api/v1/ingestion/proposals?pageSize=50", signal),
    enabled: session.features?.ingestionProposals === true
  });

  useEffect(() => {
    const updateTime = () => setCurrentTime(Date.now());
    const initialUpdate = window.setTimeout(updateTime, 0);
    const interval = window.setInterval(updateTime, 60_000);
    return () => { window.clearTimeout(initialUpdate); window.clearInterval(interval); };
  }, []);

  const anyLoading = system.isPending || backups.isPending || inventory.isPending || dataSources.isPending || platform.isPending || (session.features?.ingestionProposals === true && intake.isPending);
  if (anyLoading && !system.data && !backups.data && !inventory.data && !dataSources.data) {
    return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Beheergegevens worden afzonderlijk gecontroleerd…" /></main>;
  }

  const inventorySnapshot = inventory.data?.latestSnapshot ?? null;
  const freshnessHours = platform.data?.inventoryFreshnessPolicy.warningAfterHours;
  const observedAt = inventorySnapshot?.capturedAt ? new Date(inventorySnapshot.capturedAt) : null;
  const inventoryIsStale = observedAt && freshnessHours !== undefined && currentTime > 0 && currentTime - observedAt.getTime() > freshnessHours * 60 * 60 * 1000;
  const latestBackup = backups.data?.items[0] ?? null;
  const pendingIntake = intake.data?.items.filter((item) => ["Received", "Analyzing", "ReadyForReview", "ChangesRequested", "Failed"].includes(item.status)).length;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-overview-page">
    <PageHeader eyebrow="Beheer" title="Control center" description="Afzonderlijke, servergerapporteerde signalen voor de applicatie en haar gegevensstromen." />
    <div className="admin-overview-grid">
      <OverviewCard icon={Server} title="Systeeminformatie" href="/admin/system" loading={system.isPending} error={system.isError}>
        {system.data ? <>
          <strong>{system.data.product} · {system.data.version}</strong>
          <span>Omgeving: {system.data.environment} · schema {system.data.schemaVersion}</span>
          <small>Commit: {system.data.commit}</small>
        </> : null}
      </OverviewCard>
      <OverviewCard icon={DatabaseBackup} title="Back-ups" href="/admin/backups" loading={backups.isPending} error={backups.isError}>
        {backups.data && (latestBackup
          ? <><strong>Laatste back-up: {formatDate(latestBackup.createdAt)}</strong><span>{latestBackup.totalRowCount} rijen · {latestBackup.attachmentCount} bijlagen</span><small>Het schema registreert geen externe plannerstatus.</small></>
          : <><strong>Geen geregistreerde back-up</strong><span>Er is nog geen applicatieback-up in de administratie.</span></>)}
      </OverviewCard>
      <OverviewCard icon={ArchiveRestore} title="Inventaris" href="/admin/inventory" loading={inventory.isPending} error={inventory.isError}>
        {inventory.data && (inventorySnapshot
          ? <><strong>{inventoryIsStale ? "Waarschuwing: snapshot is ouder dan de ingestelde grens" : "Laatste waarneming geregistreerd"}</strong><span>{formatDate(inventorySnapshot.capturedAt)} · {inventorySnapshot.serviceCount} services</span><small>{freshnessHours === undefined ? "Freshness-grens onbekend." : `Waarschuwingsgrens: ${freshnessHours} uur.`}</small></>
          : <><strong>Onbekend</strong><span>Er is nog geen inventarissnapshot ontvangen; nulwaarden betekenen geen bewijs.</span></>)}
      </OverviewCard>
      <OverviewCard icon={Activity} title="Externe gegevensbronnen" href="/admin/integrations" loading={dataSources.isPending} error={dataSources.isError}>
        {dataSources.data && (dataSources.data.items.length === 0
          ? <><strong>Geen bronwaarnemingen geregistreerd</strong><span>De actuele toestand is onbekend.</span></>
          : <><strong>{dataSources.data.items.length} bron(nen) in de eerste pagina</strong><span>{dataSources.data.items.filter((source) => source.state === "Unknown").length} met onbekende status</span><small>De connector loopt buiten de hub; waarnemingen kunnen handmatig zijn gemeld.</small></>)}
      </OverviewCard>
      {session.features?.ingestionProposals && <OverviewCard icon={CircleHelp} title="Kennisintake" href="/knowledge/intake" loading={intake.isPending} error={intake.isError}>
        {intake.data && <><strong>{pendingIntake ?? 0} voorstel(len) die aandacht kunnen vragen</strong><span>{intake.data.total} voorstel(len) in de wachtrijgegevens.</span><small>De status is afkomstig van de intake-API.</small></>}
      </OverviewCard>}
      <section className="surface-panel admin-overview-card">
        <div className="section-heading"><Wrench aria-hidden="true" size={18} /><h2>Instellingen</h2></div>
        <p>Platformbeleid, ingestellimieten en freshnessverwachtingen.</p>
        <Link to="/admin/platform">Platforminstellingen openen</Link>
      </section>
    </div>
    <p className="context-callout" role="note">Elk signaal wordt apart geladen. Een fout of ontbrekende waarneming wordt niet als gezonde status weergegeven.</p>
  </main>;
}

function OverviewCard({ icon: Icon, title, href, loading, error, children }: {
  icon: typeof Server;
  title: string;
  href: string;
  loading: boolean;
  error: boolean;
  children: React.ReactNode;
}) {
  return <section className="surface-panel admin-overview-card" aria-label={title}>
    <div className="section-heading"><Icon aria-hidden="true" size={18} /><h2>{title}</h2></div>
    {loading && !children && <p role="status">Gegevens laden…</p>}
    {error && <p role="alert">Deze gegevensbron is niet bereikbaar; status onbekend.</p>}
    {!error && children}
    <Link to={href}>Details bekijken</Link>
  </section>;
}

function formatDate(value: string) {
  return new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value));
}
