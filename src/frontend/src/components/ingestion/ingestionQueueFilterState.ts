import type { IngestionProposalStatus, IngestionQueueFilters } from "../../api/intakeTypes";

export const ingestionQueueStatuses: readonly IngestionProposalStatus[] = ["Received", "Analyzing", "ReadyForReview", "ChangesRequested", "Approved", "Publishing", "Published", "Rejected", "Failed"];
export const ingestionQueueRisks = ["low", "medium", "high"] as const;
export const ingestionQueueDefaults = { pageSize: 25 } as const;
export const ingestionQueueMaxAgeDays = 3650;
export const ingestionQueueMaxTextLength = 128;

function boundedInteger(value: string | null, fallback: number, minimum: number, maximum: number): number {
  const parsed = Number(value);
  return Number.isInteger(parsed) ? Math.max(minimum, Math.min(maximum, parsed)) : fallback;
}

export function boundedIngestionQueueText(value: string | null): string | undefined {
  const normalized = value?.trim().slice(0, ingestionQueueMaxTextLength);
  return normalized || undefined;
}

/** Parses untrusted, shareable URLs into the exact bounded contract accepted by the queue client. */
export function parseIngestionQueueFilters(search: string): IngestionQueueFilters {
  const params = new URLSearchParams(search);
  const status = params.get("status");
  const risk = params.get("risk");
  const minAgeDays = params.has("minAgeDays") ? boundedInteger(params.get("minAgeDays"), 0, 0, ingestionQueueMaxAgeDays) : undefined;
  const projectId = boundedIngestionQueueText(params.get("projectId"));
  const submitterId = boundedIngestionQueueText(params.get("submitterId"));
  const documentType = boundedIngestionQueueText(params.get("documentType"));

  return {
    pageSize: boundedInteger(params.get("pageSize"), ingestionQueueDefaults.pageSize, 1, 100),
    ...(ingestionQueueStatuses.includes(status as IngestionProposalStatus) ? { status: status as IngestionProposalStatus } : {}),
    ...(ingestionQueueRisks.includes(risk as (typeof ingestionQueueRisks)[number]) ? { risk: risk as (typeof ingestionQueueRisks)[number] } : {}),
    ...(projectId ? { projectId } : {}),
    ...(submitterId ? { submitterId } : {}),
    ...(documentType ? { documentType } : {}),
    ...(minAgeDays !== undefined ? { minAgeDays } : {}),
  };
}
