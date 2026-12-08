import { WifiOff } from "lucide-react";
import { useOnlineStatus } from "../hooks/useOnlineStatus";

/** A persistent, accessible "Offline modus" banner (V2-R3, docs/adr/ADR-027-v2-r3-
 * context-inspector-and-daily-ux-completeness.md — matching the Stitch error/degraded
 * reference screen's own "Offline modus" badge language) — mounted once at the very
 * top of `App.tsx`, above `SessionRouter`, so it is visible on every screen including
 * pre-authentication (Login/Setup) and while the session itself is still resolving.
 * Deliberately does not block or disable any action: the app already handles a
 * mutation genuinely failing due to no connection via `api/client.ts`'s `safeFetch`
 * wrapping (a clear, per-action error, not a blanket lockout) — this banner is the
 * always-visible, ambient signal that complements that per-action feedback. */
export function OfflineBanner() {
  const online = useOnlineStatus();

  if (online) {
    return null;
  }

  return (
    <div className="offline-banner" role="status" aria-live="polite">
      <WifiOff aria-hidden="true" size={16} />
      <span>
        Offline modus — er is momenteel geen verbinding. Wijzigingen kunnen pas worden
        opgeslagen zodra de verbinding is hersteld.
      </span>
    </div>
  );
}
