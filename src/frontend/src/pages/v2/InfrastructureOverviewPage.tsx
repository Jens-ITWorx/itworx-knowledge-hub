import { Box, Cpu, HardDrive, MemoryStick, Network, Server, ShieldCheck } from "lucide-react";
import { Link } from "react-router";
import { useInfrastructureOverview } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { MetricCard, PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { statusValueLabels } from "../../components/statusLabels";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ServerMap } from "../../visualizations/ServerMap";
import { ErrorState, LoadingState } from "./RouteStates";

const formatBytes = (value: number) => new Intl.NumberFormat("nl-BE", { style: "unit", unit: "gigabyte", maximumFractionDigits: 1 }).format(value / 1024 ** 3);

export default function InfrastructureOverviewPage() {
  useDocumentTitle("Infrastructuur");
  const query = useInfrastructureOverview();
  if (!query.data && query.isError) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Infrastructuurgegevens konden niet worden geladen." onRetry={() => { void query.refetch(); }} /></main>;
  if (!query.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState /></main>;
  const overview = query.data;
  const host = overview.hosts[0];
  const hostPresent = host?.presence === "Present";
  const systemStatus = !host
    ? "Unknown"
    : !hostPresent
      ? host.presence
      : overview.unhealthyServiceCount > 0 || overview.missingServiceCount > 0
        ? "Degraded"
        : "Healthy";
  return <main id="main-content" tabIndex={-1} className="workspace-page">
    <CachedDataNotice failed={query.isError} onRetry={() => { void query.refetch(); }} />
    <PageHeader eyebrow="Infrastructuur" title={host?.hostname ?? "Unraid-server"} description="Een traceerbaar model van host, runtime, netwerk en opslag — los van redactionele documentatie." actions={<><Link className="button secondary" to="/infrastructure/storage"><HardDrive aria-hidden="true" size={16} />Opslag</Link><Link className="button primary" to="/infrastructure/services"><Box aria-hidden="true" size={16} />Services</Link></>} />
    <section className="metric-grid">
      <MetricCard label="Status" value={host ? statusValueLabels[host.presence] ?? host.presence : "Onbekend"} detail={host?.operatingSystem || "Geen snapshot"} icon={Server} tone={hostPresent ? "positive" : host ? "warning" : "default"} />
      <MetricCard label="Processors" value={host?.logicalCpuCount ? host.logicalCpuCount : "Onbekend"} detail={host?.architecture || "Niet geïnventariseerd"} icon={Cpu} />
      <MetricCard label="Geheugen" value={host?.totalMemoryBytes ? formatBytes(host.totalMemoryBytes) : "Onbekend"} detail={host?.totalMemoryBytes ? "Totaal fysiek geheugen" : "Niet geïnventariseerd"} icon={MemoryStick} />
      <MetricCard label="Runtime security" value={hostPresent ? "Per service" : "Onbekend"} detail={hostPresent ? "Controleer de actuele runtimefacts" : "Host niet aangetroffen"} icon={ShieldCheck} />
    </section>
    <div className="two-column-grid infrastructure-grid">
      <section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Topologie</p><h2>Systeemkaart</h2></div><StatusBadge value={systemStatus} /></div><ServerMap overview={overview} /></section>
      <section className="surface-panel"><div className="section-heading"><div><p className="eyebrow">Hostfacts</p><h2>Runtimeprofiel</h2></div><span className="source-chip automated">Inventaris</span></div><dl className="fact-list"><div><dt>Hostname</dt><dd>{host?.hostname ?? "—"}</dd></div><div><dt>Besturingssysteem</dt><dd>{host?.operatingSystem || "—"}</dd></div><div><dt>Kernel</dt><dd>{host?.kernelVersion || "—"}</dd></div><div><dt>Architectuur</dt><dd>{host?.architecture || "—"}</dd></div><div><dt>Laatste observatie</dt><dd>{host ? new Date(host.lastSeenAt).toLocaleString("nl-BE") : "—"}</dd></div></dl></section>
    </div>
    <section className="surface-panel infrastructure-domains"><div className="section-heading"><div><p className="eyebrow">Domeinen</p><h2>Beheergebieden</h2></div></div><div className="entity-grid"><Link to="/infrastructure/services"><Box /><strong>Services</strong><span>{overview.serviceCount} geregistreerd</span></Link><Link to="/infrastructure/storage"><HardDrive /><strong>Opslag</strong><span>Volumes en capaciteit</span></Link><Link to="/infrastructure/services"><Network /><strong>Netwerken</strong><span>Relaties en endpoints</span></Link><Link to="/runbooks"><ShieldCheck /><strong>Herstelbaarheid</strong><span>Back-ups en runbooks</span></Link></div></section>
  </main>;
}
