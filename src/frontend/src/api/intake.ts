import { apiGet, apiPatch, apiPost, apiUpload, ifMatchHeader } from "./client";
import type { DecisionRequest, IngestionProposalDetail, IngestionQueueFilters, PaginatedIngestionProposals, ProposalPatch, PublishRequest, PublishResult, RetryRequest } from "./intakeTypes";
import type { ProblemDetails } from "./intakeTypes";

const root = "/api/v1/ingestion-proposals";
const clamp = (value: number, lower: number, upper: number) => Math.max(lower, Math.min(upper, Math.trunc(value)));

/**
 * Converts an RFC 7807 response into reviewed Dutch copy. Deliberately never
 * forwards server-provided titles or details: the intake boundary can mention
 * submitted source material, URLs or credentials that do not belong in the UI.
 */
export function problemMessage(problem: ProblemDetails): { title: string; action: "refresh" | "retry" | "return" } {
  switch (problem.status) {
    case 401: return { title: "Aanmelden vereist", action: "return" };
    case 403: return { title: "Geen toegang tot dit voorstel", action: "return" };
    case 404: return { title: "Voorstel niet gevonden", action: "return" };
    case 409:
    case 412: return { title: "Voorstel is gewijzigd", action: "refresh" };
    case 422: return { title: "Voorstel kan niet worden verwerkt", action: "return" };
    case 429: return { title: "Intake tijdelijk vertraagd", action: "retry" };
    default: return { title: "Intake tijdelijk niet beschikbaar", action: "retry" };
  }
}

/** The server decides retry eligibility; the UI only adds local safety guards. */
export function isRetryEligible(detail: IngestionProposalDetail): boolean {
  return detail.status === "Failed"
    && detail.isRetryEligible
    && detail.permissions.canEdit
    && Boolean(detail.etag?.trim());
}

export function getIngestionProposals(filters: IngestionQueueFilters, signal?: AbortSignal, cursor?: string): Promise<PaginatedIngestionProposals> {
  const query = new URLSearchParams();
  if (filters.status) query.set("status", filters.status);
  if (filters.projectId) query.set("projectId", filters.projectId);
  if (filters.submitterId) query.set("submitterId", filters.submitterId);
  if (filters.minAgeDays !== undefined) query.set("minAgeDays", String(clamp(filters.minAgeDays, 0, 3650)));
  if (filters.risk) query.set("risk", filters.risk);
  if (filters.documentType) query.set("documentType", filters.documentType);
  query.set("limit", String(clamp(filters.pageSize, 1, 100)));
  if (cursor) query.set("cursor", cursor);
  return apiGet(`${root}?${query}`, signal);
}
export const getIngestionProposal = (id: string, signal?: AbortSignal): Promise<IngestionProposalDetail> => apiGet(`${root}/${encodeURIComponent(id)}`, signal);
export const patchProposal = (id: string, patch: ProposalPatch, etag: string) => apiPatch<IngestionProposalDetail>(`${root}/${encodeURIComponent(id)}`, patch, ifMatchHeader(etag));
export const decideProposal = (id: string, decision: "request-changes" | "approve" | "reject", body: DecisionRequest, etag: string) => apiPost<IngestionProposalDetail>(`${root}/${encodeURIComponent(id)}/${decision}`, body, ifMatchHeader(etag));
export const publishProposal = (id: string, body: PublishRequest, etag: string, idempotencyKey: string): Promise<PublishResult> => apiPost<PublishResult>(`${root}/${encodeURIComponent(id)}/publish`, body, { ...ifMatchHeader(etag), "Idempotency-Key": idempotencyKey });
export const retryProposal = (id: string, body: RetryRequest, etag: string, idempotencyKey: string) => apiPost<IngestionProposalDetail>(`${root}/${encodeURIComponent(id)}/retry`, body, { ...ifMatchHeader(etag), "Idempotency-Key": idempotencyKey });
export type CreateManualProposal = { manifest: string; correlationId: string; publication: { title: string; markdown: string; documentType: string; documentStatus: string; mutationKind: "CreatePage" } };
export const createManualProposal = (body: CreateManualProposal, idempotencyKey: string) => apiPost<IngestionProposalDetail>(root, body, { "Idempotency-Key": idempotencyKey });
export const uploadProposalSource = (id: string, file: File, etag: string, idempotencyKey: string) => apiUpload<IngestionProposalDetail>(`${root}/${encodeURIComponent(id)}/sources`, file, { ...ifMatchHeader(etag), "Idempotency-Key": idempotencyKey });
export const submitManualProposal = (id: string, etag: string) => apiPost<IngestionProposalDetail>(`${root}/${encodeURIComponent(id)}/submit`, {}, ifMatchHeader(etag));
