import { Component, type ReactNode } from "react";

type ErrorBoundaryProps = {
  children: ReactNode;
  /** A route path, entity ID, or similar — when this changes between renders, a
   * previously-caught error is cleared so navigating away from the broken screen and
   * back (or to any other route) does not permanently keep showing the fallback UI. */
  resetKey?: string;
  /** Rendered in place of the crashed subtree. Defaults to a generic, reassuring,
   * non-technical message — never a raw stack trace or exception message shown to the
   * user (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding M4).
   */
  label?: string;
};

type ErrorBoundaryState = { hasError: boolean; resetKey?: string | undefined };

/**
 * A recoverable render-error boundary (docs/adr/ADR-025-v2-r1-data-integrity-
 * remediation.md, audit finding M4: "route-level error boundary waar nog ontbrekend;
 * globale recoverable error boundary"). React only supports catching render/lifecycle
 * errors through a class component's static lifecycle hooks — there is no functional
 * equivalent — so this stays a class despite the rest of the codebase being function
 * components throughout.
 *
 * This does *not* catch API/fetch failures (those are handled per-screen via
 * try/catch and the toast system — see notifications/toast-context.ts); it only
 * catches an unexpected JavaScript exception thrown while rendering, so one broken
 * screen never takes down the entire application shell.
 */
export class ErrorBoundary extends Component<ErrorBoundaryProps, ErrorBoundaryState> {
  public state: ErrorBoundaryState = { hasError: false };

  public static getDerivedStateFromError(): Partial<ErrorBoundaryState> {
    return { hasError: true };
  }

  public static getDerivedStateFromProps(
    props: ErrorBoundaryProps,
    state: ErrorBoundaryState
  ): Partial<ErrorBoundaryState> | null {
    if (state.hasError && props.resetKey !== state.resetKey) {
      return { hasError: false, resetKey: props.resetKey };
    }

    if (state.resetKey !== props.resetKey) {
      return { resetKey: props.resetKey };
    }

    return null;
  }

  public componentDidCatch(error: unknown): void {
    // Never logged to a remote endpoint here (out of scope for V2-R1) and never shown
    // to the user beyond the generic fallback below — but still surfaced to the
    // browser console, not swallowed entirely, so a developer/administrator diagnosing
    // a report can find it (docs rule: "no foutmeldingen uitsluitend in console" is
    // about *user-facing* feedback never living *only* in the console, not about
    // withholding it from the console as a secondary channel).
    console.error("[ErrorBoundary]", error);
  }

  public render(): ReactNode {
    if (this.state.hasError) {
      return (
        <div className="error-boundary-fallback" role="alert">
          <h2>{this.props.label ?? "Er ging iets mis"}</h2>
          <p>Dit onderdeel kon niet worden weergegeven. Uw andere gegevens zijn niet aangetast.</p>
          <button type="button" className="button primary" onClick={() => window.location.reload()}>
            Pagina opnieuw laden
          </button>
        </div>
      );
    }

    return this.props.children;
  }
}
