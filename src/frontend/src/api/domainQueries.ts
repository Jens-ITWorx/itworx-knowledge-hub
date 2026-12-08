import { useInfiniteQuery, useQuery } from "@tanstack/react-query";
import { apiGet } from "./client";
import type { InfrastructureOverview, InfrastructureServiceDetail, InfrastructureServiceListResponse } from "./infrastructureTypes";
import type { ProjectListResponse, ProjectDetail, ProjectCatalogTotals, RunbookListResponse } from "./projectTypes";
import type { PaginatedIngestionProposals } from "./intakeTypes";
import type { ActivityListResponse } from "./activityTypes";
import type { PageDetail } from "./knowledgeTypes";
import type { UnifiedSearchResponse, UnifiedSearchKind } from "./unifiedSearchTypes";

export const queryKeys = {
  infrastructure: ["infrastructure"] as const,
  projects: ["projects"] as const,
  runbooks: ["runbooks"] as const,
  activity: ["activity"] as const,
  knowledge: ["knowledge"] as const,
  ingestion: ["ingestion"] as const,
  admin: ["admin"] as const,
  unifiedSearch: ["unified-search"] as const,
};

export function useUnifiedSearch(query: string, kind: UnifiedSearchKind | "all", limit = 20, tag = "") {
  return useInfiniteQuery({
    queryKey: [...queryKeys.unifiedSearch, query, kind, limit, tag],
    enabled: query.trim().length > 0 || tag.trim().length > 0,
    initialPageParam: null as string | null,
    queryFn: ({ signal, pageParam }) => {
      const params = new URLSearchParams({ q: query.trim(), limit: String(limit) });
      if (kind !== "all") params.set("kind", kind);
      if (tag.trim()) params.set("tag", tag.trim());
      if (pageParam) params.set("cursor", pageParam);
      return apiGet<UnifiedSearchResponse>(`/api/v1/unified-search?${params}`, signal);
    },
    getNextPageParam: page => page.nextCursor ?? undefined,
  });
}

export function useInfrastructureOverview() {
  return useQuery({ queryKey: [...queryKeys.infrastructure, "overview"], queryFn: ({ signal }) => apiGet<InfrastructureOverview>("/api/v1/infrastructure/overview", signal) });
}
export function useServices(search = "", enabled = true) {
  return useQuery({ queryKey: [...queryKeys.infrastructure, "services", search], enabled, queryFn: ({ signal }) => apiGet<InfrastructureServiceListResponse>(`/api/v1/infrastructure/services${search ? `?${search}` : ""}`, signal) });
}
export function useProjectCatalog(search: string) {
  return useInfiniteQuery({
    queryKey: [...queryKeys.projects, "catalog", search],
    initialPageParam: null as string | null,
    queryFn: ({ signal, pageParam }) => {
      const params = new URLSearchParams(search);
      if (pageParam) params.set("cursor", pageParam);
      return apiGet<ProjectListResponse>(`/api/v1/projects?${params}`, signal);
    },
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  });
}
export function useServiceCatalog(search: string) {
  return useInfiniteQuery({
    queryKey: [...queryKeys.infrastructure, "services", search],
    initialPageParam: null as string | null,
    queryFn: ({ signal, pageParam }) => {
      const params = new URLSearchParams(search);
      if (pageParam) params.set("cursor", pageParam);
      return apiGet<InfrastructureServiceListResponse>(`/api/v1/infrastructure/services?${params}`, signal);
    },
    getNextPageParam: (page) => page.nextCursor ?? undefined,
  });
}
export function useProjectTotals() {
  return useQuery({ queryKey: [...queryKeys.projects, "totals"], queryFn: ({ signal }) => apiGet<ProjectCatalogTotals>("/api/v1/projects/totals", signal) });
}
export function useWorkspaceMembers() {
  return useQuery({ queryKey: ["workspace", "members"], queryFn: ({ signal }) => apiGet<{ items: { id: string; displayName: string }[] }>("/api/v1/workspace/members", signal) });
}
export function useService(id: string | undefined) {
  return useQuery({ queryKey: [...queryKeys.infrastructure, "service", id], enabled: !!id, queryFn: ({ signal }) => apiGet<InfrastructureServiceDetail>(`/api/v1/infrastructure/services/${id}`, signal) });
}
export function useProjects(search = "") {
  return useQuery({ queryKey: [...queryKeys.projects, "list", search], queryFn: ({ signal }) => apiGet<ProjectListResponse>(`/api/v1/projects${search ? `?${search}` : ""}`, signal) });
}
export function useActivity(search = "limit=100") {
  return useQuery({ queryKey: [...queryKeys.activity, search], queryFn: ({ signal }) => apiGet<ActivityListResponse>(`/api/v1/activity?${search}`, signal) });
}
export function useProject(id: string | undefined) {
  return useQuery({ queryKey: [...queryKeys.projects, "detail", id], enabled: !!id, queryFn: ({ signal }) => apiGet<ProjectDetail>(`/api/v1/projects/${id}`, signal) });
}
export function useRunbooks(search = "limit=100") {
  return useQuery({ queryKey: [...queryKeys.runbooks, search], queryFn: ({ signal }) => apiGet<RunbookListResponse>(`/api/v1/runbooks?${search}`, signal) });
}
export function useIngestionQueue(search = "pageSize=50") {
  return useQuery({ queryKey: [...queryKeys.ingestion, "queue", search], queryFn: ({ signal }) => apiGet<PaginatedIngestionProposals>(`/api/v1/ingestion-proposals?${search}`, signal) });
}
export function useKnowledgePage(id: string | undefined) {
  return useQuery({ queryKey: [...queryKeys.knowledge, "page", id], enabled: !!id, queryFn: ({ signal }) => apiGet<PageDetail>(`/api/v1/pages/${id}`, signal) });
}
