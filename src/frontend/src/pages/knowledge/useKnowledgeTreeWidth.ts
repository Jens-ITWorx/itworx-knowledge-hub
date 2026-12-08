import { useContext, useState } from "react";
import { KnowledgeTreeWidthBounds, PreferencesContext } from "../../preferences/preferences-context";

const clampWidth = (width: number) =>
  Math.min(KnowledgeTreeWidthBounds.maximum, Math.max(KnowledgeTreeWidthBounds.minimum, Math.round(width)));

/** The remembered knowledge-tree width from the user's preferences (server-backed,
 * with a browser-storage fallback). Without a preferences provider — isolated tests —
 * it falls back to local state with the same bounds. */
export function useKnowledgeTreeWidth(): [number, (width: number) => void] {
  const preferences = useContext(PreferencesContext);
  const [localWidth, setLocalWidth] = useState<number>(KnowledgeTreeWidthBounds.default);
  if (preferences) return [preferences.knowledgeTreeWidth, preferences.setKnowledgeTreeWidth];
  return [localWidth, (width) => setLocalWidth(clampWidth(width))];
}
