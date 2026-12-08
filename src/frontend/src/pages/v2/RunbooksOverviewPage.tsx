import { Clock3, ShieldAlert, TerminalSquare } from "lucide-react";
import { Link, useNavigate, useOutletContext } from "react-router";
import { useQueryClient } from "@tanstack/react-query";
import { queryKeys, useRunbooks } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { runbookRiskLabels, type RunbookListResponse } from "../../api/projectTypes";
import type { SessionResponse } from "../../api/types";
import { RunbookCreateDialog } from "../../components/RunbookCreateDialog";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

export default function RunbooksOverviewPage() {
  useDocumentTitle("Runbooks");
  const query = useRunbooks();
  const client = useQueryClient();
  const state: { kind: "ready"; data: RunbookListResponse } | { kind: "error" } | { kind: "loading" } = query.data
    ? { kind: "ready", data: query.data } : query.isError ? { kind: "error" } : { kind: "loading" };
  const navigate = useNavigate();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  function load() { void query.refetch(); }
  if (state.kind === "loading")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState />
      </main>
    );
  if (state.kind === "error")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState
          title="Runbooks konden niet worden geladen."
          onRetry={load}
        />
      </main>
    );
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <PageHeader
        eyebrow="Operations"
        title="Runbooks"
        description="Uitvoerbare procedures met risicoprofiel, validatiestatus en herstelcontext."
        actions={session.role !== "Reader" ? (
          <RunbookCreateDialog
            onCreated={(runbook) => { void client.invalidateQueries({ queryKey: queryKeys.runbooks }); void navigate(`/runbooks/${runbook.id}`); }}
          />
        ) : undefined}
      />
      <CachedDataNotice failed={query.isError} onRetry={load} />
      {state.data.items.length === 0 ? (
        <div className="large-empty">
          <TerminalSquare size={34} />
          <h2>Nog geen runbooks</h2>
          <p>
            Leg operationele procedures vast met duidelijke prerequisites,
            verificatie en rollback.
          </p>
        </div>
      ) : (
        <div className="runbook-grid">
          {state.data.items.map((runbook) => (
            <Link
              key={runbook.id}
              to={`/runbooks/${runbook.id}`}
              className="runbook-card"
            >
              <div className="runbook-icon">
                <TerminalSquare size={20} />
              </div>
              <div>
                <p className="eyebrow">{runbookRiskLabels[runbook.riskLevel] ?? runbook.riskLevel} risico</p>
                <h2>{runbook.title}</h2>
                <div className="runbook-meta">
                  <span>
                    <Clock3 size={14} />
                    {runbook.lastValidatedAt
                      ? `Gevalideerd ${new Date(runbook.lastValidatedAt).toLocaleDateString("nl-BE")}`
                      : "Nog niet gevalideerd"}
                  </span>
                  {runbook.isStale && (
                    <span className="stale-label">
                      <ShieldAlert size={14} />
                      Herziening nodig
                    </span>
                  )}
                </div>
              </div>
              <StatusBadge value={runbook.status} />
            </Link>
          ))}
        </div>
      )}
    </main>
  );
}
