import { useEffect, useState } from "react";

/** Tracks the browser's own network-reachability signal (`navigator.onLine` plus the
 * `online`/`offline` window events). This is a *local network interface* signal, not
 * a guarantee the server itself is reachable (a captive portal or a fully-down server
 * with an otherwise-connected network would still report `true`) — it is deliberately
 * used only for the honest, best-effort "you appear to be offline" banner
 * (V2-R3, docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-completeness.md), not
 * as a gate blocking any mutation from being attempted. A genuine unreachable-server
 * failure is still handled separately by `api/client.ts`'s `safeFetch` wrapping. */
export function useOnlineStatus(): boolean {
  const [online, setOnline] = useState(() => (typeof navigator === "undefined" ? true : navigator.onLine));

  useEffect(() => {
    function handleOnline() {
      setOnline(true);
    }
    function handleOffline() {
      setOnline(false);
    }
    window.addEventListener("online", handleOnline);
    window.addEventListener("offline", handleOffline);
    return () => {
      window.removeEventListener("online", handleOnline);
      window.removeEventListener("offline", handleOffline);
    };
  }, []);

  return online;
}
