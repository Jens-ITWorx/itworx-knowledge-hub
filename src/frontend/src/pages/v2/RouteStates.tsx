import { AlertTriangle, LoaderCircle, RefreshCw } from "lucide-react";

export function RouteSkeleton() {
  return <main id="main-content" tabIndex={-1} className="workspace-page" aria-busy="true"><div className="page-title-skeleton skeleton" /><div className="metric-grid">{[1, 2, 3, 4].map((item) => <div key={item} className="metric-skeleton skeleton" />)}</div><div className="content-skeleton skeleton" /><span className="sr-only" role="status">Werkruimte wordt geladen…</span></main>;
}

export function LoadingState({ label = "Gegevens worden geladen…" }: { label?: string }) {
  return <div className="state-panel" role="status"><LoaderCircle className="spin" aria-hidden="true" size={24} /><strong>{label}</strong></div>;
}

export function ErrorState({ title, onRetry }: { title: string; onRetry?: () => void }) {
  // <h1>, not <strong> (V2-R3, docs/adr/ADR-027-v2-r3-context-inspector-and-daily-
  // ux-completeness.md): unlike LoadingState's own already-accepted, purely
  // transient page-has-heading-one gap (every route's real <h1> arrives moments
  // later once data loads — documented and waited-past since V2-M2), an error state
  // can persist indefinitely until the user retries. A real axe scan (the V2-R3
  // error-state sweep) found every route genuinely had zero level-one heading for as
  // long as it stayed in this state — not a transient false positive.
  return <div className="state-panel error" role="alert"><AlertTriangle aria-hidden="true" size={24} /><h1>{title}</h1>{onRetry && <button type="button" className="button secondary" onClick={onRetry}><RefreshCw aria-hidden="true" size={15} />Opnieuw</button>}</div>;
}
