import { useMutation, useQuery, useQueryClient, type QueryClient } from "@tanstack/react-query";
import { useCallback } from "react";
import { ApiError, apiDelete, apiGet, apiPost, apiPut, ifMatchHeader } from "./client";
import type { SearchResponse } from "./knowledgeTypes";

/** A readable page in the signed-in user's personal navigation (ADR-038). `at` is
 * when it was favourited or last visited. */
export type PersonalPageItem = {
  pageId: string;
  parentPageId: string | null;
  title: string;
  slug: string;
  documentType: string;
  at: string;
};

export type FavoritesResponse = { eTag: string; items: PersonalPageItem[] };
export type RecentPagesResponse = { items: PersonalPageItem[] };

/** Every personal query shares one prefix, so invalidating recents covers every limit.
 * The whole query cache is already per signed-in user (App keys QueryProvider by
 * user ID), so one user's list can never be shown to the next. */
export const personalNavigationKeys = {
  all: ["personal-navigation"] as const,
  favorites: ["personal-navigation", "favorites"] as const,
  recent: ["personal-navigation", "recent"] as const,
  legacyFavorites: ["personal-navigation", "legacy-shared-favorites"] as const,
};

const fetchFavorites = (signal?: AbortSignal) => apiGet<FavoritesResponse>("/api/v1/me/favorites", signal);

export function useFavorites() {
  return useQuery({ queryKey: personalNavigationKeys.favorites, queryFn: ({ signal }) => fetchFavorites(signal) });
}

export function useRecentPages(limit = 8) {
  return useQuery({
    queryKey: [...personalNavigationKeys.recent, limit],
    queryFn: ({ signal }) => apiGet<RecentPagesResponse>(`/api/v1/me/recent-pages?limit=${limit}`, signal),
  });
}

async function currentFavorites(client: QueryClient, forceFresh: boolean): Promise<FavoritesResponse> {
  return client.fetchQuery({
    queryKey: personalNavigationKeys.favorites,
    queryFn: ({ signal }) => fetchFavorites(signal),
    staleTime: forceFresh ? 0 : 30_000,
  });
}

/** Adds or removes one favourite with the collection ETag. A 412 means another tab or
 * device changed the list in the meantime: re-read it once and re-apply this single
 * add/remove, which cannot overwrite the other change. A second 412 is surfaced. */
export async function setFavorite(client: QueryClient, pageId: string, favorite: boolean): Promise<FavoritesResponse> {
  for (let attempt = 0; ; attempt += 1) {
    const current = await currentFavorites(client, attempt > 0);
    if (current.items.some((item) => item.pageId === pageId) === favorite) return current;
    try {
      const path = `/api/v1/me/favorites/${pageId}`;
      const updated = favorite
        ? await apiPut<FavoritesResponse>(path, undefined, ifMatchHeader(current.eTag))
        : await apiDelete<FavoritesResponse>(path, ifMatchHeader(current.eTag));
      client.setQueryData(personalNavigationKeys.favorites, updated);
      return updated;
    } catch (error) {
      if (error instanceof ApiError && error.status === 412 && attempt === 0) continue;
      throw error;
    }
  }
}

export function useSetFavorite() {
  const client = useQueryClient();
  return useMutation({
    mutationFn: ({ pageId, favorite }: { pageId: string; favorite: boolean }) => setFavorite(client, pageId, favorite),
  });
}

/** Records a page visit. Optional: a failure must never affect reading the page. */
export function useRecordPageVisit() {
  const client = useQueryClient();
  return useCallback(async (pageId: string) => {
    await apiPost<void>(`/api/v1/me/recent-pages/${pageId}`);
    await client.invalidateQueries({ queryKey: personalNavigationKeys.recent });
  }, [client]);
}

/** Pages still carrying the historical shared `favorite` tag. Bounded to the personal
 * favourite limit (200). */
export function useLegacySharedFavorites(enabled: boolean) {
  return useQuery({
    queryKey: personalNavigationKeys.legacyFavorites,
    enabled,
    queryFn: async ({ signal }) => {
      const items: SearchResponse["items"] = [];
      let cursor: string | null = null;
      do {
        const params = new URLSearchParams({ q: "", tag: "favorite", limit: "100" });
        if (cursor) params.set("cursor", cursor);
        const page: SearchResponse = await apiGet<SearchResponse>(`/api/v1/search?${params}`, signal);
        items.push(...page.items);
        cursor = page.nextCursor;
      } while (cursor && items.length < 200);
      return items.slice(0, 200);
    },
  });
}

export type TakeoverResult = { favoritesAdded: number; visitsAdded: number; unavailable: number };

/** Explicit, repeatable takeover of the shared favourite tag and this browser's old
 * recent list into the user's own server-side lists. It never removes tags or other
 * source data. Pages that are no longer readable (404) are skipped and counted. */
export async function takeOverPersonalNavigation(
  client: QueryClient,
  favoritePageIds: readonly string[],
  recentPageIdsNewestFirst: readonly string[],
): Promise<TakeoverResult> {
  const result: TakeoverResult = { favoritesAdded: 0, visitsAdded: 0, unavailable: 0 };
  for (const pageId of favoritePageIds) {
    try {
      const before = await currentFavorites(client, false);
      if (before.items.some((item) => item.pageId === pageId)) continue;
      await setFavorite(client, pageId, true);
      result.favoritesAdded += 1;
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) { result.unavailable += 1; continue; }
      throw error;
    }
  }
  // Oldest first, so the newest browser visit also ends up newest on the server.
  for (const pageId of [...recentPageIdsNewestFirst].reverse()) {
    try {
      await apiPost<void>(`/api/v1/me/recent-pages/${pageId}`);
      result.visitsAdded += 1;
    } catch (error) {
      if (error instanceof ApiError && error.status === 404) { result.unavailable += 1; continue; }
      throw error;
    }
  }
  await client.invalidateQueries({ queryKey: personalNavigationKeys.all });
  return result;
}
