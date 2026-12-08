import { apiGet, apiPost, apiPut, ifMatchHeader } from "./client";

/** Gitea document mirroring (M13, ADR-045). */
export type GitSyncCounts = { created: number; updated: number; unchanged: number; conflicts: number; removed: number; skipped: number };
export type GitSyncSkipReason = "too_large" | "file_limit" | "not_found" | "invalid_response" | "ambiguous_markers";
export type GitSyncSkippedFile = { path: string; reason: GitSyncSkipReason };
export type GitDocumentSource = {
  id: string;
  repository: string;
  branch: string | null;
  includePaths: string[];
  enabled: boolean;
  rootPageId: string | null;
  lastStatus: "Never" | "Succeeded" | "Partial" | "Failed";
  lastErrorCode: string | null;
  lastSyncedAt: string | null;
  lastCommitSha: string | null;
  lastBranch: string | null;
  lastCounts: GitSyncCounts | null;
  openIssues: number;
  eTag: string;
  /** The first (at most 20) skipped files of the last sync; lastCounts.skipped is the full count. */
  lastSkippedFiles: GitSyncSkippedFile[];
};
export type GitDocumentSourceList = { configured: boolean; intervalHours: number; items: GitDocumentSource[] };
export type GitDocumentIssue = { pageId: string; title: string; path: string; state: "Conflict" | "AcceptSource"; updatedAt: string };

export const gitSourcesQueryKey = ["admin", "git-sources"] as const;

export const getGitSources = (signal?: AbortSignal) => apiGet<GitDocumentSourceList>("/api/v1/admin/git-sources", signal);

export const addGitSource = (repository: string, branch: string | null, includePaths: string[] | null) =>
  apiPost<GitDocumentSource>("/api/v1/admin/git-sources", { repository, branch, includePaths });

export const configureGitSource = (source: GitDocumentSource, enabled: boolean) =>
  apiPut<GitDocumentSource>(`/api/v1/admin/git-sources/${source.id}`, { branch: source.branch, includePaths: source.includePaths, enabled }, ifMatchHeader(source.eTag));

export const syncGitSource = (id: string) => apiPost<{ jobId: string; alreadyQueued: boolean }>(`/api/v1/admin/git-sources/${id}/sync`);

export const getGitIssues = async (id: string, signal?: AbortSignal) =>
  (await apiGet<{ items: GitDocumentIssue[] }>(`/api/v1/admin/git-sources/${id}/issues`, signal)).items;

export const resolveGitDocument = (sourceId: string, pageId: string, resolution: "take-source" | "detach") =>
  apiPost<void>(`/api/v1/admin/git-sources/${sourceId}/documents/${pageId}/resolve`, { resolution });

const errorLabels: Record<string, string> = {
  unauthorized: "het Gitea-token heeft geen toegang",
  not_found: "repository of branch niet gevonden",
  unavailable: "Gitea was niet bereikbaar",
  invalid_response: "onverwacht antwoord van Gitea",
  too_large: "de repository is te groot",
  root_trashed: "de bovenliggende pagina staat in de prullenbak",
  not_configured: "Gitea is niet geconfigureerd",
  source_disabled: "de bron is uitgeschakeld"
};

export function describeGitError(code: string | null): string {
  return code ? (errorLabels[code] ?? code) : "onbekende fout";
}
