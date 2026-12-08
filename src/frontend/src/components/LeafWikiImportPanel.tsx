import { useId, useState } from "react";
import { apiPost, ApiError } from "../api/client";
import { newUuid } from "../lib/uuid";
import type {
  ExecuteImportResponse,
  ImportPreflightResponse,
  RollbackImportResponse
} from "../api/adminTypes";

type State =
  | { kind: "idle" }
  | { kind: "preflighting" }
  | { kind: "preflighted"; sourceRelativePath: string; result: ImportPreflightResponse }
  | { kind: "executing"; sourceRelativePath: string; jobId: string }
  | { kind: "executed"; jobId: string; result: ExecuteImportResponse }
  | { kind: "rollingBack"; jobId: string }
  | { kind: "rolledBack"; result: RollbackImportResponse };

/**
 * LeafWiki import, closed for the admin UI in V2-M7 (previously API-first only —
 * see CURRENT_STATE.md "What is not yet complete" and ADR-013). Deliberately a
 * single sequential panel, not a multi-page wizard: preflight → review plan/
 * blockers/warnings → execute (only once no blockers remain) → optionally roll
 * back. Never touches a real LeafWiki source directly — it only ever reads
 * whatever an operator has placed under the server-side configured imports root
 * (`KnowledgeHub:Paths:Imports`), matching docs/17-leafwiki-migration.md exactly.
 */
export function LeafWikiImportPanel() {
  const [state, setState] = useState<State>({ kind: "idle" });
  const [sourceRelativePath, setSourceRelativePath] = useState("");
  const [error, setError] = useState<string | null>(null);
  const pathInputId = useId();

  async function runPreflight() {
    setError(null);
    setState({ kind: "preflighting" });
    try {
      const result = await apiPost<ImportPreflightResponse>("/api/v1/admin/imports/preflight", {
        sourceRelativePath,
        idempotencyKey: newUuid()
      });
      setState({ kind: "preflighted", sourceRelativePath, result });
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Preflight is mislukt.");
      setState({ kind: "idle" });
    }
  }

  async function runExecute(jobId: string, path: string, preflightResult: ImportPreflightResponse) {
    setError(null);
    setState({ kind: "executing", sourceRelativePath: path, jobId });
    try {
      const result = await apiPost<ExecuteImportResponse>(
        `/api/v1/admin/imports/${jobId}/execute?sourceRelativePath=${encodeURIComponent(path)}`
      );
      setState({ kind: "executed", jobId, result });
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Importeren is mislukt.");
      setState({ kind: "preflighted", sourceRelativePath: path, result: preflightResult });
    }
  }

  async function runRollback(jobId: string) {
    setError(null);
    setState({ kind: "rollingBack", jobId });
    try {
      const result = await apiPost<RollbackImportResponse>(`/api/v1/admin/imports/${jobId}/rollback`);
      setState({ kind: "rolledBack", result });
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Ongedaan maken is mislukt.");
    }
  }

  function reset() {
    setError(null);
    setState({ kind: "idle" });
    setSourceRelativePath("");
  }

  return (
    <section className="status-card admin-section" aria-labelledby="leafwiki-import-title">
      <div className="section-heading">
        <div>
          <p className="eyebrow">Migratie</p>
          <h2 id="leafwiki-import-title">LeafWiki-import</h2>
          <p>
            Leest alleen-lezen vanaf een map die de beheerder vooraf onder de
            geconfigureerde importmap heeft geplaatst. De bron wordt nooit gewijzigd;
            niets wordt overschreven of stilzwijgend samengevoegd.
          </p>
        </div>
      </div>

      {error && <div className="form-error-summary" role="alert">{error}</div>}

      {(state.kind === "idle" || state.kind === "preflighting") && (
        <form
          className="admin-form"
          onSubmit={(event) => {
            event.preventDefault();
            void runPreflight();
          }}
        >
          <div className="field">
            <label htmlFor={pathInputId}>Relatief pad onder de importmap</label>
            <input
              id={pathInputId}
              value={sourceRelativePath}
              onChange={(event) => setSourceRelativePath(event.target.value)}
              placeholder="bijv. leafwiki-export-2026-08"
              disabled={state.kind === "preflighting"}
            />
          </div>
          <button type="submit" className="primary-action page-action-button" disabled={state.kind === "preflighting"}>
            {state.kind === "preflighting" ? "Preflight wordt uitgevoerd…" : "Preflight uitvoeren"}
          </button>
        </form>
      )}

      {state.kind === "preflighted" && (
        <div className="import-preflight-result">
          <p>
            Adapter <strong>{state.result.adapterName ?? "onbekend"}</strong>: {state.result.discoveredCount} item(s)
            gevonden, {state.result.plannedCount} gepland om te importeren.
          </p>

          {state.result.blockers.length > 0 && (
            <div className="form-error-summary" role="alert">
              <strong>Blokkerende problemen — importeren is niet mogelijk:</strong>
              <ul>
                {state.result.blockers.map((blocker) => (
                  <li key={blocker}>{blocker}</li>
                ))}
              </ul>
            </div>
          )}

          {state.result.warnings.length > 0 && (
            <div className="form-error-summary" role="status">
              <strong>Waarschuwingen:</strong>
              <ul>
                {state.result.warnings.map((warning) => (
                  <li key={warning}>{warning}</li>
                ))}
              </ul>
            </div>
          )}

          {state.result.items.length > 0 && (
            // .data-table's <th> is position: sticky, which needs a scoped
            // overflow:auto ancestor (matching DataTable.tsx's own established
            // pattern) — without it, sticky positions relative to the page's own
            // scroll instead, so the header floats over and intercepts clicks on
            // whatever content comes after the table (found by a real mobile
            // Playwright run failing to click "Importeren", not by inspection).
            // tabIndex={0} is the same real scrollable-region-focusable
            // (WCAG 2.1.1/2.1.3) fix already applied in DataTable.tsx (V2-M4).
            <div className="table-scroll" tabIndex={0}>
              <table className="data-table" aria-label="Importplan">
                <thead>
                  <tr>
                    <th>Bron</th>
                    <th>Soort</th>
                    <th>Voorgestelde titel</th>
                    <th>Conflict</th>
                  </tr>
                </thead>
                <tbody>
                  {state.result.items.map((item) => (
                    <tr key={item.sourceIdentity}>
                      <td><code>{item.sourceIdentity}</code></td>
                      <td>{item.kind}</td>
                      <td>{item.proposedTitle}</td>
                      <td>{item.conflict === "None" ? "—" : item.conflict}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}

          <div className="admin-token-actions">
            {state.result.jobId && state.result.blockers.length === 0 && (
              <button
                type="button"
                className="primary-action"
                onClick={() => void runExecute(state.result.jobId!, state.sourceRelativePath, state.result)}
              >
                Importeren
              </button>
            )}
            <button type="button" className="secondary-action" onClick={reset}>
              Annuleren
            </button>
          </div>
        </div>
      )}

      {state.kind === "executing" && <p role="status">Importeren wordt uitgevoerd…</p>}

      {state.kind === "executed" && (
        <div className="import-preflight-result">
          <p>
            Status: <strong>{state.result.status}</strong> — {state.result.imported} geïmporteerd,{" "}
            {state.result.skipped} overgeslagen, {state.result.failed} mislukt.
          </p>
          {state.result.diagnostics.length > 0 && (
            <ul>
              {state.result.diagnostics.map((diagnostic) => (
                <li key={diagnostic}>{diagnostic}</li>
              ))}
            </ul>
          )}
          <div className="admin-token-actions">
            <button type="button" className="secondary-action" onClick={() => void runRollback(state.jobId)}>
              Importtaak ongedaan maken
            </button>
            <button type="button" className="secondary-action" onClick={reset}>
              Nieuwe import starten
            </button>
          </div>
        </div>
      )}

      {state.kind === "rollingBack" && <p role="status">Ongedaan maken…</p>}

      {state.kind === "rolledBack" && (
        <div className="form-success" role="status">
          <p>
            Ongedaan gemaakt: {state.result.removedPages} pagina&apos;s verwijderd,{" "}
            {state.result.preservedPages} behouden (sindsdien bewerkt),{" "}
            {state.result.removedAttachments} bijlagen verwijderd.
          </p>
          <button type="button" className="secondary-action" onClick={reset}>
            Nieuwe import starten
          </button>
        </div>
      )}
    </section>
  );
}
