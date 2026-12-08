import { apiGet, apiPost } from "./client";

/** Content curation (M12, ADR-044): labels across the workspace and the review overview. */
export type TagUsage = { tag: string; activePageCount: number; trashedPageCount: number };
export type TagOperationKind = "rename" | "remove";
export type TagOperationRequest = { kind: TagOperationKind; sourceTags: string[]; targetTag: string | null };
export type TagOperationPreview = { affectedPageCount: number; samplePageTitles: string[] };
export type TagOperationResult = { id: string; affectedPageCount: number; samplePageTitles: string[] };
export type TagOperationSummary = {
  id: string;
  kind: TagOperationKind;
  sourceTags: string[];
  targetTag: string | null;
  affectedPageCount: number;
  createdByName: string | null;
  createdAt: string;
  undoneAt: string | null;
};
export type UndoResult = { restoredPageCount: number; skippedPageCount: number };

export type ReviewState = "never" | "outdated" | "due";
export type ReviewSummary = { never: number; outdated: number; due: number; current: number; dueAfterDays: number };
export type ReviewQueueItem = {
  pageId: string;
  title: string;
  slug: string;
  documentType: string;
  parentTitle: string | null;
  updatedAt: string;
  currentRevisionNumber: number;
  reviewedAt: string | null;
  reviewedRevisionNumber: number | null;
};
export type ReviewQueuePage = { items: ReviewQueueItem[]; nextCursor: string | null };

export async function getTags(signal?: AbortSignal): Promise<TagUsage[]> {
  return (await apiGet<{ items: TagUsage[] }>("/api/v1/tags", signal)).items;
}

export async function getTagOperations(signal?: AbortSignal): Promise<TagOperationSummary[]> {
  return (await apiGet<{ items: TagOperationSummary[] }>("/api/v1/tags/operations?limit=20", signal)).items;
}

export const previewTagOperation = (request: TagOperationRequest) =>
  apiPost<TagOperationPreview>("/api/v1/tags/operations/preview", request);

export const applyTagOperation = (request: TagOperationRequest) =>
  apiPost<TagOperationResult>("/api/v1/tags/operations", request);

export const undoTagOperation = (id: string) =>
  apiPost<UndoResult>(`/api/v1/tags/operations/${encodeURIComponent(id)}/undo`);

export const getReviewSummary = (signal?: AbortSignal) =>
  apiGet<ReviewSummary>("/api/v1/pages/review-summary", signal);

export function getReviewQueue(state: ReviewState, cursor: string | null, signal?: AbortSignal): Promise<ReviewQueuePage> {
  const params = new URLSearchParams({ state, limit: "50" });
  if (cursor) params.set("cursor", cursor);
  return apiGet<ReviewQueuePage>(`/api/v1/pages/review-queue?${params}`, signal);
}

/** Short Dutch description of a label operation, for the history and confirmations. */
export function describeTagOperation(operation: Pick<TagOperationSummary, "kind" | "sourceTags" | "targetTag">): string {
  const sources = operation.sourceTags.map((tag) => `‘${tag}’`).join(", ");
  return operation.kind === "rename"
    ? `${sources} → ‘${operation.targetTag ?? ""}’`
    : `${sources} verwijderd`;
}

/** Status and label changes on a page and its non-trashed descendants (ADR-047). */
export type BranchOperationKind = "set-status" | "add-labels" | "remove-labels";
export type BranchOperationRequest = { rootPageId: string; kind: BranchOperationKind; status: string | null; labels: string[] | null };
export type BranchOperationPreview = { branchPageCount: number; affectedPageCount: number; skippedPageCount: number; samplePageTitles: string[] };
export type BranchOperationResult = BranchOperationPreview & { id: string };
export type BranchOperationSummary = {
  id: string;
  kind: BranchOperationKind;
  rootPageId: string;
  rootTitle: string;
  status: string | null;
  labels: string[];
  affectedPageCount: number;
  skippedPageCount: number;
  createdByName: string | null;
  createdAt: string;
  undoneAt: string | null;
};

/** Comma-separated label input, trimmed, without empty entries. */
export function parseLabels(value: string): string[] {
  return value.split(",").map((label) => label.trim()).filter(Boolean);
}

export const previewBranchOperation = (request: BranchOperationRequest) =>
  apiPost<BranchOperationPreview>("/api/v1/branch-operations/preview", request);

export const applyBranchOperation = (request: BranchOperationRequest) =>
  apiPost<BranchOperationResult>("/api/v1/branch-operations", request);

export const undoBranchOperation = (id: string) =>
  apiPost<UndoResult>(`/api/v1/branch-operations/${encodeURIComponent(id)}/undo`);

const statusNames: Record<string, string> = { Draft: "Concept", Active: "Actief", NeedsReview: "Te herzien", Deprecated: "Verouderd", Archived: "Gearchiveerd" };

export function describeBranchOperation(operation: Pick<BranchOperationSummary, "kind" | "rootTitle" | "status" | "labels">): string {
  const labels = operation.labels.map((tag) => `‘${tag}’`).join(", ");
  const what = operation.kind === "set-status"
    ? `status ${statusNames[operation.status ?? ""] ?? operation.status ?? ""}`
    : operation.kind === "add-labels" ? `${labels} toegevoegd` : `${labels} verwijderd`;
  return `Tak ‘${operation.rootTitle}’: ${what}`;
}

export async function getBranchOperations(signal?: AbortSignal): Promise<BranchOperationSummary[]> {
  return (await apiGet<{ items: BranchOperationSummary[] }>("/api/v1/branch-operations?limit=20", signal)).items;
}
