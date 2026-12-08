import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { apiPost } from "../../api/client";
import { adminQueryKeys, useStagingCleanupStatus, useSystemInfo } from "../../api/adminQueries";
import type { RunStagingCleanupResponse } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

export default function AdminSystemPage() {
  useDocumentTitle("Systeembeheer");
  const client = useQueryClient();
  const info = useSystemInfo();
  const cleanup = useStagingCleanupStatus();
  const [runResult, setRunResult] = useState<RunStagingCleanupResponse | null>(null);
  const runCleanup = useMutation({
    mutationFn: (dryRun: boolean) => apiPost<RunStagingCleanupResponse>("/api/v1/admin/staging-cleanup/run", { dryRun }),
    onSuccess: async (result) => { setRunResult(result); await client.invalidateQueries({ queryKey: adminQueryKeys.stagingCleanup }); },
    onError: () => setRunResult(null)
  });

  if (info.isPending && cleanup.isPending) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Systeeminformatie laden…" /></main>;
  if (info.isError && cleanup.isError) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Systeembeheerinformatie is niet bereikbaar." onRetry={() => { void info.refetch(); void cleanup.refetch(); }} /></main>;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-system-page">
    <PageHeader eyebrow="Beheer · Systeem" title="Systeem en opschoning" description="Bekijk de gerapporteerde runtime-identiteit en staging-cleanup-status." />
    {info.isError && <p role="alert" className="form-error-summary">Systeeminformatie niet bereikbaar; runtime-identiteit onbekend.</p>}
    {info.data && <section className="surface-panel admin-section" aria-labelledby="system-info-title">
      <h2 id="system-info-title">Runtime-identiteit</h2>
      <dl className="definition-list">
        <div><dt>Product en versie</dt><dd>{info.data.product} · {info.data.version}</dd></div>
        <div><dt>Omgeving</dt><dd>{info.data.environment}</dd></div>
        <div><dt>Commit</dt><dd>{info.data.commit}</dd></div>
        <div><dt>Database schema</dt><dd>{info.data.schemaVersion}</dd></div>
        <div><dt>Locale en tijdzone</dt><dd>{info.data.primaryLocale} · {info.data.timeZone}</dd></div>
        <div><dt>Semantische releaseversie</dt><dd>{releaseValue(info.data.release.semanticVersion)}</dd></div>
        <div><dt>Releasetag</dt><dd>{releaseValue(info.data.release.releaseTag)}</dd></div>
        <div><dt>Broncommit (SHA)</dt><dd>{releaseValue(info.data.release.sourceCommit)}</dd></div>
        <div><dt>Image repository</dt><dd>{releaseValue(info.data.release.imageRepository)}</dd></div>
        <div><dt>Image tag</dt><dd>{releaseValue(info.data.release.imageTag)}</dd></div>
        <div><dt>Image ID</dt><dd>{releaseValue(info.data.release.imageId)}</dd></div>
        <div><dt>Image digest</dt><dd>{releaseValue(info.data.release.imageDigest)}</dd></div>
        <div><dt>Buildtijd</dt><dd>{releaseTimestamp(info.data.release.buildTimestamp)}</dd></div>
        <div><dt>Deploytijd</dt><dd>{releaseTimestamp(info.data.release.deploymentTimestamp)}</dd></div>
        <div><dt>OpenAPI-versie</dt><dd>{releaseValue(info.data.release.openApiVersion)}</dd></div>
        <div><dt>OpenAPI-hash</dt><dd><code>{releaseValue(info.data.release.openApiHash)}</code></dd></div>
        <div><dt>Frontend-buildhash</dt><dd><code>{releaseValue(info.data.release.frontendBuildHash)}</code></dd></div>
        <div><dt>Database migraties</dt><dd>{releaseValue(info.data.release.databaseMigrationRange)}</dd></div>
        <div><dt>Inventarissnapshot-ID</dt><dd><code>{releaseValue(info.data.release.inventorySnapshotId)}</code></dd></div>
        <div><dt>Back-up-ID</dt><dd><code>{releaseValue(info.data.release.backupId)}</code></dd></div>
        <div><dt>Repositoryvergelijking</dt><dd>Onbekend</dd></div>
        <div><dt>Uptime</dt><dd>{formatUptime(info.data.uptimeSeconds)}</dd></div>
      </dl>
    </section>}
    {cleanup.isError && <p role="alert" className="form-error-summary">Staging-cleanup-status niet bereikbaar; opschoontoestand onbekend.</p>}
    {cleanup.data && <section className="surface-panel admin-section" aria-labelledby="staging-cleanup-title">
      <div className="section-heading"><div><p className="eyebrow">Achtergrondonderhoud</p><h2 id="staging-cleanup-title">Staging-cleanup</h2><p>Deze taak ruimt alleen verlopen pagina-aanmaaksessies en hun niet-gedeelde attachmentreferenties op.</p></div></div>
      <dl className="definition-list">
        <div><dt>Open sessies</dt><dd>{cleanup.data.activeSessionCount}</dd></div>
        <div><dt>Verlopen, wachtend op cleanup</dt><dd>{cleanup.data.expiredPendingCleanupCount}</dd></div>
        <div><dt>Cleanup actief</dt><dd>{cleanup.data.runInProgress ? "Ja" : "Nee"}</dd></div>
        <div><dt>Laatste start</dt><dd>{formatDate(cleanup.data.lastRunStartedAt)}</dd></div>
        <div><dt>Laatste voltooiing</dt><dd>{formatDate(cleanup.data.lastRunCompletedAt)}</dd></div>
        <div><dt>Trigger</dt><dd>{cleanup.data.lastRunTrigger ?? "Nog geen geregistreerde run"}</dd></div>
      </dl>
      {cleanup.data.lastResult && <CleanupResult title="Laatste geregistreerde run" result={cleanup.data.lastResult} />}
      <div className="admin-token-actions">
        <button type="button" className="secondary-action" disabled={runCleanup.isPending} onClick={() => runCleanup.mutate(true)}>{runCleanup.isPending ? "Bezig…" : "Voorbeeld uitvoeren"}</button>
        <button type="button" className="primary-action" disabled={runCleanup.isPending || cleanup.data.runInProgress} onClick={() => runCleanup.mutate(false)}>{runCleanup.isPending ? "Bezig…" : "Cleanup uitvoeren"}</button>
      </div>
      {runCleanup.isError && <p role="alert" className="form-error-summary">Cleanup kon niet worden uitgevoerd.</p>}
      {runResult && <CleanupResult title={runResult.dryRun ? "Voorbeeldresultaat" : "Uitgevoerde run"} result={runResult.result} />}
    </section>}
  </main>;
}

function CleanupResult({ title, result }: { title: string; result: RunStagingCleanupResponse["result"] }) {
  return <div className="admin-token-panel"><h3>{title}</h3><ul>
    <li>Sessies verlopen: {result.sessionsExpired}</li><li>Sessies geclaimd: {result.sessionsClaimed}</li><li>Concurrent verloren: {result.sessionsLostRace}</li><li>Attachmentreferenties verwijderd: {result.attachmentReferencesRemoved}</li><li>Losse blobs verwijderd: {result.blobsRemoved}</li>
  </ul>{result.warnings.length > 0 && <div role="note"><strong>Waarschuwingen</strong><ul>{result.warnings.map((warning, index) => <li key={`${index}-${warning}`}>{warning}</li>)}</ul></div>}</div>;
}

function formatDate(value: string | null) { return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Nog niet"; }
function releaseValue(value: string | null) { return value ?? "Onbekend"; }
function releaseTimestamp(value: string | null) { return value ? formatDate(value) : "Onbekend"; }
function formatUptime(seconds: number) { const days = Math.floor(seconds / 86400); const hours = Math.floor(seconds % 86400 / 3600); const minutes = Math.floor(seconds % 3600 / 60); return `${days} d · ${hours} u · ${minutes} min`; }
