import { createContext, useCallback, useContext, useMemo, useState } from "react";
import { useFavorites, useSetFavorite } from "../../api/personalNavigation";

/** Personal favourite state and actions for the knowledge area. Provided by
 * KnowledgeRoutePage; components rendered without it (isolated tests, other areas)
 * simply show no favourite action. */
export type FavoriteControls = {
  status: "loading" | "error" | "ready";
  isFavorite: (pageId: string) => boolean;
  setFavorite: (pageId: string, favorite: boolean) => Promise<void>;
  pendingPageId: string | null;
  retry: () => void;
};

export const FavoriteControlsContext = createContext<FavoriteControls | null>(null);

export function useFavoriteControls(): FavoriteControls | null {
  return useContext(FavoriteControlsContext);
}

export function useFavoriteControlsValue(): FavoriteControls {
  const favorites = useFavorites();
  const { mutateAsync } = useSetFavorite();
  const [pendingPageId, setPendingPageId] = useState<string | null>(null);
  const ids = useMemo(() => new Set(favorites.data?.items.map((item) => item.pageId) ?? []), [favorites.data]);
  const { refetch } = favorites;

  const setFavorite = useCallback(async (pageId: string, favorite: boolean) => {
    setPendingPageId(pageId);
    try {
      await mutateAsync({ pageId, favorite });
    } finally {
      setPendingPageId(null);
    }
  }, [mutateAsync]);

  const status: FavoriteControls["status"] = favorites.isPending ? "loading" : favorites.isError ? "error" : "ready";
  return useMemo(() => ({
    status,
    isFavorite: (pageId: string) => ids.has(pageId),
    setFavorite,
    pendingPageId,
    retry: () => { void refetch(); },
  }), [status, ids, setFavorite, pendingPageId, refetch]);
}
