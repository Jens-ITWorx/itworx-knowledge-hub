import type { JSX } from "react";
import type { IngestionProposalStatus, IngestionQueueFilters as QueueFilters } from "../../api/intakeTypes";
import { boundedIngestionQueueText, ingestionQueueMaxAgeDays, ingestionQueueMaxTextLength, ingestionQueueStatuses } from "./ingestionQueueFilterState";

const statusLabels: Record<IngestionProposalStatus, string> = { Received: "Ontvangen", Analyzing: "Wordt geanalyseerd", ReadyForReview: "Klaar voor beoordeling", ChangesRequested: "Wijzigingen gevraagd", Approved: "Goedgekeurd", Publishing: "Wordt gepubliceerd", Published: "Gepubliceerd", Rejected: "Afgewezen", Failed: "Mislukt" };
function updateFilters(value: QueueFilters, change: Partial<QueueFilters>): QueueFilters { return { ...value, ...change }; }
function withoutFilter(value: QueueFilters, key: "status" | "projectId" | "submitterId" | "minAgeDays" | "risk" | "documentType"): QueueFilters {
  const next = { ...value };
  delete next[key];
  return next;
}

export function IngestionQueueFilters({ value, onChange }: { value: QueueFilters; onChange: (next: QueueFilters) => void }): JSX.Element {
  const hasFilters = Boolean(value.status || value.projectId || value.submitterId || value.minAgeDays !== undefined || value.risk || value.documentType);
  return <form className="ingestion-queue-filters" aria-label="Intakefilters" onSubmit={(event) => event.preventDefault()}>
    <label className="select-filter">Status<select aria-label="Status filteren" value={value.status ?? ""} onChange={(event) => { const status = event.currentTarget.value as IngestionProposalStatus | ""; onChange(status ? updateFilters(value, { status }) : withoutFilter(value, "status")); }}><option value="">Alle statussen</option>{ingestionQueueStatuses.map((status) => <option key={status} value={status}>{statusLabels[status]}</option>)}</select></label>
    <label className="filter-input">Project<input aria-label="Project filteren" value={value.projectId ?? ""} maxLength={ingestionQueueMaxTextLength} onChange={(event) => { const projectId = boundedIngestionQueueText(event.currentTarget.value); onChange(projectId ? updateFilters(value, { projectId }) : withoutFilter(value, "projectId")); }} /></label>
    <label className="filter-input">Indiener<input aria-label="Indiener filteren" value={value.submitterId ?? ""} maxLength={ingestionQueueMaxTextLength} onChange={(event) => { const submitterId = boundedIngestionQueueText(event.currentTarget.value); onChange(submitterId ? updateFilters(value, { submitterId }) : withoutFilter(value, "submitterId")); }} /></label>
    <label className="filter-input">Minimumleeftijd<input aria-label="Minimumleeftijd in dagen" type="number" min="0" max={ingestionQueueMaxAgeDays} value={value.minAgeDays ?? ""} onChange={(event) => { const rawValue = event.currentTarget.value; const minAgeDays = rawValue === "" ? undefined : Math.max(0, Math.min(ingestionQueueMaxAgeDays, Number.parseInt(rawValue, 10) || 0)); onChange(minAgeDays === undefined ? withoutFilter(value, "minAgeDays") : updateFilters(value, { minAgeDays })); }} /></label>
    <label className="select-filter">Risico<select aria-label="Risico filteren" value={value.risk ?? ""} onChange={(event) => { const risk = event.currentTarget.value as QueueFilters["risk"] | ""; onChange(risk ? updateFilters(value, { risk }) : withoutFilter(value, "risk")); }}><option value="">Alle risiconiveaus</option><option value="low">Laag</option><option value="medium">Gemiddeld</option><option value="high">Hoog</option></select></label>
    <label className="filter-input">Documenttype<input aria-label="Documenttype filteren" value={value.documentType ?? ""} maxLength={ingestionQueueMaxTextLength} onChange={(event) => { const documentType = boundedIngestionQueueText(event.currentTarget.value); onChange(documentType ? updateFilters(value, { documentType }) : withoutFilter(value, "documentType")); }} /></label>
    {hasFilters && <button className="button secondary" type="button" onClick={() => onChange({ pageSize: value.pageSize })}>Alle filters wissen</button>}
  </form>;
}
