import { createContext, useContext } from "react";
import { ApiError } from "../api/client";

export type ToastKind = "success" | "error" | "info";

export type Toast = {
  id: string;
  kind: ToastKind;
  title: string;
  detail?: string;
  /** Only ever set for an unexpected server-side failure (a 5xx, or any Problem
   * Details response carrying one) — never shown for an ordinary validation error the
   * user can just fix and resubmit (docs/adr/ADR-025-v2-r1-data-integrity-
   * remediation.md, audit finding M4: "correlation ID tonen bij onverwachte
   * serverfouten"). */
  correlationId?: string | undefined;
  /** Present only for a safe, idempotent operation the user can retry with one click
   * (docs/adr/ADR-025-...: "retry voor veilige idempotente operaties") — never offered
   * for a non-idempotent action where a blind retry could double-execute it. */
  retry?: (() => void) | undefined;
};

export type ToastInput = Omit<Toast, "id">;

export type ToastContextValue = {
  toasts: Toast[];
  showToast: (toast: ToastInput) => string;
  dismissToast: (id: string) => void;
  /** Convenience for the extremely common "an API mutation failed" case: turns an
   * {@link ApiError} (or any other thrown value) into a well-formed toast — Dutch
   * title, the server's own validation detail when present, a correlation ID only for
   * genuinely unexpected (5xx) failures, and never a raw stack trace or internal
   * exception message shown to the user. */
  showApiError: (error: unknown, fallbackTitle: string, retry?: () => void) => string;
};

export const ToastContext = createContext<ToastContextValue | null>(null);

export function useToast(): ToastContextValue {
  const value = useContext(ToastContext);
  if (!value) {
    throw new Error("useToast must be used within ToastProvider.");
  }
  return value;
}

/** Shared so `showApiError` and any call site that wants the same classification
 * (e.g. deciding whether a retry is even offered) apply identical rules. */
export function describeApiError(error: unknown): { detail: string; correlationId?: string | undefined } {
  if (error instanceof ApiError) {
    const isServerFailure = error.status >= 500;
    return {
      detail: error.problem.detail ?? error.problem.title ?? `Aanvraag mislukt (${error.status}).`,
      correlationId: isServerFailure ? error.problem.correlationId : undefined
    };
  }

  if (error instanceof Error) {
    return { detail: error.message };
  }

  return { detail: "Er is een onverwachte fout opgetreden." };
}
