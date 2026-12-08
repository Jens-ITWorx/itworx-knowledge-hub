import { AlertTriangle, Clock3, FileText, Gauge, ShieldAlert, Timer } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { apiGet, apiPost, apiPut, ApiError, ifMatchHeader } from "../../api/client";
import type { RunbookDetail, UpdateRunbookProfileRequest } from "../../api/projectTypes";
import { runbookRiskLabels, runbookStatusLabels } from "../../api/projectTypes";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { usePublishActiveEntity, type ActiveEntitySummary } from "../../layouts/active-entity-context";
import { useStableHtml } from "../../hooks/useStableHtml";
import { textValue } from "./formHelpers";

export type RunbookDetailViewProps = {
  runbookId: string;
  canEdit: boolean;
  onBack: () => void;
  onNavigateToPage: (pageId: string) => void;
};

type State = { kind: "loading" } | { kind: "error" } | { kind: "ready"; runbook: RunbookDetail };

export function RunbookDetailView({ runbookId, canEdit, onBack, onNavigateToPage }: RunbookDetailViewProps) {
  const [state, setState] = useState<State>({ kind: "loading" });
  const [actionError, setActionError] = useState<string | null>(null);
  const [profileFormOpen, setProfileFormOpen] = useState(false);

  async function load() {
    setState({ kind: "loading" });
    try {
      const runbook = await apiGet<RunbookDetail>(`/api/v1/runbooks/${runbookId}`);
      setState({ kind: "ready", runbook });
    } catch {
      setState({ kind: "error" });
    }
  }

  useEffect(() => {
    let cancelled = false;

    // No explicit "loading" setState here: the component's initial state is already
    // { kind: "loading" } (see DecisionDetailView's identical note). Its caller
    // (RunbookWorkspacePage) must key it by runbookId for the same reason.
    apiGet<RunbookDetail>(`/api/v1/runbooks/${runbookId}`)
      .then((runbook) => {
        if (!cancelled) {
          setState({ kind: "ready", runbook });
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
  }, [runbookId]);

  async function handleValidate() {
    if (state.kind !== "ready") {
      return;
    }
    setActionError(null);
    try {
      await apiPost(`/api/v1/runbooks/${runbookId}/validate`, undefined, ifMatchHeader(state.runbook.eTag));
      await load();
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : "Valideren is mislukt.");
    }
  }

  async function handleUpdateProfile(formData: FormData) {
    if (state.kind !== "ready") {
      return;
    }
    setActionError(null);
    const estimatedDuration = textValue(formData, "estimatedDurationMinutes");
    const request: UpdateRunbookProfileRequest = {
      owner: state.runbook.owner,
      riskLevel: textValue(formData, "riskLevel"),
      status: textValue(formData, "status"),
      requiresMaintenanceWindow: formData.get("requiresMaintenanceWindow") === "on",
      estimatedDurationMinutes: estimatedDuration.length > 0 ? Number(estimatedDuration) : null,
      reviewDueAt: null
    };

    try {
      await apiPut(`/api/v1/runbooks/${runbookId}/profile`, request, ifMatchHeader(state.runbook.eTag));
      setProfileFormOpen(false);
      await load();
    } catch (error) {
      setActionError(error instanceof ApiError ? error.message : "Profiel bijwerken is mislukt.");
    }
  }

  const loadedRunbook = state.kind === "ready" ? state.runbook : null;
  const runbookHtml = useStableHtml(loadedRunbook?.renderedHtml);
  // Context inspector (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md — closing a
  // known gap left open since V2-R3: only Service/Project published a summary before
  // this). Called unconditionally, before any early return, so the rules of hooks
  // are respected.
  const entitySummary = useMemo<ActiveEntitySummary | null>(() => {
    if (!loadedRunbook) return null;
    return {
      kind: "Runbook",
      title: loadedRunbook.title,
      badges: (
        <>
          <StatusBadge value={loadedRunbook.status} label={runbookStatusLabels[loadedRunbook.status] ?? loadedRunbook.status} />
          {loadedRunbook.isStale && <span className="status-chip warning">Verouderd</span>}
        </>
      ),
      facts: [
        { label: "Risiconiveau", value: runbookRiskLabels[loadedRunbook.riskLevel] ?? loadedRunbook.riskLevel },
        { label: "Onderhoudsvenster", value: loadedRunbook.requiresMaintenanceWindow ? "Vereist" : "Niet vereist" },
        {
          label: "Laatst gevalideerd",
          value: loadedRunbook.lastValidatedAt ? new Date(loadedRunbook.lastValidatedAt).toLocaleString("nl-BE") : "Nooit",
        },
        { label: "Laatst gewijzigd", value: new Date(loadedRunbook.updatedAt).toLocaleString("nl-BE") },
      ],
      links: [{ label: "Onderliggende pagina openen", href: `/knowledge/${loadedRunbook.pageId}` }],
    };
  }, [loadedRunbook]);
  usePublishActiveEntity(entitySummary);

  if (state.kind === "loading") {
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <p role="status">Runbook wordt geladen…</p>
      </main>
    );
  }

  if (state.kind === "error") {
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <p role="alert" className="tree-error">
          Runbook kon niet worden geladen.
        </p>
      </main>
    );
  }

  const { runbook } = state;

  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <nav className="breadcrumb-line">
        <button type="button" onClick={onBack}>
          Runbooks
        </button>
        <span>/</span>
        <span>{runbook.title}</span>
      </nav>

      {actionError && (
        <div className="form-error-summary" role="alert">
          {actionError}
        </div>
      )}

      {runbook.isStale && (
        <div className="form-error-summary" role="status">
          <AlertTriangle aria-hidden="true" size={16} />
          Deze runbook is gewijzigd sinds de laatste validatie en moet opnieuw worden gevalideerd
          voordat een operator er blindelings op mag vertrouwen.
        </div>
      )}

      {!runbook.isStale && runbook.lastValidatedAt && (
        <p role="status">Laatst gevalideerd op {new Date(runbook.lastValidatedAt).toLocaleString("nl-BE")}.</p>
      )}

      <PageHeader
        eyebrow="Runbook workspace"
        title={runbook.title}
        actions={
          <>
            <StatusBadge value={runbook.status} label={runbookStatusLabels[runbook.status] ?? runbook.status} />
            {canEdit && (
              <button type="button" className="button secondary" onClick={() => setProfileFormOpen((open) => !open)}>
                {profileFormOpen ? "Annuleren" : "Profiel bewerken"}
              </button>
            )}
            {canEdit && (
              <button type="button" className="button primary" onClick={() => { void handleValidate(); }}>
                Valideren tegen huidige revisie
              </button>
            )}
          </>
        }
      />

      <section className="project-kpi-strip">
        <div>
          <ShieldAlert size={16} />
          <span>Risiconiveau</span>
          <strong>{runbookRiskLabels[runbook.riskLevel] ?? runbook.riskLevel}</strong>
        </div>
        <div>
          <Timer size={16} />
          <span>Geschatte duur</span>
          <strong>{runbook.estimatedDurationMinutes ? `${runbook.estimatedDurationMinutes} min` : "Onbekend"}</strong>
        </div>
        <div>
          <Gauge size={16} />
          <span>Onderhoudsvenster</span>
          <strong>{runbook.requiresMaintenanceWindow ? "Vereist" : "Niet vereist"}</strong>
        </div>
        <div>
          <Clock3 size={16} />
          <span>Huidige revisie</span>
          <strong>#{runbook.currentRevisionNumber}</strong>
        </div>
      </section>

      {profileFormOpen && (
        <section className="surface-panel">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Operationeel profiel</p>
              <h2>Profiel bewerken</h2>
            </div>
          </div>
          <form
            onSubmit={(event) => {
              event.preventDefault();
              void handleUpdateProfile(new FormData(event.currentTarget));
            }}
          >
            <div className="editor-metadata-row">
              <div className="field">
                <label htmlFor="runbook-risk">Risiconiveau</label>
                <select id="runbook-risk" name="riskLevel" defaultValue={runbook.riskLevel}>
                  {Object.entries(runbookRiskLabels).map(([value, label]) => (
                    <option key={value} value={value}>
                      {label}
                    </option>
                  ))}
                </select>
              </div>
              <div className="field">
                <label htmlFor="runbook-status">Status</label>
                <select id="runbook-status" name="status" defaultValue={runbook.status}>
                  {Object.entries(runbookStatusLabels).map(([value, label]) => (
                    <option key={value} value={value}>
                      {label}
                    </option>
                  ))}
                </select>
              </div>
            </div>
            <div className="field">
              <label htmlFor="runbook-duration">Geschatte duur (minuten)</label>
              <input
                id="runbook-duration"
                name="estimatedDurationMinutes"
                type="number"
                min={0}
                defaultValue={runbook.estimatedDurationMinutes ?? undefined}
              />
            </div>
            <div className="field checkbox-field">
              <label>
                <input type="checkbox" name="requiresMaintenanceWindow" defaultChecked={runbook.requiresMaintenanceWindow} />
                Vereist onderhoudsvenster
              </label>
            </div>
            <button type="submit" className="button primary">
              Profiel opslaan
            </button>
          </form>
        </section>
      )}

      <section className="surface-panel">
        <div className="section-heading">
          <div>
            <p className="eyebrow">Documentatie</p>
            <h2>Procedure</h2>
          </div>
          <button type="button" className="button secondary" onClick={() => onNavigateToPage(runbook.pageId)}>
            <FileText aria-hidden="true" size={15} />
            Onderliggende pagina bewerken
          </button>
        </div>
        {/* Server-sanitized HTML only — a runbook is a Page under the hood; the
            platform only displays and validates structure, it never executes the
            steps (docs/16-runbooks-and-adrs.md). */}
        <article className="page-content prose-compact" dangerouslySetInnerHTML={runbookHtml} />
      </section>
    </main>
  );
}
