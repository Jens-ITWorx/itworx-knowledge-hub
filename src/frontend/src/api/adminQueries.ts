import { useQuery } from "@tanstack/react-query";
import { apiGet } from "./client";
import type { AdminUser, BackupListResponse, ServiceAccountListResponse } from "./adminTypes";
import type { AdminAuditListResponse, AdminJob, AdminJobListResponse, BackupStatusResponse, DataSourceListResponse, PlatformSettingsResponse, StagingCleanupStatusResponse, SystemInfoResponse } from "./platformTypes";

export const adminQueryKeys = {
  all: ["admin"] as const,
  users: ["admin", "users"] as const,
  access: ["admin", "access"] as const,
  backups: ["admin", "backups"] as const,
  backupStatus: ["admin", "backups", "status"] as const,
  jobs: ["admin", "jobs"] as const,
  job: (id: string) => ["admin", "jobs", id] as const,
  audit: ["admin", "audit"] as const,
  auditPage: (before: number | null) => ["admin", "audit", before] as const,
  taxonomies: ["admin", "taxonomies"] as const,
  sources: ["admin", "sources"] as const,
  sourcePage: (cursor: string | null) => ["admin", "sources", cursor] as const,
  platformSettings: ["admin", "platform-settings"] as const,
  systemInfo: ["admin", "system-info"] as const,
  stagingCleanup: ["admin", "staging-cleanup"] as const,
};

export function useAdminUsers() {
  return useQuery({ queryKey: adminQueryKeys.users, queryFn: ({ signal }) => apiGet<AdminUser[]>("/api/v1/admin/users", signal) });
}

export function useServiceAccounts() {
  return useQuery({ queryKey: adminQueryKeys.access, queryFn: ({ signal }) => apiGet<ServiceAccountListResponse>("/api/v1/service-accounts", signal) });
}

export function useAdminBackups() {
  return useQuery({ queryKey: adminQueryKeys.backups, queryFn: ({ signal }) => apiGet<BackupListResponse>("/api/v1/admin/backups", signal) });
}

export function useAdminBackupStatus() {
  return useQuery({ queryKey: adminQueryKeys.backupStatus, queryFn: ({ signal }) => apiGet<BackupStatusResponse>("/api/v1/admin/backups/status", signal) });
}

export function useAdminJobs() {
  return useQuery({ queryKey: adminQueryKeys.jobs, queryFn: ({ signal }) => apiGet<AdminJobListResponse>("/api/v1/jobs?limit=50", signal), refetchInterval: 10_000 });
}

export function useAdminJob(id: string | null) {
  return useQuery({
    queryKey: id ? adminQueryKeys.job(id) : [...adminQueryKeys.jobs, "none"],
    enabled: !!id,
    queryFn: ({ signal }) => apiGet<AdminJob>(`/api/v1/jobs/${encodeURIComponent(id!)}`, signal),
    refetchInterval: (query) => query.state.data && isTerminalJob(query.state.data.status) ? false : 3_000
  });
}

export function useAdminAuditPage(before: number | null) {
  const params = new URLSearchParams({ limit: "100" });
  if (before !== null) params.set("before", String(before));
  return useQuery({ queryKey: adminQueryKeys.auditPage(before), queryFn: ({ signal }) => apiGet<AdminAuditListResponse>(`/api/v1/admin/audit-log?${params}`, signal) });
}

export function isTerminalJob(status: string) {
  return status === "succeeded" || status === "partially_succeeded" || status === "failed" || status === "cancelled";
}

export function useDataSources(cursor: string | null = null) {
  const params = new URLSearchParams({ limit: "50" });
  if (cursor) params.set("cursor", cursor);
  return useQuery({ queryKey: adminQueryKeys.sourcePage(cursor), queryFn: ({ signal }) => apiGet<DataSourceListResponse>(`/api/v1/admin/data-sources?${params}`, signal) });
}

export function usePlatformSettings() {
  return useQuery({ queryKey: adminQueryKeys.platformSettings, queryFn: ({ signal }) => apiGet<PlatformSettingsResponse>("/api/v1/admin/platform-settings", signal) });
}

export function useSystemInfo() {
  return useQuery({ queryKey: adminQueryKeys.systemInfo, queryFn: ({ signal }) => apiGet<SystemInfoResponse>("/api/v1/system/info", signal) });
}

export function useStagingCleanupStatus() {
  return useQuery({ queryKey: adminQueryKeys.stagingCleanup, queryFn: ({ signal }) => apiGet<StagingCleanupStatusResponse>("/api/v1/admin/staging-cleanup/status", signal) });
}
