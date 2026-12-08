/**
 * Give fragment-based skip links an explicit focus transfer, since some mobile
 * browsers scroll to fragment targets without moving keyboard focus.
 *
 * The application replaces its loading <main> after the session and lazy route
 * resolve. If that was the focused target, browsers move focus back to <body>.
 * A short-lived observer follows only this activated skip-link intent through
 * those replacements, and stops as soon as the user acts elsewhere.
 */
const focusRecoveryLifetimeMs = 30_000;

interface PendingFocusRecovery {
  currentTarget: HTMLElement;
  hash: string;
  pathnameAndSearch: string;
  observer: MutationObserver;
  timeoutId: number;
  focusingTarget: HTMLElement | undefined;
}

export function installSkipLinkFocusHandler(documentRef: Document = document): () => void {
  const view = documentRef.defaultView;
  if (!view) return () => undefined;

  let pendingRecovery: PendingFocusRecovery | null = null;

  const cancelPendingRecovery = () => {
    const recovery = pendingRecovery;
    if (!recovery) return;
    pendingRecovery = null;
    recovery.observer.disconnect();
    view.clearTimeout(recovery.timeoutId);
  };

  const cancelOnUserInput = () => cancelPendingRecovery();

  const onFocusIn = (event: FocusEvent) => {
    if (pendingRecovery?.focusingTarget === event.target) return;
    cancelPendingRecovery();
  };

  const onClick = (event: MouseEvent) => {
    if (!(event.target instanceof view.Element)) {
      cancelPendingRecovery();
      return;
    }
    const link = event.target.closest<HTMLAnchorElement>("a.skip-link[href^='#']");
    cancelPendingRecovery();
    if (!link) return;

    const target = documentRef.getElementById(link.hash.slice(1));
    if (!(target instanceof view.HTMLElement)) return;

    event.preventDefault();
    if (view.location.hash !== link.hash) {
      view.history.pushState(view.history.state, "", link.hash);
    }
    target.focus();
    target.scrollIntoView({ block: "start" });

    // Only a successful explicit focus transfer creates a recovery intent.
    // React keeps #root stable across auth and route transitions, even if it
    // replaces a transient wrapper around the current main element.
    if (documentRef.activeElement !== target || !target.parentNode) return;
    const reactRoot = documentRef.getElementById("root");
    const observationRoot = reactRoot?.contains(target) ? reactRoot : target.parentNode;
    const observer = new view.MutationObserver(() => {
      const recovery = pendingRecovery;
      if (!recovery) return;
      const currentLocation = `${view.location.pathname}${view.location.search}`;
      if (view.location.hash !== recovery.hash || currentLocation !== recovery.pathnameAndSearch) {
        cancelPendingRecovery();
        return;
      }
      if (recovery.currentTarget.isConnected) return;
      if (documentRef.activeElement !== documentRef.body) {
        cancelPendingRecovery();
        return;
      }

      const replacement = documentRef.getElementById(link.hash.slice(1));
      if (!(replacement instanceof view.HTMLElement) || replacement === recovery.currentTarget) return;

      // Keep following the same intent: the session loading main can be replaced
      // by a lazy-route skeleton, which can then be replaced by the loaded route.
      recovery.currentTarget = replacement;
      recovery.focusingTarget = replacement;
      replacement.focus();
      recovery.focusingTarget = undefined;
      replacement.scrollIntoView({ block: "start" });
    });
    const recovery: PendingFocusRecovery = {
      currentTarget: target,
      hash: link.hash,
      pathnameAndSearch: `${view.location.pathname}${view.location.search}`,
      observer,
      timeoutId: 0,
      focusingTarget: undefined
    };
    pendingRecovery = recovery;
    recovery.timeoutId = view.setTimeout(cancelPendingRecovery, focusRecoveryLifetimeMs);
    observer.observe(observationRoot, { childList: true, subtree: true });
  };

  documentRef.addEventListener("click", onClick);
  documentRef.addEventListener("keydown", cancelOnUserInput);
  documentRef.addEventListener("pointerdown", cancelOnUserInput);
  documentRef.addEventListener("mousedown", cancelOnUserInput);
  documentRef.addEventListener("touchstart", cancelOnUserInput, { passive: true });
  documentRef.addEventListener("wheel", cancelOnUserInput, { passive: true });
  documentRef.addEventListener("focusin", onFocusIn);
  view.addEventListener("popstate", cancelOnUserInput);
  view.addEventListener("hashchange", cancelOnUserInput);

  return () => {
    cancelPendingRecovery();
    documentRef.removeEventListener("click", onClick);
    documentRef.removeEventListener("keydown", cancelOnUserInput);
    documentRef.removeEventListener("pointerdown", cancelOnUserInput);
    documentRef.removeEventListener("mousedown", cancelOnUserInput);
    documentRef.removeEventListener("touchstart", cancelOnUserInput);
    documentRef.removeEventListener("wheel", cancelOnUserInput);
    documentRef.removeEventListener("focusin", onFocusIn);
    view.removeEventListener("popstate", cancelOnUserInput);
    view.removeEventListener("hashchange", cancelOnUserInput);
  };
}
