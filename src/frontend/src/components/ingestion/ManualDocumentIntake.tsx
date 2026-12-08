import { useRef, useState, type FormEvent } from "react";
import { Link } from "react-router";
import { createManualProposal, getIngestionProposal, problemMessage, submitManualProposal, uploadProposalSource } from "../../api/intake";
import { ApiError } from "../../api/client";
import type { IngestionProposalDetail } from "../../api/intakeTypes";

const maxSourceBytes = 100 * 1024 * 1024;
const supported = /\.(pdf|docx|doc|md|markdown|txt)$/i;
const newKey = () => globalThis.crypto?.randomUUID?.() ?? `manual-${Date.now()}-${Math.random().toString(36).slice(2)}`;

export function ManualDocumentIntake({ onSubmitted }: { onSubmitted: () => void }) {
  const [title, setTitle] = useState("");
  const [markdown, setMarkdown] = useState("");
  const [documentType, setDocumentType] = useState("Reference");
  const [file, setFile] = useState<File | null>(null);
  const [draft, setDraft] = useState<IngestionProposalDetail | null>(null);
  const [completed, setCompleted] = useState<IngestionProposalDetail | null>(null);
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const createKey = useRef(newKey());
  const uploadKey = useRef(newKey());
  const correlationId = useRef(newKey());

  const reset = () => {
    setTitle(""); setMarkdown(""); setDocumentType("Reference"); setFile(null); setDraft(null); setCompleted(null); setError("");
    createKey.current = newKey(); uploadKey.current = newKey(); correlationId.current = newKey();
  };

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!file || !title.trim()) return;
    if (!supported.test(file.name) || file.size > maxSourceBytes || file.size === 0) {
      setError("Kies een PDF, Word-, Markdown- of tekstbestand van maximaal 100 MB.");
      return;
    }
    setPending(true); setError("");
    try {
      let current = draft;
      if (!current) {
        const isText = /\.(md|markdown|txt)$/i.test(file.name) && file.size <= 1024 * 1024;
        const content = markdown.trim() || (isText ? await file.text() : "Origineel document beschikbaar als bijlage.");
        current = await createManualProposal({
          manifest: `Handmatig document: ${title.trim()}`,
          correlationId: correlationId.current,
          publication: { title: title.trim(), markdown: content, documentType, documentStatus: "Draft", mutationKind: "CreatePage" },
        }, createKey.current);
        setDraft(current);
      }
      // A prior request may have committed even when its response was lost.
      // Refresh before retrying an upload or submit so the current ETag and
      // already-staged source determine the next safe operation.
      if (draft) {
        current = await getIngestionProposal(current.id);
        setDraft(current);
      }
      if (current.status === "ReadyForReview") {
        setCompleted(current); onSubmitted(); return;
      }
      if (current.sources.length === 0) {
        current = await uploadProposalSource(current.id, file, current.etag, uploadKey.current);
        setDraft(current);
      }
      current = await submitManualProposal(current.id, current.etag);
      setDraft(current); setCompleted(current); onSubmitted();
    } catch (cause) {
      setError(cause instanceof ApiError ? problemMessage(cause.problem).title : "Het document kon niet worden ingediend. Probeer opnieuw.");
    } finally { setPending(false); }
  };

  return <section className="surface-panel manual-intake" aria-labelledby="manual-intake-title">
    <div className="section-heading"><div><p className="eyebrow">Document toevoegen</p><h2 id="manual-intake-title">Nieuw document</h2></div></div>
    <p>Voeg een bron toe als bijlage en controleer de conceptpagina voordat u publiceert.</p>
    {completed ? <div role="status" className="positive-empty"><strong>Document staat klaar voor beoordeling.</strong><Link to={`/knowledge/intake/${encodeURIComponent(completed.id)}`}>Bekijk voorstel</Link><button type="button" className="button secondary" onClick={reset}>Nog een document toevoegen</button></div> :
      <form className="manual-intake-form" onSubmit={(event) => void submit(event)}>
        <label>Documenttitel<input required maxLength={200} value={title} disabled={pending || Boolean(draft)} onChange={(event) => setTitle(event.target.value)} /></label>
        <label>Documenttype<select value={documentType} disabled={pending || Boolean(draft)} onChange={(event) => setDocumentType(event.target.value)}><option value="Reference">Referentie</option><option value="WikiPage">Wikipagina</option><option value="StudyNote">Studienota</option><option value="ProjectDocument">Projectdocument</option><option value="Runbook">Runbook</option></select></label>
        <label>Bestand<input required type="file" accept=".pdf,.docx,.doc,.md,.markdown,.txt" disabled={pending || Boolean(draft)} onChange={(event) => setFile(event.target.files?.[0] ?? null)} /></label>
        <label>Inhoud of toelichting<textarea rows={4} value={markdown} disabled={pending || Boolean(draft)} onChange={(event) => setMarkdown(event.target.value)} placeholder="Optioneel. Kleine tekst- en Markdownbestanden worden automatisch overgenomen." /></label>
        <p className="form-help">PDF en Word blijven als origineel bestand bewaard. Voeg een korte toelichting toe voor de kennisbankpagina.</p>
        {error && <p role="alert" className="form-error">{error}</p>}
        <div className="manual-intake-actions"><button className="button primary" type="submit" disabled={pending || !file || !title.trim()}>{pending ? "Bezig met toevoegen…" : draft ? "Indienen hervatten" : "Document toevoegen"}</button>{draft && <Link to={`/knowledge/intake/${encodeURIComponent(draft.id)}`}>Open conceptvoorstel</Link>}</div>
      </form>}
  </section>;
}
