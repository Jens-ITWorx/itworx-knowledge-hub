import { autocompletion, type CompletionContext, type CompletionResult } from "@codemirror/autocomplete";
import { defaultKeymap, history, historyKeymap, indentWithTab, redo, undo } from "@codemirror/commands";
import { markdown as markdownLanguage } from "@codemirror/lang-markdown";
import { openSearchPanel, searchKeymap } from "@codemirror/search";
import { EditorView, keymap, lineNumbers } from "@codemirror/view";
import CodeMirror, { type ReactCodeMirrorRef } from "@uiw/react-codemirror";
import {
  Bold, Braces, Columns2, Eye, FileUp, Focus, Heading2, Italic, Link2, List,
  Maximize2, Minimize2, Quote, Redo2, Search, Undo2, X
} from "lucide-react";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import { Group, Panel, Separator } from "react-resizable-panels";
import { apiGet, apiPost, apiPut, apiUpload, ApiError, ifMatchHeader } from "../../api/client";
import type { AttachmentSummary } from "../../api/attachmentTypes";
import type { DraftResponse, PageCreationSessionResponse, PageDetail, SearchResponse, TemplateSummary } from "../../api/knowledgeTypes";
import { documentStatusLabels, documentTypeLabels } from "../../api/knowledgeTypes";
import { useNarrowViewport } from "../../hooks/useMobileViewport";
import { newUuid } from "../../lib/uuid";
import { useToast } from "../../notifications/toast-context";
import { editorAppearance } from "./editorAppearance";
import { classifyTags, knowledgeLayer, knowledgeLayerLabels } from "./knowledgeMetadata";
import { useStableHtml } from "../../hooks/useStableHtml";
import { PageOriginBanner } from "../../components/PageOriginBanner";
import type { PageOriginInfo } from "../../api/knowledgeTypes";

/** Must match the breakpoint at which design-system/responsive.css stops docking
 * the outline beside the canvas. */
const OUTLINE_DRAWER_QUERY = "(max-width: 1024px)";

export type PageEditorPageProps = {
  mode: "create" | "edit";
  pageId?: string;
  parentPageId?: string | null;
  templateKey?: string | null;
  /** A stable key that survives a browser refresh (typically the create route's
   * `?draft=` query param — see KnowledgeEditorRoute.tsx). Falls back to a fresh
   * per-mount random key when absent, matching the component's original standalone
   * behavior (used directly by unit tests and any future caller outside the router).
   */
  resumeKey?: string | undefined;
  onSaved: (pageId: string) => void;
  onCancel: () => void;
};

type ViewMode = "write" | "split" | "preview";
type PreviewResponse = { renderedHtml: string };
/** The staged page-creation flow's client-visible state
 * (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H1). No local
 * "pending attachment" simulation exists anymore — every uploaded attachment is
 * already a real, independently valid, workspace-scoped attachment the moment its
 * upload succeeds; only *ownership* moves from the session to the page at commit. */
type StagingPhase = "idle" | "starting" | "uploading" | "publishing" | "discarding";

const documentTypes = Object.keys(documentTypeLabels);
const documentStatuses = Object.keys(documentStatusLabels);
const parseTagInput = (value: string) => value.split(",").map((tag) => tag.trim()).filter(Boolean);

/** NUL-separated so an accidental substring match across fields can never mask a real
 * change (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding M3):
 * every field the editor actually lets a user change now participates in dirty
 * detection and autosave, not just title/Markdown — a tags-only, document-type-only,
 * status-only or change-summary-only edit must activate the same "unsaved changes"
 * and `beforeunload` protection a content edit already gets. */
function buildFingerprint(
  title: string, markdown: string, tagsInput: string, documentType: string, documentStatus: string, changeSummary: string
): string {
  return [title, markdown, tagsInput, documentType, documentStatus, changeSummary].join("\u0000");
}

export function PageEditorPage({ mode, pageId, parentPageId, templateKey, resumeKey, onSaved, onCancel }: PageEditorPageProps) {
  const headingId = useId();
  const editorRef = useRef<ReactCodeMirrorRef>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);
  const toast = useToast();
  const [draftKey] = useState(() => (mode === "edit" && pageId ? pageId : (resumeKey ?? `new-${newUuid()}`)));
  // Stable for the lifetime of this compose session — safe to reuse across a manual
  // retry of the exact same commit content; the moment a commit actually succeeds this
  // component unmounts (onSaved navigates away), so the "same key, later different
  // content" conflict case cannot occur in normal use (see the ADR's H1 section).
  const [commitIdempotencyKey] = useState(() => newUuid());
  const [beginSessionIdempotencyKey] = useState(() => newUuid());
  const [loading, setLoading] = useState(mode === "edit");
  const [title, setTitle] = useState(""); const [markdown, setMarkdown] = useState("");
  // CodeMirror's React wrapper queues controlled-value echoes while its typing latch
  // is active. A delayed mobile input can leave an older echo queued and replace the
  // live document (including a final space) after React has already saved the newer
  // value. Keep the initial document stable and dispatch intentional replacements
  // directly; ordinary status/state rerenders then cannot rewrite the editor or caret.
  const [editorInitialMarkdown, setEditorInitialMarkdown] = useState("");
  const [documentType, setDocumentType] = useState("WikiPage"); const [documentStatus, setDocumentStatus] = useState("Draft");
  const [changeSummary, setChangeSummary] = useState(""); const [tagsInput, setTagsInput] = useState("");
  const [eTag, setETag] = useState<string | null>(null); const [baseRevision, setBaseRevision] = useState<number | null>(null);
  const [viewMode, setViewMode] = useState<ViewMode>(() => window.innerWidth >= 1100 ? "split" : "write");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null); const [conflict, setConflict] = useState<PageDetail | null>(null);
  const [recoverableDraft, setRecoverableDraft] = useState<DraftResponse | null>(null); const [lastSavedAt, setLastSavedAt] = useState<Date | null>(null);
  const [previewHtml, setPreviewHtml] = useState(""); const [previewPending, setPreviewPending] = useState(false);
  const previewContent = useStableHtml(previewHtml);
  const [origin, setOrigin] = useState<PageOriginInfo | null>(null);
  const [templates, setTemplates] = useState<TemplateSummary[]>([]); const [selectedTemplateKey, setSelectedTemplateKey] = useState(templateKey ?? "");
  const [outlineOpen, setOutlineOpen] = useState(false);
  // Below 1024px the docked outline is hidden by responsive.css, and until now it
  // had no replacement at all: on a tablet or phone a long document had no way to
  // jump between its own headings. Same off-canvas pattern as the knowledge tree and
  // the context inspector, with its own state so it always starts closed rather than
  // inheriting a desktop layout preference.
  const outlineIsDrawer = useNarrowViewport(OUTLINE_DRAWER_QUERY, () => setOutlineOpen(false));
  const [fullscreen, setFullscreen] = useState(false); const [publishedFingerprint, setPublishedFingerprint] = useState("");
  const [stagingSessionId, setStagingSessionId] = useState<string | null>(null);
  const [stagingPhase, setStagingPhase] = useState<StagingPhase>("idle");
  const [stagedAttachmentCount, setStagedAttachmentCount] = useState(0);

  useEffect(() => {
    let cancelled = false;
    async function load() {
      if (mode === "edit" && pageId) {
        const page = await apiGet<PageDetail>(`/api/v1/pages/${pageId}`);
        if (cancelled) return;
        setOrigin(page.origin ?? null); setTitle(page.title); setMarkdown(page.markdown); setEditorInitialMarkdown(page.markdown); setDocumentType(page.documentType); setDocumentStatus(page.documentStatus);
        setTagsInput(page.tags.join(", ")); setETag(page.eTag); setBaseRevision(page.currentRevisionNumber);
        setPublishedFingerprint(buildFingerprint(page.title, page.markdown, page.tags.join(", "), page.documentType, page.documentStatus, ""));
        try {
          const draft = await apiGet<DraftResponse>(`/api/v1/drafts/${draftKey}`);
          if (!cancelled && draft.updatedAt > page.updatedAt) setRecoverableDraft(draft);
        } catch { /* A missing draft is the normal case. */ }
      } else if (mode === "create") {
        // A create-mode draft can exist from before a refresh (M3: the route now
        // hands this component a stable resumeKey specifically so this lookup finds
        // it) — offer recovery the same way edit mode already does, rather than
        // silently starting blank.
        try {
          const draft = await apiGet<DraftResponse>(`/api/v1/drafts/${draftKey}`);
          if (!cancelled && (draft.title.length > 0 || draft.markdown.length > 0)) setRecoverableDraft(draft);
        } catch { /* No draft yet is the normal case for a fresh compose. */ }
      }
      if (!cancelled) setLoading(false);
    }
    void load();
    if (mode === "create") apiGet<TemplateSummary[]>("/api/v1/templates").then((list) => { if (!cancelled) setTemplates(list); }).catch(() => undefined);
    return () => { cancelled = true; };
  }, [mode, pageId, draftKey]);

  const fingerprint = buildFingerprint(title, markdown, tagsInput, documentType, documentStatus, changeSummary);
  const dirty = fingerprint !== publishedFingerprint && (title.length > 0 || markdown.length > 0);
  useEffect(() => {
    function protect(event: BeforeUnloadEvent) { if (dirty) { event.preventDefault(); event.returnValue = ""; } }
    window.addEventListener("beforeunload", protect); return () => window.removeEventListener("beforeunload", protect);
  }, [dirty]);

  useEffect(() => {
    if (loading || !dirty) return;
    const timeout = window.setTimeout(() => {
      void apiPut<DraftResponse>(`/api/v1/drafts/${draftKey}`, {
        pageId: mode === "edit" ? pageId : null,
        baseRevisionNumber: baseRevision,
        title,
        markdown,
        tags: parseTagInput(tagsInput),
        documentType,
        documentStatus,
        changeSummary: changeSummary || null
      })
        .then((saved) => setLastSavedAt(new Date(saved.updatedAt))).catch(() => undefined);
    }, 1500);
    return () => window.clearTimeout(timeout);
  }, [title, markdown, tagsInput, documentType, documentStatus, changeSummary, loading, dirty, draftKey, mode, pageId, baseRevision]);

  useEffect(() => {
    if (viewMode === "write") return;
    const timeout = window.setTimeout(() => {
      setPreviewPending(true);
      void apiPost<PreviewResponse>("/api/v1/pages/preview", { markdown })
        .then((preview) => setPreviewHtml(preview.renderedHtml))
        .catch(() => setPreviewHtml("<p>Voorbeeld kon niet worden geladen.</p>"))
        .finally(() => setPreviewPending(false));
    }, 260);
    return () => window.clearTimeout(timeout);
  }, [viewMode, markdown]);

  function replaceEditorMarkdown(value: string) {
    setMarkdown(value);
    setEditorInitialMarkdown(value);
    const view = editorRef.current?.view;
    if (!view) return;
    const current = view.state.doc.toString();
    if (current === value) return;
    view.dispatch({ changes: { from: 0, to: current.length, insert: value }, selection: { anchor: value.length } });
  }

  function changeViewMode(nextMode: ViewMode) {
    if (nextMode === viewMode) return;
    // Write/split/preview switch the editor's mount point. Seed the next editor
    // instance with the latest document while keeping the current instance's value
    // stable during typing and status-only rerenders.
    setEditorInitialMarkdown(markdown);
    setViewMode(nextMode);
  }

  function restoreDraft(draft: DraftResponse) {
    setTitle(draft.title); replaceEditorMarkdown(draft.markdown);
    if (draft.tags) setTagsInput(draft.tags.join(", "));
    if (draft.documentType) setDocumentType(draft.documentType);
    if (draft.documentStatus) setDocumentStatus(draft.documentStatus);
    if (draft.changeSummary) setChangeSummary(draft.changeSummary);
    setRecoverableDraft(null);
  }

  async function internalLinkCompletions(context: CompletionContext): Promise<CompletionResult | null> {
    const match = context.matchBefore(/\[\[[^\]]*$/);
    if (!match) return null;
    const query = match.text.slice(2).trim();
    if (!context.explicit && query.length < 1) return null;
    try {
      const response = await apiGet<SearchResponse>(`/api/v1/search?q=${encodeURIComponent(query || "a")}&limit=12`);
      return { from: match.from + 2, options: response.items.map((item) => ({ label: item.title, detail: item.documentType, apply: `${item.title}]]`, type: "text" })) };
    } catch { return null; }
  }

  function slashCompletions(context: CompletionContext): CompletionResult | null {
    const match = context.matchBefore(/(?:^|\s)\/[a-z-]*$/i); if (!match) return null;
    const slash = match.text.lastIndexOf("/");
    return { from: match.from + slash, options: [
      { label: "/heading", detail: "Kop niveau 2", apply: "## ", type: "keyword" },
      { label: "/checklist", detail: "Takenlijst", apply: "- [ ] ", type: "keyword" },
      { label: "/code", detail: "Codeblok", apply: "```\n\n```", type: "keyword" },
      { label: "/quote", detail: "Citaat", apply: "> ", type: "keyword" },
      { label: "/table", detail: "Tabel", apply: "| Kolom | Waarde |\n| --- | --- |\n|  |  |", type: "keyword" }
    ] };
  }

  const extensions = useMemo(() => [
    lineNumbers(), history(), markdownLanguage(), EditorView.lineWrapping,
    EditorView.contentAttributes.of({ "aria-label": "Inhoud (Markdown)" }),
    keymap.of([...defaultKeymap, ...historyKeymap, ...searchKeymap, indentWithTab]),
    autocompletion({ override: [internalLinkCompletions, slashCompletions], activateOnTyping: true }),
    editorAppearance
  ], []);

  function insertText(prefix: string, suffix = "") {
    const view = editorRef.current?.view; if (!view) return;
    const selection = view.state.selection.main; const selected = view.state.sliceDoc(selection.from, selection.to);
    view.dispatch({ changes: { from: selection.from, to: selection.to, insert: `${prefix}${selected}${suffix}` }, selection: { anchor: selection.from + prefix.length, head: selection.from + prefix.length + selected.length } });
    view.focus();
  }

  /** Lazily opens the staging session on the first attachment attempt of a *new*
   * (not-yet-published) page — reused for every subsequent upload in this compose
   * session. Returns null (and shows an error toast) if the session cannot be
   * started, so callers can bail out of the upload attempt cleanly instead of
   * silently uploading nowhere. */
  async function ensureStagingSession(): Promise<string | null> {
    if (stagingSessionId) return stagingSessionId;
    setStagingPhase("starting");
    try {
      const session = await apiPost<PageCreationSessionResponse>(
        "/api/v1/pages/staged", { parentPageId: parentPageId ?? null }, { "Idempotency-Key": beginSessionIdempotencyKey }
      );
      setStagingSessionId(session.sessionId);
      return session.sessionId;
    } catch (caught) {
      toast.showApiError(caught, "Kon geen bijlage-sessie starten");
      return null;
    } finally {
      setStagingPhase("idle");
    }
  }

  async function uploadAttachment(file: File) {
    setError(null);

    if (mode === "edit" && pageId) {
      setStagingPhase("uploading");
      try {
        const attachment = await apiUpload<AttachmentSummary>(`/api/v1/pages/${pageId}/attachments`, file);
        const inline = attachment.deliveryPolicy === "InlinePreviewEligible" ? "!" : "";
        insertText(`${inline}[${attachment.filename}](/api/v1/attachments/${attachment.id}/content)`);
        toast.showToast({ kind: "success", title: `Bijlage '${file.name}' geüpload` });
      } catch (caught) {
        setError(caught instanceof ApiError ? caught.message : "Uploaden is mislukt.");
        toast.showApiError(caught, `Bijlage '${file.name}' uploaden is mislukt`, () => { void uploadAttachment(file); });
      } finally {
        setStagingPhase("idle");
      }
      return;
    }

    // Create mode: the file is uploaded into the staging session and becomes a real,
    // independently addressable attachment immediately — its URL is already correct
    // and final, inserted at the cursor exactly like the edit-mode path above. Nothing
    // is simulated locally and nothing needs rewriting at publish time (audit finding
    // H1's "Markdown tokens server-side vervangen" preferred direction is replaced by
    // this provably-stronger alternative — see the ADR).
    const sessionId = await ensureStagingSession();
    if (!sessionId) return;

    setStagingPhase("uploading");
    try {
      const attachment = await apiUpload<AttachmentSummary>(`/api/v1/pages/staged/${sessionId}/attachments`, file);
      const inline = attachment.deliveryPolicy === "InlinePreviewEligible" ? "!" : "";
      insertText(`${inline}[${attachment.filename}](/api/v1/attachments/${attachment.id}/content)`);
      setStagedAttachmentCount((count) => count + 1);
      toast.showToast({ kind: "success", title: `Bijlage '${file.name}' geüpload`, detail: "Nog niet gepubliceerd." });
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Uploaden is mislukt.");
      // Earlier successful uploads in this same session are completely unaffected —
      // each upload is independent; the failed one alone is retryable, and nothing
      // has been published yet either way (H1's explicit "middelste upload mislukt"
      // scenario).
      toast.showApiError(caught, `Bijlage '${file.name}' uploaden is mislukt`, () => { void uploadAttachment(file); });
    } finally {
      setStagingPhase("idle");
    }
  }

  async function discardStagingSession() {
    if (!stagingSessionId) return;
    setStagingPhase("discarding");
    try {
      await apiPost(`/api/v1/pages/staged/${stagingSessionId}/discard`, {});
      toast.showToast({ kind: "info", title: "Bijlage-sessie opgeruimd", detail: `${stagedAttachmentCount} niet-gepubliceerde bijlage(n) verwijderd.` });
    } catch (caught) {
      toast.showApiError(caught, "Opruimen van de bijlage-sessie is mislukt");
    } finally {
      setStagingSessionId(null);
      setStagedAttachmentCount(0);
      setStagingPhase("idle");
    }
  }

  async function handleSubmit(force: { withETag: string } | null = null) {
    setSaving(true); setError(null);
    try {
      if (mode === "create") {
        const usingTemplate = selectedTemplateKey.length > 0;
        if (usingTemplate && stagingSessionId) {
          setError("Kies ‘Leeg document’ om bijlagen vóór de eerste publicatie op hun cursorpositie in te voegen.");
          return;
        }

        if (stagingSessionId) {
          // The atomic path (H1): one explicit publish call that also moves every
          // already-uploaded attachment's ownership to the new page, all in the same
          // server-side transaction — see CommitPageCreationSessionUseCase.
          setStagingPhase("publishing");
          const published = await apiPost<PageDetail>(
            `/api/v1/pages/staged/${stagingSessionId}/commit`,
            { title, documentType, markdown, tags: parseTagInput(tagsInput) },
            { "Idempotency-Key": commitIdempotencyKey }
          );
          setPublishedFingerprint(buildFingerprint(title, published.markdown, tagsInput, published.documentType, published.documentStatus, ""));
          setStagingSessionId(null);
          onSaved(published.id);
          return;
        }

        // No attachment was ever uploaded in this compose session — the plain,
        // single-call create path, unchanged and exactly as safe as before (there was
        // never a partial-publish risk without attachments involved).
        const created = await apiPost<PageDetail>(
          "/api/v1/pages",
          { parentPageId: parentPageId ?? null, title, documentType: usingTemplate ? null : documentType, markdown: usingTemplate ? null : markdown, templateKey: usingTemplate ? selectedTemplateKey : null, tags: parseTagInput(tagsInput) },
          { "Idempotency-Key": commitIdempotencyKey }
        );
        setPublishedFingerprint(buildFingerprint(title, created.markdown, tagsInput, created.documentType, created.documentStatus, ""));
        onSaved(created.id);
        return;
      }
      const effectiveETag = force?.withETag ?? eTag; if (!effectiveETag || !pageId) return;
      const updated = await apiPut<PageDetail>(`/api/v1/pages/${pageId}`, { title, markdown, documentType, documentStatus, changeSummary: changeSummary || null, tags: parseTagInput(tagsInput) }, ifMatchHeader(effectiveETag));
      setConflict(null); setPublishedFingerprint(buildFingerprint(title, markdown, tagsInput, documentType, documentStatus, "")); onSaved(updated.id);
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 412 && pageId) setConflict(await apiGet<PageDetail>(`/api/v1/pages/${pageId}`));
      else {
        setError(caught instanceof ApiError ? caught.message : "Opslaan is mislukt.");
        toast.showApiError(caught, mode === "create" ? "Publiceren is mislukt" : "Wijzigingen publiceren is mislukt", () => { void handleSubmit(force); });
      }
    } finally { setSaving(false); }
  }

  const headings = useMemo(() => markdown.split("\n").map((line, index) => ({ match: /^(#{1,4})\s+(.+)$/.exec(line), line: index + 1 })).filter((item): item is { match: RegExpExecArray; line: number } => item.match !== null), [markdown]);
  const metadata = useMemo(() => classifyTags(parseTagInput(tagsInput)), [tagsInput]);
  const layer = useMemo(() => knowledgeLayer(parseTagInput(tagsInput)), [tagsInput]);

  if (loading) return <main id="main-content" tabIndex={-1} className="knowledge-main"><p role="status">Pagina wordt geladen…</p></main>;

  const stagingStatusText: string | null =
    stagingPhase === "starting" ? "Bijlage-sessie wordt gestart…"
    : stagingPhase === "uploading" ? "Bijlage wordt geüpload…"
    : stagingPhase === "publishing" ? "Publiceren, inclusief bijlagen…"
    : stagingPhase === "discarding" ? "Bijlage-sessie wordt opgeruimd…"
    : null;

  return <main id="main-content" tabIndex={-1} className={fullscreen ? "editor-workspace fullscreen" : "editor-workspace"} onKeyDown={(event) => { if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "s") { event.preventDefault(); void handleSubmit(); } }}>
    <h1 className="sr-only">{mode === "create" ? "Nieuwe pagina" : `Bewerken: ${title}`}</h1>
    <header className="editor-header"><div><p className="eyebrow">{mode === "create" ? "Nieuwe kennispagina" : "Document bewerken"}</p><input id={`${headingId}-title`} className="editor-title-input" aria-label="Paginatitel" value={title} required readOnly={origin !== null} aria-readonly={origin !== null} placeholder="Naamloos document" onChange={(event) => setTitle(event.target.value)} /></div><div className="editor-header-actions"><span className={lastSavedAt ? "save-state saved" : dirty ? "save-state dirty" : "save-state"}>{saving ? "Publiceren…" : lastSavedAt ? `Concept ${lastSavedAt.toLocaleTimeString("nl-BE", { hour: "2-digit", minute: "2-digit" })}` : dirty ? "Niet-opgeslagen wijzigingen" : "Opgeslagen"}</span><button type="button" className="button secondary" onClick={onCancel}>Sluiten</button><button type="button" className="button primary" disabled={saving || !title.trim()} onClick={() => { void handleSubmit(); }}>{mode === "create" ? "Publiceren" : "Wijzigingen publiceren"}</button></div></header>
    {origin && <PageOriginBanner origin={origin} editing />}
    {mode === "edit" && (metadata.provenance.length > 0 || metadata.workflow.length > 0) && <div className="managed-content-notice" role="note"><strong>{knowledgeLayerLabels[layer]}</strong><p>Laat de vier importmarkeringen en de bronsectie intact; schrijf eigen aanvullingen uitsluitend binnen het gedeelte voor eigen notities.</p></div>}
    {recoverableDraft && <div className="editor-banner" role="status">Er is een nieuwer lokaal concept van {new Date(recoverableDraft.updatedAt).toLocaleString("nl-BE")}<button type="button" className="button secondary" onClick={() => restoreDraft(recoverableDraft)}>Concept herstellen</button></div>}
    {conflict && <div className="editor-banner conflict" role="alert"><div><strong>Versieconflict</strong><p>De gepubliceerde versie is intussen gewijzigd. Uw tekst is niet verloren.</p></div><button type="button" className="button secondary" onClick={() => { setTitle(conflict.title); replaceEditorMarkdown(conflict.markdown); setETag(conflict.eTag); setBaseRevision(conflict.currentRevisionNumber); setConflict(null); }}>Serverversie gebruiken</button><button type="button" className="button primary" onClick={() => { void handleSubmit({ withETag: conflict.eTag }); }}>Mijn versie behouden</button></div>}
    {error && <div className="editor-banner conflict" role="alert">{error}<button type="button" className="icon-button" aria-label="Melding sluiten" onClick={() => setError(null)}><X size={16} /></button></div>}
    {stagingStatusText && <div className="editor-banner" role="status" aria-live="polite">{stagingStatusText}</div>}
    <div className="editor-toolbar" aria-label="Opmaak"><button type="button" title="Ongedaan maken" onClick={() => { const view = editorRef.current?.view; if (view) undo(view); }}><Undo2 size={16} /></button><button type="button" title="Opnieuw" onClick={() => { const view = editorRef.current?.view; if (view) redo(view); }}><Redo2 size={16} /></button><span /><button type="button" title="Kop" onClick={() => insertText("## ")}><Heading2 size={16} /></button><button type="button" title="Vet" onClick={() => insertText("**", "**")}><Bold size={16} /></button><button type="button" title="Cursief" onClick={() => insertText("_", "_")}><Italic size={16} /></button><button type="button" title="Link" onClick={() => insertText("[", "](https://)")}><Link2 size={16} /></button><button type="button" title="Lijst" onClick={() => insertText("- ")}><List size={16} /></button><button type="button" title="Citaat" onClick={() => insertText("> ")}><Quote size={16} /></button><button type="button" title="Codeblok" onClick={() => insertText("```\n", "\n```")}><Braces size={16} /></button><span /><button type="button" title="Zoeken en vervangen" onClick={() => { const view = editorRef.current?.view; if (view) openSearchPanel(view); }}><Search size={16} /></button><button type="button" title="Bijlage invoegen" disabled={stagingPhase !== "idle"} onClick={() => fileInputRef.current?.click()}><FileUp size={16} /></button><input ref={fileInputRef} className="sr-only" type="file" aria-label="Bijlage selecteren" onChange={(event) => { const file = event.target.files?.[0]; if (file) void uploadAttachment(file); }} /><button type="button" title="Focusmodus" onClick={() => setFullscreen((value) => !value)}>{fullscreen ? <Minimize2 size={16} /> : <Maximize2 size={16} />}</button></div>
    <div className="editor-controls"><div className="editor-mode-switch" role="group" aria-label="Editorweergave"><button type="button" aria-pressed={viewMode === "write"} onClick={() => changeViewMode("write")}>Schrijven</button><button type="button" aria-pressed={viewMode === "split"} onClick={() => changeViewMode("split")}><Columns2 size={14} />Split</button><button type="button" aria-pressed={viewMode === "preview"} onClick={() => changeViewMode("preview")}><Eye size={14} />Voorbeeld</button></div><button type="button" className="button secondary editor-outline-toggle" aria-expanded={outlineOpen} aria-controls={`${headingId}-outline`} onClick={() => setOutlineOpen((open) => !open)}><Focus size={14} aria-hidden="true" />Outline{headings.length > 0 && <span className="count-badge">{headings.length}</span>}</button><div className="editor-metadata-compact"><label>Type<select value={documentType} disabled={mode === "create" && selectedTemplateKey.length > 0} onChange={(event) => setDocumentType(event.target.value)}>{documentTypes.map((type) => <option key={type} value={type}>{documentTypeLabels[type]}</option>)}</select></label>{mode === "edit" && <label>Status<select value={documentStatus} onChange={(event) => setDocumentStatus(event.target.value)}>{documentStatuses.map((status) => <option key={status} value={status}>{documentStatusLabels[status]}</option>)}</select></label>}{mode === "create" && templates.length > 0 && <label>Sjabloon<select value={selectedTemplateKey} onChange={(event) => setSelectedTemplateKey(event.target.value)}><option value="">Leeg document</option>{templates.map((template) => <option key={template.key} value={template.key}>{template.name}</option>)}</select></label>}</div></div>
    <div className={`editor-canvas mode-${viewMode}`} onDragOver={(event) => event.preventDefault()} onDrop={(event) => { event.preventDefault(); const file = event.dataTransfer.files[0]; if (file) void uploadAttachment(file); }}>
      {viewMode === "split" ? <Group id="knowledge-editor-split" className="editor-resizable-group" orientation="horizontal" defaultLayout={{ markdown: 50, preview: 50 }}>
        <Panel id="markdown" minSize="25%"><section className="editor-code-pane" aria-label="Markdowneditor"><CodeMirror ref={editorRef} value={editorInitialMarkdown} theme="none" extensions={extensions} onChange={setMarkdown} basicSetup={{ foldGutter: true, bracketMatching: true, closeBrackets: true, highlightActiveLine: true, autocompletion: false }} /></section></Panel>
        <Separator id="editor-separator" className="editor-splitter" aria-label="Breedte van schrijven en voorbeeld aanpassen" />
        <Panel id="preview" minSize="25%"><section className="editor-preview-pane" aria-label="Live voorbeeld" aria-busy={previewPending}><div className="preview-label"><Eye size={14} />Server-equivalent voorbeeld{previewPending && <span>Bijwerken…</span>}</div><article className="page-content" dangerouslySetInnerHTML={previewContent} /></section></Panel>
      </Group> : viewMode === "write" ? <section className="editor-code-pane" aria-label="Markdowneditor"><CodeMirror ref={editorRef} value={editorInitialMarkdown} theme="none" extensions={extensions} onChange={setMarkdown} basicSetup={{ foldGutter: true, bracketMatching: true, closeBrackets: true, highlightActiveLine: true, autocompletion: false }} /></section> : <section className="editor-preview-pane" aria-label="Live voorbeeld" aria-busy={previewPending}><div className="preview-label"><Eye size={14} />Server-equivalent voorbeeld{previewPending && <span>Bijwerken…</span>}</div><article className="page-content" dangerouslySetInnerHTML={previewContent} /></section>}
      <aside id={`${headingId}-outline`} className={outlineIsDrawer && outlineOpen ? "editor-outline drawer-open" : "editor-outline"} aria-label="Documentoutline" aria-hidden={outlineIsDrawer && !outlineOpen} inert={outlineIsDrawer && !outlineOpen} hidden={outlineIsDrawer && !outlineOpen}><div><Focus size={15} /><strong>Outline</strong><button type="button" className="icon-button outline-close" aria-label="Outline sluiten" onClick={() => setOutlineOpen(false)}><X size={16} /></button></div>{headings.length === 0 ? <span>Nog geen koppen</span> : <ol>{headings.map((heading) => <li key={`${heading.line}-${heading.match[2]}`} style={{ paddingLeft: `${(heading.match[1]?.length ?? 1) * 6}px` }}><button type="button" onClick={() => { const view = editorRef.current?.view; if (!view) return; const line = view.state.doc.line(Math.min(heading.line, view.state.doc.lines)); view.dispatch({ selection: { anchor: line.from }, scrollIntoView: true }); view.focus(); setOutlineOpen(false); }}>{heading.match[2]}</button></li>)}</ol>}</aside>
    {outlineIsDrawer && outlineOpen && <button type="button" className="outline-scrim" aria-label="Outline sluiten" onClick={() => setOutlineOpen(false)} />}
    </div>
    <footer className="editor-footer"><label>Labels<input value={tagsInput} onChange={(event) => setTagsInput(event.target.value)} placeholder="netwerk, referentie" /></label>{mode === "edit" && <label>Wijzigingssamenvatting<input value={changeSummary} onChange={(event) => setChangeSummary(event.target.value)} placeholder="Wat is veranderd?" /></label>}{stagedAttachmentCount > 0 && <span className="staged-attachment-status">{stagedAttachmentCount} bijlage{stagedAttachmentCount === 1 ? "" : "n"} klaar — nog niet gepubliceerd <button type="button" className="link-button" disabled={stagingPhase !== "idle"} onClick={() => { void discardStagingSession(); }}>alles opnieuw beginnen</button></span>}<span className="editor-word-count">{markdown.length.toLocaleString("nl-BE")} tekens · {markdown.split(/\s+/).filter(Boolean).length.toLocaleString("nl-BE")} woorden</span></footer>
  </main>;
}
