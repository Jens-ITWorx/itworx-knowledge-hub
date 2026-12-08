import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router";
import { apiPost, apiPut, ifMatchHeader } from "../../api/client";
import type { BackupSummary, TrashPurgeResponse } from "../../api/adminTypes";
import { adminQueryKeys, useAdminBackups, useAdminBackupStatus } from "../../api/adminQueries";
import type { AdminJob, BackupStatusResponse } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

export default function AdminBackupsPage() {
  useDocumentTitle("Back-ups en retentie");
  const client = useQueryClient();
  const backups = useAdminBackups();
  const backupStatus = useAdminBackupStatus();
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [confirmPurge, setConfirmPurge] = useState(false);
  const createBackup = useMutation({
    mutationFn: () => apiPost<AdminJob>("/api/v1/jobs/backups", {}, { "Idempotency-Key": createIdempotencyKey() }),
    onSuccess: async (job) => { setMessage(`Back-uptaak ${job.id} is ingepland.`); setError(null); await client.invalidateQueries({ queryKey: adminQueryKeys.jobs }); },
    onError: () => { setError("Back-uptaak inplannen is mislukt."); setMessage(null); }
  });
  const protectBackup = useMutation({
    mutationFn: ({ backup, protected: shouldProtect }: { backup: BackupSummary; protected: boolean }) => apiPut<unknown>(`/api/v1/admin/backups/${encodeURIComponent(backup.backupId)}/protection`, { protected: shouldProtect }, ifMatchHeader(backup.protectionETag)),
    onSuccess: async () => { setMessage("Back-upbescherming bijgewerkt."); setError(null); await Promise.all([client.invalidateQueries({ queryKey: adminQueryKeys.backups }), client.invalidateQueries({ queryKey: adminQueryKeys.backupStatus })]); },
    onError: () => { setError("Back-upbescherming kon niet worden gewijzigd. Vernieuw de lijst en probeer opnieuw."); setMessage(null); }
  });
  const purgeTrash = useMutation({
    mutationFn: () => apiPost<TrashPurgeResponse>("/api/v1/admin/trash/purge"),
    onSuccess: (result) => { setConfirmPurge(false); setMessage(result.purgedCount === 0 ? "Geen pagina's kwamen in aanmerking voor definitieve verwijdering." : `${result.purgedCount} pagina('s) definitief verwijderd na afloop van de bewaartermijn.`); setError(null); },
    onError: () => { setError("Prullenbak legen is mislukt."); setMessage(null); }
  });

  if (backups.isPending && !backups.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Back-ups laden…" /></main>;
  if (backups.isError && !backups.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Back-ups konden niet worden geladen." onRetry={() => void backups.refetch()} /></main>;

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-backups-page">
    <PageHeader eyebrow="Beheer · Herstelbaarheid" title="Back-ups en retentie" description="Bekijk geregistreerde applicatieback-ups, bescherming en herstelbewijs." actions={<button type="button" className="button primary" disabled={createBackup.isPending} onClick={() => createBackup.mutate()}>{createBackup.isPending ? "Taak inplannen…" : "Back-uptaak inplannen"}</button>} />
    {message && <p role="status" className="form-success">{message}</p>}{error && <p role="alert" className="form-error-summary">{error}</p>}
    {backupStatus.isError && <p role="alert" className="form-error-summary">Back-upverwachtingen en herstelbewijs konden niet worden geladen; de status is onbekend.</p>}
    {backupStatus.data && <BackupStatus status={backupStatus.data} />}
    <section className="surface-panel admin-section" aria-labelledby="backup-list-title">
      <div className="section-heading"><div><p className="eyebrow">Geregistreerde kopieën</p><h2 id="backup-list-title">Back-ups</h2></div></div>
      {backups.data?.items.length === 0 ? <p>Nog geen applicatieback-ups geregistreerd.</p> : <div className="admin-list" aria-label="Back-uplijst">{backups.data?.items.map((backup) => <BackupRow key={backup.backupId} backup={backup} pending={protectBackup.isPending} onProtectionChange={(protectedValue) => protectBackup.mutate({ backup, protected: protectedValue })} />)}</div>}
    </section>
    <section className="surface-panel admin-section" aria-labelledby="trash-title">
      <div className="section-heading"><div><p className="eyebrow">Opschonen</p><h2 id="trash-title">Prullenbak</h2><p>Verwijdert definitief alleen pagina's waarvan de bewaartermijn is verstreken. Pagina's binnen hun bewaartermijn blijven ongemoeid.</p></div></div>
      {confirmPurge ? <div className="admin-purge-confirmation" role="group" aria-label="Definitieve verwijdering bevestigen">
        <p>Dit verwijdert definitief alleen pagina's waarvan de bewaartermijn is verstreken. Deze actie kan niet ongedaan worden gemaakt.</p>
        <button type="button" className="secondary-action" disabled={purgeTrash.isPending} onClick={() => setConfirmPurge(false)}>Annuleren</button>
        <button type="button" className="primary-action" disabled={purgeTrash.isPending} onClick={() => purgeTrash.mutate()}>{purgeTrash.isPending ? "Bezig…" : "Bevestig definitieve verwijdering"}</button>
      </div> : <button type="button" className="secondary-action" disabled={purgeTrash.isPending} onClick={() => setConfirmPurge(true)}>Prullenbak legen</button>}
    </section>
    {message?.includes("Back-uptaak") && <p className="context-callout" role="status">Volg de taak op de pagina <Link to="/admin/jobs">Achtergrondtaken</Link>.</p>}
    <p className="context-callout" role="note">De status toont opgeslagen integriteits- en herstelbewijzen. De externe planner voert back-ups uit; de hub voert geen restore uit via de webinterface.</p>
  </main>;
}

function BackupRow({ backup, pending, onProtectionChange }: { backup: BackupSummary; pending: boolean; onProtectionChange: (protectedValue: boolean) => void }) {
  return <article className="admin-row admin-backup-row"><div><strong>{backup.backupId}</strong><span>{formatDate(backup.createdAt)} · {formatBytes(backup.totalSizeBytes)}</span><small>{backup.totalRowCount} rijen · {backup.attachmentCount} bijlagen · schema {backup.schemaVersion} · {backup.productVersion}</small><small>Integriteit: {formatDate(backup.integrityVerifiedAt)} · hersteltest: {formatDate(backup.restoreVerifiedAt)} · resultaat: {backup.lastRestoreSucceeded === null ? "onbekend" : backup.lastRestoreSucceeded ? "geslaagd" : "mislukt"}</small></div><div className="admin-token-actions"><span className={`status-chip${backup.protected ? " warning" : ""}`}>{backup.protected ? "Beschermd" : "Retentie toegestaan"}</span><button type="button" className="secondary-action" disabled={pending} onClick={() => onProtectionChange(!backup.protected)}>{backup.protected ? "Bescherming verwijderen" : "Back-up beschermen"}</button></div></article>;
}

function formatDate(value: string | null) { return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Geen bewijs geregistreerd"; }
function formatBytes(value: number) { if (value < 1024) return `${value} B`; if (value < 1024 * 1024) return `${(value / 1024).toFixed(1)} KB`; return `${(value / (1024 * 1024)).toFixed(1)} MB`; }
function createIdempotencyKey() { return globalThis.crypto?.randomUUID?.() ?? `backup-${Date.now()}-${Math.random().toString(16).slice(2)}`; }

function BackupStatus({ status }: { status: BackupStatusResponse }) {
  return <section className="surface-panel admin-section admin-backup-status" aria-labelledby="backup-status-title">
    <h2 id="backup-status-title">Back-upstatus en herstelvertrouwen</h2>
    {status.state === "Failing" && (
      <p role="alert" className="form-error-summary">De laatste back-uppoging is mislukt{status.lastFailedBackupAt ? ` (${formatDate(status.lastFailedBackupAt)})` : ""}, na de laatste geslaagde back-up. Bekijk de taak onder Taken en start zo nodig handmatig een nieuwe back-up.</p>
    )}
    {status.schedulerState && status.schedulerState !== "Disabled" && status.schedulerState !== "Active" && (
      <p role="alert" className="form-error-summary">De interne planning is ingeschakeld maar kan niet draaien: {status.schedulerMessage ?? "onbekende reden"}</p>
    )}
    <p role={status.state === "Current" && status.restoreConfidence === "Verified" ? "status" : "note"} className="context-callout">Status: {backupStateLabel(status.state)} · herstelvertrouwen: {restoreConfidenceLabel(status.restoreConfidence)}{status.lastVerifiedRestoreAt ? ` · laatst volledig hersteld en geverifieerd ${formatDate(status.lastVerifiedRestoreAt)}` : " · geen geregistreerde volledige herstelverificatie"}</p>
    <dl className="definition-list">
      <div><dt>Plannerbevoegdheid</dt><dd>{status.scheduleAuthority === "Application" ? "Interne planning van de hub" : "Extern"}</dd></div>
      <div><dt>{status.scheduleAuthority === "Application" ? "Schema" : "Extern schema"}</dt><dd>{status.scheduleDescription || "Niet gerapporteerd"}</dd></div>
      <div><dt>Volgende door de hub geplande run</dt><dd>{status.nextScheduledRun ? formatDate(status.nextScheduledRun) : "Geen hubplanning actief"}</dd></div>
      {status.scheduleAuthority === "Application" && <div><dt>Taak voor dit interval</dt><dd>{jobStatusLabel(status.currentIntervalJobStatus ?? null)}</dd></div>}
      <div><dt>Verwacht uiterlijk</dt><dd>{status.nextExpectedBy ? formatDate(status.nextExpectedBy) : "Onbekend"}</dd></div>
      <div><dt>Laatste succesvolle back-up</dt><dd>{status.lastSuccessfulBackupAt ? formatDate(status.lastSuccessfulBackupAt) : "Geen geregistreerde back-up"}</dd></div>
      <div><dt>Laatste integriteitsverificatie</dt><dd>{status.lastIntegrityVerifiedAt ? formatDate(status.lastIntegrityVerifiedAt) : "Geen verificatie geregistreerd"}</dd></div>
      <div><dt>Opslag geregistreerd</dt><dd>{formatBytes(status.storedBackupBytes)} · {status.protectedCount} beschermde kopieën</dd></div>
      <div><dt>Werkelijke applicatieretentie</dt><dd>{status.applicationRetentionCount} back-ups, beschermde kopieën uitgezonderd</dd></div>
      <div><dt>Operatorverwachting</dt><dd>{status.dailyRetentionExpectation} dagelijks · {status.weeklyRetentionExpectation} wekelijks · {status.monthlyRetentionExpectation} maandelijks; deze verwachtingen worden extern beheerd.</dd></div>
      <div><dt>Verwachte interval en herstelgrens</dt><dd>Elke {status.expectedIntervalHours} uur · herstelverificatie maximaal {status.restoreVerificationMaxAgeDays} dagen oud</dd></div>
    </dl>
  </section>;
}

function backupStateLabel(state: string) {
  switch (state) { case "Current": return "Binnen verwachte interval"; case "Stale": return "Achterstallig"; case "Failing": return "Laatste poging mislukt"; default: return "Onbekend"; }
}
function jobStatusLabel(status: string | null) {
  switch (status) {
    case null: return "Nog niet ingepland (volgt bij de volgende controle)";
    case "Queued": return "In de wachtrij";
    case "Running": return "Bezig";
    case "Succeeded": return "Geslaagd";
    case "Failed": return "Mislukt na herhaalde pogingen";
    case "Cancelled": return "Geannuleerd";
    default: return status;
  }
}
function restoreConfidenceLabel(state: string) {
  switch (state) { case "Verified": return "Herstel geverifieerd"; case "Stale": return "Herstelverificatie verouderd"; default: return "Geen recente verificatie"; }
}
