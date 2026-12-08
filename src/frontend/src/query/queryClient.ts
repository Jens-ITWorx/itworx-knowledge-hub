import { QueryClient } from "@tanstack/react-query";
import { ApiError } from "../api/client";

/** Each authenticated session owns one cache; protected data never crosses users. */
export function createQueryClient() {
  return new QueryClient({
    defaultOptions: {
      queries: {
        staleTime: 30_000,
        gcTime: 5 * 60_000,
        retry: (attempt, error) => attempt < 2 && (!(error instanceof ApiError) || error.status === 0 || error.status === 429 || error.status >= 500),
        retryDelay: (attempt) => Math.min(1_000 * 2 ** attempt, 10_000),
        refetchOnWindowFocus: true,
      },
      mutations: { retry: false },
    },
  });
}
