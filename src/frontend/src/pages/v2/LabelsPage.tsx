import { Tags } from "lucide-react";
import { useEffect, useId, useRef, useState } from "react";
import type { FormEvent } from "react";
import { ApiError } from "../../api/client";
import {
  applyTagOperation,
  describeBranchOperation,
  describeTagOperation,
  getBranchOperations,
  getTagOperations,
  getTags,
  previewTagOperation,
  undoBranchOperation,
  undoTagOperation,
  type BranchOperationSummary,
  type TagOperationKind,
  type TagOperationPreview,
  type TagOperationSummary,
  type TagUsage
} from "../../api/curation";
import { useSession } from "../../auth/session-context";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

type Action = { kind: TagOperationKind; sources: string[]; target: string };
type Message = { tone: "success" | "error"; text: string; undoId?: string };

const dateTime = (value: string) => new Date(value).toLocaleString("nl-BE", { day: "numeric", month: "short", year: "numeric", hour: "2-digit", minute: "2-digit" });

function errorText(error: unknown, fallback: string): string {
  if (error instanceof ApiError && error.status === 0) return "Geen verbinding met de server. Probeer het opnieuw.";
  if (error instanceof ApiError && error.problem.detail) return error.problem.detail;
  return fallback;
}

/** Workspace-wide label management (M12, ADR-044). Everyone sees the labels; editors and
 * administrators can rename, merge and remove them, always after a preview, and can undo. */
export default function LabelsPage() {
  useDocumentTitle("Labels");
  const { state: sessionState } = useSession();
  const role = sessionState.kind === "ready" ? sessionState.session.role : null;
  const canEdit = role === "Editor" || role === "Administrator";
  const filterId = useId();
  const targetId = useId();
  const panelHeading = useRef<HTMLHeadingElement>(null);

  const [tags, setTags] = useState<TagUsage[] | null>(null);
  const [loadFailed, setLoadFailed] = useState(false);
  const [history, setHistory] = useState<TagOperationSummary[]>([]);
  const [branchHistory, setBranchHistory] = useState<BranchOperationSummary[]>([]);
  const [filter, setFilter] = useState("");
  const [selected, setSelected] = useState<string[]>([]);
  const [action, setAction] = useState<Action | null>(null);
  const [preview, setPreview] = useState<TagOperationPreview | null>(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState<Message | null>(null);

  const [refresh, setRefresh] = useState(0);
  const reload = () => setRefresh((value) => value + 1);

  useEffect(() => {
    const controller = new AbortController();
    Promise.all([
      getTags(controller.signal),
      canEdit ? getTagOperations(controller.signal) : Promise.resolve([]),
      // A failing history must not hide the labels themselves.
      canEdit ? getBranchOperations(controller.signal).catch((): BranchOperationSummary[] => []) : Promise.resolve([])
    ])
      .then(([nextTags, nextHistory, nextBranchHistory]) => { setTags(nextTags); setHistory(nextHistory); setBranchHistory(nextBranchHistory); setLoadFailed(false); })
      .catch(() => { if (!controller.signal.aborted) setLoadFailed(true); });
    return () => controller.abort();
  }, [canEdit, refresh]);
  // Move focus to the panel only when it opens, never while the person types in it.
  const [openedCount, setOpenedCount] = useState(0);
  useEffect(() => { if (openedCount > 0) panelHeading.current?.focus(); }, [openedCount]);

  function open(kind: TagOperationKind, sources: string[], target = "") {
    setAction({ kind, sources, target });
    setPreview(null);
    setMessage(null);
    setOpenedCount((value) => value + 1);
  }

  function close() {
    setAction(null);
    setPreview(null);
  }

  async function showPreview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!action) return;
    setBusy(true);
    setMessage(null);
    try {
      setPreview(await previewTagOperation({ kind: action.kind, sourceTags: action.sources, targetTag: action.kind === "rename" ? action.target : null }));
    } catch (error) {
      setMessage({ tone: "error", text: errorText(error, "Het voorbeeld kon niet worden berekend.") });
    } finally {
      setBusy(false);
    }
  }

  async function confirm() {
    if (!action) return;
    setBusy(true);
    try {
      const result = await applyTagOperation({ kind: action.kind, sourceTags: action.sources, targetTag: action.kind === "rename" ? action.target : null });
      setMessage({ tone: "success", text: `${describeTagOperation({ kind: action.kind, sourceTags: action.sources, targetTag: action.target })}: ${result.affectedPageCount} pagina's aangepast.`, undoId: result.id });
      setSelected([]);
      close();
      reload();
    } catch (error) {
      setMessage({ tone: "error", text: errorText(error, "De labelbewerking is mislukt; er is niets gewijzigd.") });
    } finally {
      setBusy(false);
    }
  }

  async function undo(id: string, branch = false) {
    setBusy(true);
    try {
      const result = branch ? await undoBranchOperation(id) : await undoTagOperation(id);
      setMessage({
        tone: "success",
        text: result.skippedPageCount > 0
          ? `Ongedaan gemaakt op ${result.restoredPageCount} pagina's. ${result.skippedPageCount} pagina's zijn sindsdien gewijzigd en bleven ongemoeid.`
          : `Ongedaan gemaakt op ${result.restoredPageCount} pagina's.`
      });
      reload();
    } catch (error) {
      setMessage({ tone: "error", text: errorText(error, "Ongedaan maken is mislukt.") });
    } finally {
      setBusy(false);
    }
  }

  if (loadFailed && !tags) {
    return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="De labels konden niet worden geladen." onRetry={reload} /></main>;
  }
  if (!tags) {
    return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Labels laden…" /></main>;
  }

  const needle = filter.trim().toLocaleLowerCase("nl-BE");
  const visible = needle ? tags.filter((tag) => tag.tag.toLocaleLowerCase("nl-BE").includes(needle)) : tags;
  const toggle = (tag: string) => setSelected((current) => current.includes(tag) ? current.filter((item) => item !== tag) : [...current, tag]);

  return <main id="main-content" tabIndex={-1} className="workspace-page labels-page">
    <PageHeader eyebrow="Kennisbank · Ordening" title="Labels" description={canEdit
      ? "Hernoem, voeg samen of verwijder labels in de hele kennisbank. Je ziet altijd eerst welke pagina's veranderen, en elke bewerking kan je ongedaan maken."
      : "Alle labels in de kennisbank en hoeveel pagina's ze gebruiken."} />

    <div role="status" aria-live="polite">
      {message && <div className={message.tone === "success" ? "form-success" : "form-error-summary"}>
        <span>{message.text}</span>
        {message.undoId && <button type="button" className="link-button" disabled={busy} onClick={() => { void undo(message.undoId!); }}>Ongedaan maken</button>}
      </div>}
    </div>

    {action && <section className="surface-panel label-action" aria-labelledby="label-action-title">
      <h2 id="label-action-title" ref={panelHeading} tabIndex={-1}>
        {action.kind === "remove" ? "Label verwijderen" : action.sources.length > 1 ? "Labels samenvoegen" : "Label hernoemen"}
      </h2>
      <p>{action.sources.map((tag) => `‘${tag}’`).join(", ")}</p>
      <form onSubmit={(event) => { void showPreview(event); }}>
        {action.kind === "rename" && <div className="field">
          <label htmlFor={targetId}>Nieuw label</label>
          <input id={targetId} value={action.target} maxLength={64} required onChange={(event) => { setAction({ ...action, target: event.target.value }); setPreview(null); }} />
        </div>}
        {!preview && <div className="label-action-buttons">
          <button type="submit" className="secondary-action" disabled={busy || (action.kind === "rename" && action.target.trim().length === 0)}>Voorbeeld bekijken</button>
          <button type="button" className="secondary-action" onClick={close}>Annuleren</button>
        </div>}
      </form>
      {preview && <div className="label-preview">
        {preview.affectedPageCount === 0
          ? <p>Geen enkele pagina verandert.</p>
          : <>
            <p><strong>{preview.affectedPageCount} pagina's</strong> worden aangepast{preview.samplePageTitles.length < preview.affectedPageCount ? ", onder andere:" : ":"}</p>
            <ul>{preview.samplePageTitles.map((title) => <li key={title}>{title}</li>)}</ul>
          </>}
        <div className="label-action-buttons">
          {preview.affectedPageCount > 0 && <button type="button" className="secondary-action" disabled={busy} onClick={() => { void confirm(); }}>{busy ? "Bezig…" : "Bevestigen"}</button>}
          <button type="button" className="secondary-action" onClick={close}>Annuleren</button>
        </div>
      </div>}
    </section>}

    <section className="surface-panel" aria-labelledby="labels-title">
      <div className="labels-toolbar">
        <h2 id="labels-title"><Tags size={18} aria-hidden="true" /> {tags.length} labels</h2>
        <div className="field">
          <label htmlFor={filterId}>Labels filteren</label>
          <input id={filterId} type="search" value={filter} onChange={(event) => setFilter(event.target.value)} />
        </div>
        {canEdit && selected.length >= 2 && <button type="button" className="secondary-action" onClick={() => open("rename", selected)}>{selected.length} labels samenvoegen</button>}
      </div>
      {tags.length === 0
        ? <div className="large-empty"><h3>Nog geen labels</h3><p>Labels voeg je toe bij het bewerken van een pagina.</p></div>
        : <table className="labels-table">
          <caption className="sr-only">Labels met het aantal pagina's</caption>
          <thead><tr>
            {canEdit && <th scope="col"><span className="sr-only">Selecteren</span></th>}
            <th scope="col">Label</th>
            <th scope="col">Pagina's</th>
            <th scope="col">In prullenbak</th>
            {canEdit && <th scope="col"><span className="sr-only">Acties</span></th>}
          </tr></thead>
          <tbody>{visible.map((tag) => <tr key={tag.tag}>
            {canEdit && <td><input type="checkbox" aria-label={`${tag.tag} selecteren`} checked={selected.includes(tag.tag)} onChange={() => toggle(tag.tag)} /></td>}
            <th scope="row">{tag.tag}</th>
            <td>{tag.activePageCount}</td>
            <td>{tag.trashedPageCount}</td>
            {canEdit && <td className="labels-row-actions">
              <button type="button" className="link-button" aria-label={`${tag.tag} hernoemen`} onClick={() => open("rename", [tag.tag], tag.tag)}>Hernoemen</button>
              <button type="button" className="link-button" aria-label={`${tag.tag} verwijderen`} onClick={() => open("remove", [tag.tag])}>Verwijderen</button>
            </td>}
          </tr>)}</tbody>
        </table>}
      {visible.length === 0 && tags.length > 0 && <p>Geen labels gevonden voor deze filter.</p>}
    </section>

    {canEdit && <section className="surface-panel" aria-labelledby="label-history-title">
      <h2 id="label-history-title">Recente labelbewerkingen</h2>
      {history.length === 0
        ? <p>Nog geen labelbewerkingen.</p>
        : <ul className="label-history">{history.map((operation) => <li key={operation.id}>
          <span>{describeTagOperation(operation)} · {operation.affectedPageCount} pagina's · {operation.createdByName ?? "onbekend"} · {dateTime(operation.createdAt)}</span>
          {operation.undoneAt
            ? <span className="field-hint">Ongedaan gemaakt op {dateTime(operation.undoneAt)}</span>
            : <button type="button" className="link-button" disabled={busy} onClick={() => { void undo(operation.id); }}>Ongedaan maken</button>}
        </li>)}</ul>}
    </section>}

    {canEdit && <section className="surface-panel" aria-labelledby="branch-history-title">
      <h2 id="branch-history-title">Recente takbewerkingen</h2>
      <p className="field-hint">Een takbewerking wijzigt een pagina en alles eronder in één keer. Je start ze op een pagina via <strong>Meer pagina-acties → Tak bewerken</strong>.</p>
      {branchHistory.length === 0
        ? <p>Nog geen takbewerkingen.</p>
        : <ul className="label-history">{branchHistory.map((operation) => <li key={operation.id}>
          <span>{describeBranchOperation(operation)} · {operation.affectedPageCount} pagina's · {operation.createdByName ?? "onbekend"} · {dateTime(operation.createdAt)}</span>
          {operation.undoneAt
            ? <span className="field-hint">Ongedaan gemaakt op {dateTime(operation.undoneAt)}</span>
            : <button type="button" className="link-button" disabled={busy} aria-label={`Ongedaan maken: ${describeBranchOperation(operation)}`} onClick={() => { void undo(operation.id, true); }}>Ongedaan maken</button>}
        </li>)}</ul>}
    </section>}
  </main>;
}
