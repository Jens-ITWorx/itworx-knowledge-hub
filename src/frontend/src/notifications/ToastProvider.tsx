import { CheckCircle2, Info, TriangleAlert, X } from "lucide-react";
import { useCallback, useMemo, useRef, useState, type ReactNode } from "react";
import { ToastContext, describeApiError, type Toast, type ToastInput } from "./toast-context";
import { newUuid } from "../lib/uuid";

const AUTO_DISMISS_MS: Record<Toast["kind"], number | null> = {
  success: 5000,
  info: 6000,
  // Errors stay until the user dismisses them or takes the offered retry — losing an
  // error message before it was read defeats the point of showing it.
  error: null
};

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const timers = useRef(new Map<string, number>());

  const dismissToast = useCallback((id: string) => {
    setToasts((current) => current.filter((toast) => toast.id !== id));
    const timer = timers.current.get(id);
    if (timer !== undefined) {
      window.clearTimeout(timer);
      timers.current.delete(id);
    }
  }, []);

  const showToast = useCallback(
    (input: ToastInput) => {
      const id = newUuid();
      setToasts((current) => [...current, { ...input, id }]);
      const autoDismiss = AUTO_DISMISS_MS[input.kind];
      if (autoDismiss !== null) {
        const timer = window.setTimeout(() => dismissToast(id), autoDismiss);
        timers.current.set(id, timer);
      }
      return id;
    },
    [dismissToast]
  );

  const showApiError = useCallback(
    (error: unknown, fallbackTitle: string, retry?: () => void) => {
      const { detail, correlationId } = describeApiError(error);
      return showToast({ kind: "error", title: fallbackTitle, detail, correlationId, retry });
    },
    [showToast]
  );

  const value = useMemo(() => ({ toasts, showToast, dismissToast, showApiError }), [toasts, showToast, dismissToast, showApiError]);

  return (
    <ToastContext.Provider value={value}>
      {children}
      <ToastViewport toasts={toasts} onDismiss={dismissToast} />
    </ToastContext.Provider>
  );
}

function ToastViewport({ toasts, onDismiss }: { toasts: Toast[]; onDismiss: (id: string) => void }) {
  if (toasts.length === 0) {
    return null;
  }

  return (
    <div className="toast-viewport" aria-label="Meldingen">
      {toasts.map((toast) => (
        <ToastItem key={toast.id} toast={toast} onDismiss={onDismiss} />
      ))}
    </div>
  );
}

function ToastItem({ toast, onDismiss }: { toast: Toast; onDismiss: (id: string) => void }) {
  const Icon = toast.kind === "success" ? CheckCircle2 : toast.kind === "error" ? TriangleAlert : Info;
  return (
    <div
      className={`toast toast-${toast.kind}`}
      role={toast.kind === "error" ? "alert" : "status"}
      aria-live={toast.kind === "error" ? "assertive" : "polite"}
    >
      <Icon aria-hidden="true" size={18} />
      <div className="toast-body">
        <strong>{toast.title}</strong>
        {toast.detail && <p>{toast.detail}</p>}
        {toast.correlationId && (
          <p className="toast-correlation">
            Referentie voor ondersteuning: <code>{toast.correlationId}</code>
          </p>
        )}
        {toast.retry && (
          <button
            type="button"
            className="button secondary toast-retry"
            onClick={() => {
              toast.retry?.();
              onDismiss(toast.id);
            }}
          >
            Opnieuw proberen
          </button>
        )}
      </div>
      <button type="button" className="icon-button" aria-label="Melding sluiten" onClick={() => onDismiss(toast.id)}>
        <X size={16} />
      </button>
    </div>
  );
}
