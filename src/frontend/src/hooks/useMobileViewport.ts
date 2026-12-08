import { useEffect, useRef, useState } from "react";

/** Must match the `max-width: 760px` mobile breakpoint used throughout
 * design-system/responsive.css. */
const MOBILE_QUERY = "(max-width: 760px)";

/**
 * Tracks whether the viewport currently matches a given breakpoint, so an off-canvas
 * panel can decide when it is safe to keep itself permanently visible (desktop) versus
 * needing `aria-hidden`/`inert`/`hidden` while collapsed (narrow viewport). Extracted
 * from AppShell's own original inline `matchMedia` tracking so every off-canvas panel
 * (the primary app navigation, the knowledge tree sidebar, the context inspector, ...)
 * shares this same tracking logic instead of each re-implementing it slightly
 * differently — even though the primary navigation/knowledge-tree and the context
 * inspector deliberately use *different* breakpoint values (760px vs. 1280px, matching
 * their own distinct CSS breakpoints in design-system/responsive.css).
 *
 * `onCrossToDesktop` fires from inside the `matchMedia` "change" listener itself
 * (not synchronously in an effect body) whenever the viewport crosses back past the
 * breakpoint into "desktop" — the natural place for a caller to auto-close its own
 * off-canvas panel, if it has one, without tripping the `react-hooks/set-state-in-effect`
 * rule.
 */
export function useNarrowViewport(query: string, onCrossToDesktop?: () => void): boolean {
  const [isNarrow, setIsNarrow] = useState(
    () => window.matchMedia?.(query).matches ?? false,
  );
  const onCrossToDesktopRef = useRef(onCrossToDesktop);
  useEffect(() => {
    onCrossToDesktopRef.current = onCrossToDesktop;
  });

  useEffect(() => {
    const mediaQueryList = window.matchMedia?.(query);
    if (!mediaQueryList) return;
    const update = (event: MediaQueryListEvent) => {
      setIsNarrow(event.matches);
      if (!event.matches) onCrossToDesktopRef.current?.();
    };
    mediaQueryList.addEventListener("change", update);
    return () => mediaQueryList.removeEventListener("change", update);
  }, [query]);

  return isNarrow;
}

export function useMobileViewport(onCrossToDesktop?: () => void): boolean {
  return useNarrowViewport(MOBILE_QUERY, onCrossToDesktop);
}
