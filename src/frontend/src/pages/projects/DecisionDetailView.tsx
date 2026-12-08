import { CalendarDays, FileText, GitBranch, Hash } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { useQueryClient } from "@tanstack/react-query";
import { apiGet, apiPost, ApiError, ifMatchHeader } from "../../api/client";
import { queryKeys } from "../../api/domainQueries";
import type { DecisionDetail } from "../../api/projectTypes";
import { decisionStatusLabels } from "../../api/projectTypes";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { usePublishActiveEntity, type ActiveEntitySummary } from "../../layouts/active-entity-context";
import { useStableHtml } from "../../hooks/useStableHtml";

export type DecisionDetailViewProps = {
  decisionId: string;
  canEdit: boolean;
  onBack: () => void;
  onNavigateToPage: (pageId: string) => void;
  onNavigateToDecision: (decisionId: string) => void;
};

type State = { kind: "loading" } | { kind: "error" } | { kind: "ready"; decision: DecisionDetail };

export function DecisionDetailView({ decisionId, canEdit, onBack, onNavigateToPage, onNavigateToDecision }: DecisionDetailViewProps) {
  const queryClient = useQueryClient();
  const [state, setState] = useState<State>({ kind: "loading" });
  const [actionError, setActionError] = useState<string | null>(null);

  async function load() {
    setState({ kind: "loading" });
    try {
      const decision = await apiGet<DecisionDetail>(`/api/v1/decisions/${decisionId}`);
      setState({ kind: "ready", decision });
    } catch {
      setState({ kind: "error" });
    }
  }

  useEffect(() => {
    let cancelled = false;

    // No explicit "loading" setState here: the component's initial state is already
    // { kind: "loading" }. This component is reached from a route
    // (/projects/:projectId/decisions/:decisionId); its caller (DecisionWorkspacePage)
    // must key it by decisionId so a navigation to a different decision (e.g. via
    // lineage links, or browser back/forward between two decisions) always remounts
    // fresh rather than reusing this effect's re-run with stale — and, worse,
    // actionable via handleTransition's stale ETag — state in between. A caller that
    // forgets the key reintroduces that bug; found during the V2-M2 routing audit.
    apiGet<DecisionDetail>(`/api/v1/decisions/${decisionId}`)
      .then((decision) => {
        if (!cancelled) {
          setState({ kind: "ready", decision });
        }
      })
      .catch(() => {
        if (!cancelled) {
          setState({ kind: "error" });
        }
      });

    return () => {
      cancelled = true;
    };
  }, [decisionId]);

  async function handleTransition(action: "accept" | "reject" | "withdraw") {
    if (state.kind !== "ready") {
      return;
    }
    setActionError(null);
    try {
      await apiPost(`/api/v1/decisions/${decisionId}/${action}`, undefined, ifMatchHeader(state.decision.eTag));
      await queryClient.invalidateQueries({ queryKey: queryKeys.projects });
      void queryClient.invalidateQueries({ queryKey: queryKeys.unifiedSearch });
      void queryClient.invalidateQueries({ queryKey: queryKeys.activity });
      await load();
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : "Statuswijziging is mislukt.");
    }
  }

  const loadedDecision = state.kind === "ready" ? state.decision : null;
  const decisionHtml = useStableHtml(loadedDecision?.renderedHtml);
  // Context inspector (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md — closing a
  // known gap left open since V2-R3: only Service/Project published a summary before
  // this). Called unconditionally, before any early return, so the rules of hooks
  // are respected.
  const entitySummary = useMemo<ActiveEntitySummary | null>(() => {
    if (!loadedDecision) return null;
    return {
      kind: "Beslissing",
      title: loadedDecision.title,
      badges: <StatusBadge value={loadedDecision.status} label={decisionStatusLabels[loadedDecision.status] ?? loadedDecision.status} />,
      facts: [
        { label: "Nummer", value: `#${loadedDecision.decisionNumber}` },
        { label: "Datum", value: new Date(loadedDecision.decisionDate).toLocaleDateString("nl-BE") },
        { label: "Vervangt", value: loadedDecision.supersedes ? `#${loadedDecision.supersedes.decisionNumber}` : "—" },
        { label: "Vervangen door", value: loadedDecision.supersededBy ? `#${loadedDecision.supersededBy.decisionNumber}` : "—" },
        { label: "Laatst gewijzigd", value: new Date(loadedDecision.updatedAt).toLocaleString("nl-BE") },
      ],
      links: [{ label: "Onderliggende pagina openen", href: `/knowledge/${loadedDecision.pageId}` }],
    };
  }, [loadedDecision]);
  usePublishActiveEntity(entitySummary);

  if (state.kind === "loading") {
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <p role="status">Beslissing wordt geladen…</p>
      </main>
    );
  }

  if (state.kind === "error") {
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <p role="alert" className="tree-error">
          Beslissing kon niet worden geladen.
        </p>
      </main>
    );
  }

  const { decision } = state;

  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <nav className="breadcrumb-line">
        <button type="button" onClick={onBack}>
          ← Terug naar beslissingen
        </button>
      </nav>

      {actionError && (
        <div className="form-error-summary" role="alert">
          {actionError}
        </div>
      )}

      <PageHeader
        eyebrow={`ADR-${decision.decisionNumber}`}
        title={decision.title}
        actions={
          <>
            <StatusBadge value={decision.status} label={decisionStatusLabels[decision.status] ?? decision.status} />
            {canEdit && decision.status === "Proposed" && (
              <>
                <button type="button" className="button primary" onClick={() => { void handleTransition("accept"); }}>
                  Accepteren
                </button>
                <button type="button" className="button secondary" onClick={() => { void handleTransition("reject"); }}>
                  Afwijzen
                </button>
                <button type="button" className="button secondary" onClick={() => { void handleTransition("withdraw"); }}>
                  Intrekken
                </button>
              </>
            )}
            {canEdit && decision.status === "Accepted" && (
              <button type="button" className="button secondary" onClick={() => { void handleTransition("withdraw"); }}>
                Intrekken
              </button>
            )}
          </>
        }
      />

      <section className="project-kpi-strip">
        <div>
          <Hash size={16} />
          <span>ADR-nummer</span>
          <strong>{decision.decisionNumber}</strong>
        </div>
        <div>
          <CalendarDays size={16} />
          <span>Datum</span>
          <strong>{decision.decisionDate}</strong>
        </div>
      </section>

      {(decision.supersedes || decision.supersededBy) && (
        <section className="surface-panel" aria-labelledby="decision-lineage-heading">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Architectuur</p>
              <h2 id="decision-lineage-heading">Lijn van beslissingen</h2>
            </div>
          </div>
          <ul className="search-results" aria-label="Lijn van beslissingen">
            {decision.supersedes && (
              <li>
                <button type="button" className="search-result-item" onClick={() => onNavigateToDecision(decision.supersedes!.id)}>
                  <span className="search-result-title"><GitBranch aria-hidden="true" size={14} /> Vervangt ADR-{decision.supersedes.decisionNumber}: {decision.supersedes.summary}</span>
                  <span className="eyebrow">{decisionStatusLabels[decision.supersedes.status] ?? decision.supersedes.status}</span>
                </button>
              </li>
            )}
            {decision.supersededBy && (
              <li>
                <button type="button" className="search-result-item" onClick={() => onNavigateToDecision(decision.supersededBy!.id)}>
                  <span className="search-result-title"><GitBranch aria-hidden="true" size={14} /> Vervangen door ADR-{decision.supersededBy.decisionNumber}: {decision.supersededBy.summary}</span>
                  <span className="eyebrow">{decisionStatusLabels[decision.supersededBy.status] ?? decision.supersededBy.status}</span>
                </button>
              </li>
            )}
          </ul>
        </section>
      )}

      <section className="surface-panel">
        <div className="section-heading">
          <div>
            <p className="eyebrow">Overzicht</p>
            <h2>Samenvatting</h2>
          </div>
        </div>
        <p className="prose-compact">{decision.summary}</p>
      </section>

      <section className="surface-panel">
        <div className="section-heading">
          <div>
            <p className="eyebrow">Documentatie</p>
            <h2>Besluit</h2>
          </div>
          <button type="button" className="button secondary" onClick={() => onNavigateToPage(decision.pageId)}>
            <FileText aria-hidden="true" size={15} />
            Onderliggende pagina bewerken
          </button>
        </div>
        {/* Server-sanitized HTML only (docs/11-markdown-and-linking.md), same as the
            ordinary Knowledge page view — an ADR is a Page under the hood. */}
        <article className="page-content prose-compact" dangerouslySetInnerHTML={decisionHtml} />
      </section>
    </main>
  );
}
