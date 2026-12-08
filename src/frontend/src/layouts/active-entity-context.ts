import { createContext, useContext, useEffect } from "react";
import type { ReactNode } from "react";

export type ActiveEntityFact = { label: string; value: string };

/** A route's compact, always-visible summary of the entity it is currently showing —
 * published into the persistent right-rail context panel (`AppShell.tsx`'s
 * `ContextPanel`, V2-R3, `docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-
 * completeness.md`). The panel already existed site-wide (toggleable, resizable,
 * `preferences.contextPanelOpen`) but only ever showed a generic legend/shortcut
 * list — this closes the "Context Inspector" fidelity gap (V2-M5 finding, moved from
 * V2-R2 to V2-R3) by giving the *same* persistent panel real per-entity content
 * instead of introducing a second, competing right-rail component. */
export type ActiveEntitySummary = {
  kind: string;
  title: string;
  badges?: ReactNode | undefined;
  facts: ActiveEntityFact[];
  tags?: string[] | undefined;
  links?: { label: string; href: string }[] | undefined;
};

export type ActiveEntityContextValue = {
  activeEntity: ActiveEntitySummary | null;
  setActiveEntity: (entity: ActiveEntitySummary | null) => void;
};

export const ActiveEntityContext = createContext<ActiveEntityContextValue | null>(null);

/** A detail-workspace route (currently `ServiceDetailPage`/`ProjectWorkspacePage`)
 * calls this once its data is loaded, and it automatically clears on unmount/entity
 * change — never leaves a stale entity's facts showing in the rail after navigating
 * away or while a new entity is still loading. Reuses the already-loaded page data;
 * it does not trigger a second network fetch. Callers should memoize `entity` (e.g.
 * `useMemo` keyed on the loaded record's id/eTag) so this effect only re-fires when
 * the summary genuinely changes, not on every unrelated render. */
export function usePublishActiveEntity(entity: ActiveEntitySummary | null) {
  const context = useContext(ActiveEntityContext);
  useEffect(() => {
    if (!context) return;
    context.setActiveEntity(entity);
    return () => context.setActiveEntity(null);
  }, [context, entity]);
}
