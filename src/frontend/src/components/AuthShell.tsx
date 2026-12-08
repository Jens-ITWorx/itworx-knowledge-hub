import type { ReactNode } from "react";

/** Shared shell for the two pre-authentication screens (Login, first-run Setup).
 * Restyled in V2-R3 (docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-
 * completeness.md) — a two-column split layout on wider viewports, echoing the
 * Stitch login reference's composition (branded panel + form panel) without
 * reproducing its illustration asset (no generation capability for that in this
 * environment; a real, honest difference, not silently claimed as pixel-parity).
 * Collapses to a single form-only column on narrow/mobile viewports, matching every
 * other V2 responsive breakpoint's behavior. */
export function AuthShell({ children }: { children: ReactNode }) {
  return (
    <div className="auth-shell">
      <div className="auth-mobile-brand" aria-hidden="true">
        <span className="product-mark"><span /></span>
        <span><strong>ItWorx</strong><small>Knowledge Hub</small></span>
      </div>
      <div className="auth-brand-panel" aria-hidden="true">
        <div className="auth-brand-mark">
          <span className="product-mark" aria-hidden="true">
            <span />
          </span>
          <div className="brand-copy">
            <strong>ItWorx</strong>
            <small>Knowledge Hub</small>
          </div>
        </div>
        <p className="auth-brand-tagline">
          Eén traceerbare bron voor infrastructuur, projecten en technische kennis —
          feiten, redactionele context en handmatige correcties blijven altijd
          zichtbaar van elkaar gescheiden.
        </p>
        <p className="auth-brand-footnote">Beveiligde, lokaal gehoste omgeving.</p>
      </div>
      <div className="auth-form-panel">{children}</div>
    </div>
  );
}
