import * as Dialog from "@radix-ui/react-dialog";
import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import { GitFork, X } from "lucide-react";
import { useId, useState, type FormEvent } from "react";
import { apiGet } from "../api/client";
import {
  applyBranchOperation,
  parseLabels,
  previewBranchOperation,
  undoBranchOperation,
  type BranchOperationKind,
  type BranchOperationPreview,
  type BranchOperationRequest,
  type BranchOperationResult
} from "../api/curation";
import type { PageDetail } from "../api/knowledgeTypes";
import { documentStatusLabels } from "../api/knowledgeTypes";

const kindLabels: Record<BranchOperationKind, string> = {
  "set-status": "Status wijzigen",
  "add-labels": "Labels toevoegen",
  "remove-labels": "Labels verwijderen"
};

function pages(count: number) {
  return count === 1 ? "1 pagina" : `${count} pagina's`;
}

/**
 * Changes this page and every non-trashed page below it at once (ADR-047): set a status
 * (for example Concept → Actief) or add/remove labels (for example rag:publish). Always
 * shows a preview first, and offers undo right after applying.
 */
export function BranchOperationItem({ page, onUpdated }: { page: PageDetail; onUpdated: (page: PageDetail) => void }) {
  const ids = useId();
  const [open, setOpen] = useState(false);
  const [kind, setKind] = useState<BranchOperationKind>("set-status");
  const [status, setStatus] = useState("Active");
  const [labels, setLabels] = useState("");
  const [preview, setPreview] = useState<BranchOperationPreview | null>(null);
  const [result, setResult] = useState<BranchOperationResult | null>(null);
  const [undone, setUndone] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  function reset() {
    setKind("set-status"); setStatus("Active"); setLabels("");
    setPreview(null); setResult(null); setUndone(null); setError(null);
  }

  function request(): BranchOperationRequest {
    return kind === "set-status"
      ? { rootPageId: page.id, kind, status, labels: null }
      : { rootPageId: page.id, kind, status: null, labels: parseLabels(labels) };
  }

  // Any change to the form invalidates the preview, so "Toepassen" always matches what was shown.
  function changed(update: () => void) {
    update(); setPreview(null); setError(null);
  }

  async function refreshPage() {
    try {
      onUpdated(await apiGet<PageDetail>(`/api/v1/pages/${page.id}`));
    } catch {
      // The operation itself succeeded; the page view reloads on its next visit.
    }
  }

  async function showPreview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (kind !== "set-status" && parseLabels(labels).length === 0) {
      setError("Vul minstens één label in.");
      return;
    }
    setBusy(true); setError(null);
    try { setPreview(await previewBranchOperation(request())); }
    catch (caught) { setError(caught instanceof Error ? caught.message : "Het voorbeeld kon niet worden opgehaald."); }
    finally { setBusy(false); }
  }

  async function apply() {
    setBusy(true); setError(null);
    try { setResult(await applyBranchOperation(request())); await refreshPage(); }
    catch (caught) { setError(caught instanceof Error ? caught.message : "De takbewerking is mislukt."); }
    finally { setBusy(false); }
  }

  async function undo() {
    if (!result) return;
    setBusy(true); setError(null);
    try {
      const outcome = await undoBranchOperation(result.id);
      setUndone(outcome.skippedPageCount > 0
        ? `Ongedaan gemaakt: ${pages(outcome.restoredPageCount)} hersteld, ${pages(outcome.skippedPageCount)} overgeslagen omdat ze intussen gewijzigd zijn.`
        : `Ongedaan gemaakt: ${pages(outcome.restoredPageCount)} hersteld.`);
      await refreshPage();
    } catch (caught) { setError(caught instanceof Error ? caught.message : "Ongedaan maken is mislukt."); }
    finally { setBusy(false); }
  }

  const what = kind === "set-status"
    ? `status ${documentStatusLabels[status] ?? status}`
    : `${kind === "add-labels" ? "toevoegen" : "verwijderen"}: ${parseLabels(labels).join(", ")}`;

  return <Dialog.Root open={open} onOpenChange={(next) => { setOpen(next); if (next) reset(); }}>
    <Dialog.Trigger asChild>
      <DropdownMenu.Item className="dropdown-item" onSelect={(event) => event.preventDefault()}><GitFork aria-hidden="true" size={15} />Tak bewerken</DropdownMenu.Item>
    </Dialog.Trigger>
    <Dialog.Portal><Dialog.Overlay className="dialog-overlay" /><Dialog.Content className="editorial-dialog">
      <div className="dialog-heading"><div>
        <p className="eyebrow">Documentstructuur</p>
        <Dialog.Title>Tak bewerken</Dialog.Title>
        <Dialog.Description>Wijzig “{page.title}” en alle pagina’s eronder in één keer. Pagina’s in de prullenbak blijven ongemoeid. Je ziet eerst wat er verandert en kan het nadien ongedaan maken.</Dialog.Description>
      </div><Dialog.Close className="icon-button" aria-label="Sluiten"><X size={18} /></Dialog.Close></div>
      {error && <div className="form-error-summary" role="alert">{error}</div>}
      {result ? <div aria-live="polite">
        <div className="system-result success" role="status">
          <p>{pages(result.affectedPageCount)} gewijzigd ({what}).{result.skippedPageCount > 0 && ` ${pages(result.skippedPageCount)} overgeslagen omdat ze al het maximum aantal labels hebben.`}</p>
          {undone && <p>{undone}</p>}
        </div>
        <div className="dialog-actions">
          {!undone && <button type="button" className="button secondary" disabled={busy} onClick={() => { void undo(); }}>{busy ? "Bezig…" : "Ongedaan maken"}</button>}
          <Dialog.Close className="button primary" type="button">Sluiten</Dialog.Close>
        </div>
      </div> : <form onSubmit={(event) => { void showPreview(event); }}>
        <fieldset className="form-grid">
          <legend className="full">Wat wil je doen?</legend>
          {(Object.keys(kindLabels) as BranchOperationKind[]).map((value) => <label key={value} className="full radio-option">
            <input type="radio" name="kind" value={value} checked={kind === value} onChange={() => changed(() => setKind(value))} />{kindLabels[value]}
          </label>)}
          {kind === "set-status"
            ? <label className="full">Nieuwe status<select value={status} onChange={(event) => changed(() => setStatus(event.target.value))}>
                {Object.entries(documentStatusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}
              </select></label>
            : <>
                <label className="full">Labels<input value={labels} aria-describedby={`${ids}-labels-hint`} onChange={(event) => changed(() => setLabels(event.target.value))} /></label>
                <p id={`${ids}-labels-hint`} className="field-hint full">Gescheiden door komma’s, bijvoorbeeld rag:publish, rag:space:unraid. Maximaal 10.</p>
              </>}
        </fieldset>
        <div aria-live="polite">{preview && <div className="system-result" role="status">
          <p><strong>{pages(preview.affectedPageCount)}</strong> van {pages(preview.branchPageCount)} in deze tak {preview.affectedPageCount === 1 ? "verandert" : "veranderen"}.{preview.skippedPageCount > 0 && ` ${pages(preview.skippedPageCount)} overgeslagen omdat ze al het maximum aantal labels hebben.`}</p>
          {preview.samplePageTitles.length > 0 && <ul>{preview.samplePageTitles.map((title, index) => <li key={`${index}-${title}`}>{title}</li>)}</ul>}
          {preview.affectedPageCount > preview.samplePageTitles.length && <p className="field-hint">En nog {preview.affectedPageCount - preview.samplePageTitles.length} andere.</p>}
          {kind === "set-status" && preview.affectedPageCount > 0 && <p className="field-hint">Elke gewijzigde pagina krijgt een nieuwe revisie in haar geschiedenis.</p>}
        </div>}</div>
        <div className="dialog-actions">
          <Dialog.Close className="button secondary" type="button">Annuleren</Dialog.Close>
          {preview && preview.affectedPageCount > 0
            ? <button type="button" className="button primary" disabled={busy} onClick={() => { void apply(); }}>{busy ? "Toepassen…" : `Toepassen op ${pages(preview.affectedPageCount)}`}</button>
            : <button type="submit" className="button primary" disabled={busy}>{busy ? "Bezig…" : "Voorbeeld bekijken"}</button>}
        </div>
      </form>}
    </Dialog.Content></Dialog.Portal>
  </Dialog.Root>;
}
