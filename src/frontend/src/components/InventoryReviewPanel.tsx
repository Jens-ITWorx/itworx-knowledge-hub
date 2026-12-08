import { AlertTriangle, CheckCircle2, GitCompareArrows } from "lucide-react";
import { useEffect, useState } from "react";
import { ApiError, apiGet, apiPost } from "../api/client";
import type {
  InfrastructureServiceListResponse,
  InfrastructureServiceSummary,
  InventoryChange,
} from "../api/infrastructureTypes";
import { StatusBadge } from "./ProductPrimitives";

type ReviewState =
  | { kind: "loading" }
  | { kind: "error"; message: string }
  | {
      kind: "ready";
      changes: InventoryChange[];
      proposals: InfrastructureServiceSummary[];
    };

async function loadReviewState(): Promise<Extract<ReviewState, { kind: "ready" }>> {
  const [changes, services] = await Promise.all([
    apiGet<InventoryChange[]>("/api/v1/infrastructure/changes?limit=100"),
    // Proposed/hidden services are a review queue, expected to stay small relative to
    // the confirmed catalog — a single generous page covers realistic scale (V2-R2).
    apiGet<InfrastructureServiceListResponse>(
      "/api/v1/infrastructure/services?includeHidden=true&limit=200",
    ),
  ]);
  return {
    kind: "ready",
    changes,
    proposals: services.items.filter((service) => service.presence === "Proposed"),
  };
}

export function InventoryReviewPanel() {
  const [state, setState] = useState<ReviewState>({ kind: "loading" });
  const [reviewingId, setReviewingId] = useState<string | null>(null);
  const [rejectingId, setRejectingId] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    void loadReviewState()
      .then((nextState) => {
        if (!cancelled) setState(nextState);
      })
      .catch((caught: unknown) => {
        if (!cancelled) {
          setState({
            kind: "error",
            message:
              caught instanceof ApiError
                ? caught.message
                : "Inventariswijzigingen konden niet worden geladen.",
          });
        }
      });
    return () => {
      cancelled = true;
    };
  }, []);

  async function review(
    service: InfrastructureServiceSummary,
    decision: "Accept" | "Reject",
    reason?: string,
  ) {
    setReviewingId(service.id);
    try {
      await apiPost(`/api/v1/infrastructure/services/${service.id}/review`, {
        decision,
        reason: reason?.trim() || null,
      });
      setRejectingId(null);
      setState(await loadReviewState());
    } catch (caught) {
      setState({
        kind: "error",
        message:
          caught instanceof ApiError
            ? caught.message
            : "De inventarisbeslissing kon niet worden opgeslagen.",
      });
    } finally {
      setReviewingId(null);
    }
  }

  return (
    <section
      className="status-card inventory-review"
      aria-labelledby="inventory-review-title"
    >
      <div className="section-heading">
        <div>
          <p className="eyebrow">Inventariscontrole</p>
          <h2 id="inventory-review-title">Wijzigingen sinds snapshots</h2>
          <p>
            Bevestig nieuwe services expliciet. De ledger bevat alleen veldnamen en
            identifiers; geen geheime bronwaarden.
          </p>
        </div>
        <GitCompareArrows aria-hidden="true" size={20} />
      </div>

      {state.kind === "loading" && <p role="status">Wijzigingen worden geladen…</p>}
      {state.kind === "error" && (
        <div className="form-error-summary" role="alert">
          {state.message}
        </div>
      )}
      {state.kind === "ready" && (
        <>
          {state.proposals.length > 0 && (
            <div className="inventory-proposals" aria-label="Voorgestelde services">
              <h3>Te beoordelen services</h3>
              {state.proposals.map((service) => (
                <article key={service.id}>
                  <div>
                    <strong>{service.name || service.detectedName}</strong>
                    <small>{service.sourceKey}</small>
                    <p>
                      {service.runtimeKind || "Onbekend type"} · {service.imageReference || "Geen image"}
                    </p>
                  </div>
                  {rejectingId === service.id ? (
                    <form
                      className="proposal-reject-form"
                      onSubmit={(event) => {
                        event.preventDefault();
                        const data = new FormData(event.currentTarget);
                        const reason = data.get("reason");
                        void review(service, "Reject", typeof reason === "string" ? reason : "");
                      }}
                    >
                      <label>
                        Reden voor afwijzing
                        <input name="reason" required autoFocus />
                      </label>
                      <button className="button danger" type="submit" disabled={reviewingId === service.id}>
                        Afwijzing bevestigen
                      </button>
                      <button className="button secondary" type="button" onClick={() => setRejectingId(null)}>
                        Annuleren
                      </button>
                    </form>
                  ) : (
                    <div className="proposal-actions">
                      <button
                        className="button primary"
                        type="button"
                        disabled={reviewingId === service.id}
                        onClick={() => void review(service, "Accept")}
                      >
                        Bevestigen
                      </button>
                      <button
                        className="button secondary"
                        type="button"
                        disabled={reviewingId === service.id}
                        onClick={() => setRejectingId(service.id)}
                      >
                        Afwijzen
                      </button>
                    </div>
                  )}
                </article>
              ))}
            </div>
          )}

          {state.changes.length === 0 && state.proposals.length === 0 && (
            <div className="positive-empty">
              <CheckCircle2 aria-hidden="true" size={22} />
              <strong>Geen openstaande wijzigingen</strong>
              <span>Er is geen onbeoordeelde snapshotdrift geregistreerd.</span>
            </div>
          )}
          {state.changes.length > 0 && (
            <div className="inventory-change-list">
              {state.changes.map((change) => (
                <article key={change.id}>
                  <span
                    className={
                      change.changeKind === "Missing"
                        ? "inventory-change-icon warning"
                        : "inventory-change-icon"
                    }
                  >
                    {change.changeKind === "Missing" ? (
                      <AlertTriangle aria-hidden="true" size={16} />
                    ) : (
                      <GitCompareArrows aria-hidden="true" size={16} />
                    )}
                  </span>
                  <div>
                    <strong>{change.sourceKey}</strong>
                    <small>
                      {change.targetKind} · snapshot {change.snapshotId.slice(0, 8)}
                    </small>
                    <p>{change.changedFields.join(", ") || "object"}</p>
                  </div>
                  <div>
                    <StatusBadge value={change.changeKind} />
                    <time dateTime={change.recordedAt}>
                      {new Date(change.recordedAt).toLocaleString("nl-BE")}
                    </time>
                  </div>
                </article>
              ))}
            </div>
          )}
        </>
      )}
    </section>
  );
}
