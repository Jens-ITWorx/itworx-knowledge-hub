import { useEffect, useRef, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router";
import { apiPost } from "../../api/client";
import { adminQueryKeys, isTerminalJob, useAdminJob, useAdminJobs } from "../../api/adminQueries";
import type { AdminJob, AdminJobStatus } from "../../api/platformTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

export default function AdminJobsPage() {
  useDocumentTitle("Achtergrondtaken");
  const queryClient = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const selectedId = searchParams.get("jobId");
  const jobs = useAdminJobs();
  const selected = useAdminJob(selectedId);
  const selectedStatus = selected.data?.status;
  const [notice, setNotice] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [streamStatus, setStreamStatus] = useState<{ jobId: string; state: "connected" | "polling" } | null>(null);
  const eventSourceRef = useRef<EventSource | null>(null);
  const createBackup = useMutation({
    mutationFn: () => apiPost<AdminJob>("/api/v1/jobs/backups", {}, { "Idempotency-Key": createIdempotencyKey() }),
    onSuccess: async (job) => {
      setNotice("Back-uptaak is ingepland.");
      setError(null);
      await queryClient.invalidateQueries({ queryKey: adminQueryKeys.jobs });
      setSearchParams({ jobId: job.id });
    },
    onError: () => { setError("De back-uptaak kon niet worden ingepland."); setNotice(null); }
  });
  const cancelJob = useMutation({
    mutationFn: (id: string) => apiPost<AdminJob>(`/api/v1/jobs/${encodeURIComponent(id)}/cancel`),
    onSuccess: (job) => {
      applyJobSnapshot(queryClient, job);
      setNotice(job.cancelRequested ? "Annulering aangevraagd; de taak stopt zodra dit veilig kan." : "Taak bijgewerkt.");
      setError(null);
    },
    onError: () => { setError("De taak kon niet worden geannuleerd. Vernieuw de status en probeer opnieuw."); setNotice(null); }
  });

  useEffect(() => {
    if (!selectedId || typeof EventSource === "undefined") return;
    let active = true;
    const source = new EventSource(`/api/v1/jobs/${encodeURIComponent(selectedId)}/events`);
    eventSourceRef.current = source;
    const receive = (event: Event) => {
      try {
        const job = parseJobSnapshot((event as MessageEvent<string>).data);
        if (job?.id === selectedId) {
          applyJobSnapshot(queryClient, job);
          if (isTerminalJob(job.status)) {
            source.close();
            if (eventSourceRef.current === source) eventSourceRef.current = null;
            if (active) setStreamStatus({ jobId: selectedId, state: "polling" });
          }
        }
      } catch {
        // A malformed SSE event is ignored; the bounded GET poll remains active.
      }
    };
    source.addEventListener("job", receive);
    source.addEventListener("progress", receive);
    source.addEventListener("terminal", receive);
    source.onopen = () => { if (active) setStreamStatus({ jobId: selectedId, state: "connected" }); };
    source.onerror = () => {
      source.close();
      if (eventSourceRef.current === source) eventSourceRef.current = null;
      if (active) setStreamStatus({ jobId: selectedId, state: "polling" });
    };
    return () => {
      active = false;
      source.close();
      if (eventSourceRef.current === source) eventSourceRef.current = null;
    };
  }, [queryClient, selectedId]);

  useEffect(() => {
    if (selectedId && selectedStatus && isTerminalJob(selectedStatus)) {
      eventSourceRef.current?.close();
      eventSourceRef.current = null;
    }
  }, [selectedId, selectedStatus]);

  if (jobs.isPending && !jobs.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Achtergrondtaken laden…" /></main>;
  if (jobs.isError && !jobs.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Achtergrondtaken konden niet worden geladen." onRetry={() => void jobs.refetch()} /></main>;

  const orderedJobs = [...(jobs.data?.items ?? [])].sort((left, right) => right.createdAt.localeCompare(left.createdAt));
  const jobById = selected.data ?? orderedJobs.find((job) => job.id === selectedId) ?? null;
  const streamState = !selectedId || typeof EventSource === "undefined"
    ? "polling"
    : streamStatus?.jobId === selectedId ? streamStatus.state : "connecting";

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-jobs-page">
    <PageHeader eyebrow="Beheer · Achtergrondtaken" title="Achtergrondtaken" description="Volg begrensde serverwerkstromen. Voortgang komt uit opgeslagen taakstatus; SSE wordt aangevuld met periodiek ophalen." actions={<button type="button" className="button primary" disabled={createBackup.isPending} onClick={() => createBackup.mutate()}>{createBackup.isPending ? "Back-up inplannen…" : "Back-uptaak inplannen"}</button>} />
    {notice && <p className="form-success" role="status">{notice}</p>}{error && <p className="form-error-summary" role="alert">{error}</p>}
    {selectedId && selected.isError && <p role="alert" className="form-error-summary">Taakdetails zijn niet bereikbaar. Automatische polling blijft actief.</p>}
    {selectedId && selected.isPending && !selected.data && <p role="status">Taakdetails laden…</p>}
    {jobById && <section className="surface-panel admin-section admin-job-detail" aria-labelledby="selected-job-title">
      <div className="section-heading"><div><p className="eyebrow">Taakdetails</p><h2 id="selected-job-title">{jobTypeLabel(jobById.type)} · {statusLabel(jobById.status)}</h2><p>Taak-ID <code>{jobById.id}</code>{jobById.correlationId ? ` · correlatie ${jobById.correlationId}` : ""}</p></div><button type="button" className="secondary-action" onClick={() => setSearchParams({})}>Details sluiten</button></div>
      {!isTerminalJob(jobById.status) && <p className="secondary-text" role="status">{streamState === "connected" ? "Realtime taakupdates ontvangen." : streamState === "connecting" ? "Realtime taakverbinding wordt geopend; periodiek ophalen blijft actief." : "Realtime taakupdates niet beschikbaar; status wordt periodiek opgehaald."}</p>}
      <JobProgress job={jobById} />
      <dl className="definition-list">
        <div><dt>Aangemaakt</dt><dd>{formatDate(jobById.createdAt)}</dd></div><div><dt>Gestart</dt><dd>{formatDate(jobById.startedAt)}</dd></div><div><dt>Voltooid</dt><dd>{formatDate(jobById.completedAt)}</dd></div>
        <div><dt>Verwerkt</dt><dd>{jobById.processed} / {jobById.total}</dd></div><div><dt>Bijgewerkt / aangemaakt</dt><dd>{jobById.succeeded}</dd></div><div><dt>Overgeslagen</dt><dd>{jobById.skipped}</dd></div><div><dt>Mislukt</dt><dd>{jobById.failed}</dd></div>
      </dl>
      {jobById.cancelRequested && !isTerminalJob(jobById.status) && <p role="status">Annulering is aangevraagd en wordt door de worker verwerkt.</p>}
      {jobById.errors.length > 0 && <section className="admin-job-errors" aria-labelledby="job-errors-title"><h3 id="job-errors-title">Geregistreerde fouten</h3><ul>{jobById.errors.map((item, index) => <li key={`${item.itemId ?? "item"}-${item.code}-${index}`}><strong>{item.code}</strong>: {item.message}{item.itemId && <small> · item {item.itemId}</small>}</li>)}</ul></section>}
      {(jobById.status === "queued" || jobById.status === "running") && !jobById.cancelRequested && <button type="button" className="secondary-action" disabled={cancelJob.isPending} onClick={() => cancelJob.mutate(jobById.id)}>{cancelJob.isPending ? "Annulering aanvragen…" : "Taak annuleren"}</button>}
    </section>}
    <section className="surface-panel admin-section" aria-labelledby="job-list-title">
      <div className="section-heading"><div><p className="eyebrow">Maximaal 50 meest recente taken</p><h2 id="job-list-title">Taakgeschiedenis</h2></div><button type="button" className="secondary-action" disabled={jobs.isFetching} onClick={() => void jobs.refetch()}>{jobs.isFetching ? "Vernieuwen…" : "Vernieuwen"}</button></div>
      {orderedJobs.length === 0 ? <div className="large-empty"><h3>Geen achtergrondtaken</h3><p>Ingeplande cursustags en back-ups verschijnen hier met hun serverstatus.</p><Link to="/admin/knowledge">Cursustagtaak inplannen</Link></div> : <div className="admin-list admin-job-list" aria-label="Achtergrondtaken">
        {orderedJobs.map((job) => <article className="admin-row admin-job-row" key={job.id}>
          <div><strong>{jobTypeLabel(job.type)}</strong><span>{statusLabel(job.status)}{job.cancelRequested && !isTerminalJob(job.status) ? " · annulering aangevraagd" : ""} · {formatDate(job.createdAt)}</span><small>{job.processed} / {job.total} verwerkt · {job.succeeded} geslaagd · {job.skipped} overgeslagen · {job.failed} fouten</small><JobProgress job={job} /></div>
          <div className="admin-token-actions"><button type="button" className="secondary-action" aria-pressed={job.id === selectedId} onClick={() => setSearchParams({ jobId: job.id })}>Details</button>{(job.status === "queued" || job.status === "running") && !job.cancelRequested && <button type="button" className="secondary-action" disabled={cancelJob.isPending} onClick={() => cancelJob.mutate(job.id)}>Annuleren</button>}</div>
        </article>)}
      </div>}
    </section>
  </main>;
}

function JobProgress({ job }: { job: AdminJob }) {
  const progress = Math.max(0, Math.min(100, job.progress));
  return <div className="admin-job-progress">
    <div className="admin-job-progress-label"><span>{isTerminalJob(job.status) ? "Eindvoortgang" : "Voortgang"}</span><strong>{progress}%</strong></div>
    <progress aria-label={`${jobTypeLabel(job.type)} ${progress}% voltooid`} value={progress} max={100}>{progress}%</progress>
  </div>;
}

function applyJobSnapshot(client: ReturnType<typeof useQueryClient>, job: AdminJob) {
  client.setQueryData(adminQueryKeys.job(job.id), job);
  client.setQueryData<{ items: AdminJob[] }>(adminQueryKeys.jobs, (current) => {
    if (!current) return { items: [job] };
    const exists = current.items.some((item) => item.id === job.id);
    return { items: (exists ? current.items.map((item) => item.id === job.id ? job : item) : [job, ...current.items]).slice(0, 50) };
  });
}

function parseJobSnapshot(data: string): AdminJob | null {
  const value: unknown = JSON.parse(data);
  if (typeof value !== "object" || value === null || Array.isArray(value)) return null;
  const job = value as Record<string, unknown>;
  const statuses: AdminJobStatus[] = ["queued", "running", "succeeded", "partially_succeeded", "failed", "cancelled"];
  const counters = ["progress", "total", "processed", "succeeded", "skipped", "failed"];
  if (typeof job.id !== "string" || !["backup", "course-tagging"].includes(String(job.type)) || !statuses.includes(job.status as AdminJobStatus) ||
    typeof job.actorId !== "string" || !["createdAt"].every((key) => typeof job[key] === "string") ||
    !["startedAt", "completedAt", "correlationId"].every((key) => job[key] === null || typeof job[key] === "string") ||
    !counters.every((key) => Number.isInteger(job[key]) && Number(job[key]) >= 0) || Number(job.progress) > 100 ||
    typeof job.cancelRequested !== "boolean" || !Array.isArray(job.errors) ||
    !job.errors.every((item) => typeof item === "object" && item !== null && typeof (item as Record<string, unknown>).code === "string" && typeof (item as Record<string, unknown>).message === "string")) return null;
  return value as AdminJob;
}

function jobTypeLabel(type: AdminJob["type"]) { return type === "backup" ? "Back-up" : "Cursustag"; }
function statusLabel(status: AdminJob["status"]) {
  switch (status) {
    case "queued": return "In wachtrij";
    case "running": return "Bezig";
    case "succeeded": return "Geslaagd";
    case "partially_succeeded": return "Gedeeltelijk geslaagd";
    case "failed": return "Mislukt";
    case "cancelled": return "Geannuleerd";
  }
}
function formatDate(value: string | null) { return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Nog niet"; }
function createIdempotencyKey() { return globalThis.crypto?.randomUUID?.() ?? `job-${Date.now()}-${Math.random().toString(16).slice(2)}`; }
