import { useEffect, useMemo, useRef, useState } from "react";
import { apiGet, apiPost, ApiError, ifMatchHeader } from "../../api/client";
import type { PageDetail } from "../../api/knowledgeTypes";
import {
  documentStatusLabels,
  documentTypeLabels,
} from "../../api/knowledgeTypes";
import { Attachments } from "./Attachments";
import { Backlinks } from "./Backlinks";
import { ContentReview } from "./ContentReview";
import { PageOriginBanner } from "../../components/PageOriginBanner";
import { DocumentOutline } from "./DocumentOutline";
import { FavoriteToggle } from "./FavoriteToggle";
import { PageActions } from "../../components/PageActions";
import { RevisionHistory } from "./RevisionHistory";
import { usePublishActiveEntity, type ActiveEntitySummary } from "../../layouts/active-entity-context";
import { StatusBadge } from "../../components/ProductPrimitives";
import {
  classifyTags,
  knowledgeLayer,
  knowledgeLayerLabels,
} from "./knowledgeMetadata";
import { extractOutline } from "./outlineHeadings";

export type PageViewPageProps = {
  pageId: string;
  canEdit?: boolean;
  onEdit: (pageId: string) => void;
  onNavigate: (pageId: string) => void;
  onCreateChild: (parentPageId: string) => void;
  onChanged: () => void;
  onLoaded?: (page: PageDetail) => void | Promise<void>;
};

type LoadState =
  | { kind: "loading" }
  | { kind: "error"; notFound?: boolean }
  | { kind: "ready"; page: PageDetail };

export function PageViewPage({
  pageId,
  canEdit = true,
  onEdit,
  onNavigate,
  onCreateChild,
  onChanged,
  onLoaded,
}: PageViewPageProps) {
  const [state, setState] = useState<LoadState>({ kind: "loading" });
  const [actionError, setActionError] = useState<string | null>(null);
  const [loadAttempt, setLoadAttempt] = useState(0);
  const contentRef = useRef<HTMLElement>(null);
  const onLoadedRef = useRef(onLoaded);
  useEffect(() => { onLoadedRef.current = onLoaded; }, [onLoaded]);

  useEffect(() => {
    let cancelled = false;

    apiGet<PageDetail>(`/api/v1/pages/${pageId}`)
      .then((page) => {
        if (!cancelled) {
          setState({ kind: "ready", page });
          try {
            void Promise.resolve(onLoadedRef.current?.(page)).catch(() => undefined);
          } catch {
            // Ancillary visit recording must never turn a successful read into an error.
          }
        }
      })
      .catch((error: unknown) => {
        if (!cancelled) {
          setState({ kind: "error", notFound: error instanceof ApiError && error.status === 404 });
        }
      });

    return () => {
      cancelled = true;
    };
  }, [pageId, loadAttempt]);

  useEffect(() => {
    function editFromKeyboard(event: KeyboardEvent) {
      const target = event.target as HTMLElement | null;
      const isTyping =
        target?.matches("input, textarea, select, [contenteditable='true']") ??
        false;
      if (
        canEdit &&
        state.kind === "ready" &&
        !state.page.trashedAt &&
        !isTyping &&
        (event.ctrlKey || event.metaKey) &&
        event.key.toLowerCase() === "e"
      ) {
        event.preventDefault();
        onEdit(state.page.id);
      }
    }
    window.addEventListener("keydown", editFromKeyboard);
    return () => window.removeEventListener("keydown", editFromKeyboard);
  }, [canEdit, onEdit, state]);

  async function handleTrash() {
    if (state.kind !== "ready") {
      return;
    }

    setActionError(null);
    try {
      await apiPost(
        `/api/v1/pages/${pageId}/trash`,
        undefined,
        ifMatchHeader(state.page.eTag),
      );
      onChanged();
      if (state.page.parentPageId) {
        onNavigate(state.page.parentPageId);
        return;
      }
      // A root page has nowhere to navigate to: refetch in place so the trashed state
      // (and the restore action) is reflected immediately rather than leaving a stale
      // "Naar prullenbak" button visible after the page was actually trashed.
      setState({ kind: "loading" });
      const refreshed = await apiGet<PageDetail>(`/api/v1/pages/${pageId}`);
      setState({ kind: "ready", page: refreshed });
    } catch (error) {
      setActionError(
        error instanceof ApiError
          ? error.message
          : "Verplaatsen naar prullenbak is mislukt.",
      );
    }
  }

  async function handleRestore() {
    if (state.kind !== "ready") {
      return;
    }

    setActionError(null);
    try {
      await apiPost(
        `/api/v1/pages/${pageId}/restore`,
        undefined,
        ifMatchHeader(state.page.eTag),
      );
      onChanged();
      setState({ kind: "loading" });
      const refreshed = await apiGet<PageDetail>(`/api/v1/pages/${pageId}`);
      setState({ kind: "ready", page: refreshed });
    } catch (error) {
      setActionError(
        error instanceof ApiError ? error.message : "Herstellen is mislukt.",
      );
    }
  }

  const loadedPage = state.kind === "ready" ? state.page : null;
  const renderedHtml = loadedPage?.renderedHtml ?? "";
  const outline = useMemo(() => extractOutline(renderedHtml), [renderedHtml]);
  // One stable object per HTML string. React 19 re-assigns innerHTML whenever the
  // dangerouslySetInnerHTML object changes identity, which would replace the rendered
  // content on every re-render (losing focus and the attributes added below).
  const contentHtml = useMemo(() => ({ __html: renderedHtml }), [renderedHtml]);

  // Wide tables and code blocks scroll horizontally; make each one reachable with the
  // keyboard (WCAG 2.1.1). Only an attribute is added to the already-rendered,
  // server-sanitized elements; no HTML is generated here.
  useEffect(() => {
    for (const element of contentRef.current?.querySelectorAll<HTMLElement>("pre, table") ?? []) {
      if (!element.hasAttribute("tabindex")) element.tabIndex = 0;
    }
  }, [renderedHtml]);
  // Context inspector (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md — closing a
  // known gap left open since V2-R3: only Service/Project published a summary
  // before this). Called unconditionally, before any early return, so the rules of
  // hooks are respected.
  const entitySummary = useMemo<ActiveEntitySummary | null>(() => {
    if (!loadedPage) return null;
    return {
      kind: "Wikipagina",
      title: loadedPage.title,
      badges: (
        <>
          <StatusBadge value={loadedPage.documentStatus} label={documentStatusLabels[loadedPage.documentStatus] ?? loadedPage.documentStatus} />
          <span className="source-chip automated">{documentTypeLabels[loadedPage.documentType] ?? loadedPage.documentType}</span>
        </>
      ),
      facts: [
        { label: "Revisie", value: `#${loadedPage.currentRevisionNumber}` },
        { label: "Laatst gewijzigd", value: new Date(loadedPage.updatedAt).toLocaleString("nl-BE") },
        { label: "Gepubliceerd", value: loadedPage.publishedAt ? new Date(loadedPage.publishedAt).toLocaleString("nl-BE") : "Niet gepubliceerd" },
      ],
      tags: loadedPage.tags,
    };
  }, [loadedPage]);
  usePublishActiveEntity(entitySummary);

  if (state.kind === "loading" || (state.kind === "ready" && state.page.id !== pageId)) {
    return (
      <main id="main-content" tabIndex={-1} className="knowledge-main">
        <p role="status">Pagina wordt geladen…</p>
      </main>
    );
  }

  if (state.kind === "error") {
    return (
      <main id="main-content" tabIndex={-1} className="knowledge-main">
        <div className="system-result error" role="alert">
          <strong>Pagina kon niet worden geladen</strong>
          {state.notFound && <p>Deze pagina bestaat niet meer of is niet toegankelijk.</p>}
          <button type="button" className="secondary-action" onClick={() => {
            setState({ kind: "loading" });
            setLoadAttempt((attempt) => attempt + 1);
          }}>Opnieuw proberen</button>
        </div>
      </main>
    );
  }

  const { page } = state;
  const tags = classifyTags(page.tags);
  const layer = knowledgeLayer(page.tags);

  return (
    <main id="main-content" tabIndex={-1} className="knowledge-main">
      <nav aria-label="Broodkruimel" className="breadcrumb">
        <ol>
          {page.breadcrumb.map((entry, index) => (
            <li key={entry.id}>
              {index === page.breadcrumb.length - 1 ? (
                <span aria-current="page">{entry.title}</span>
              ) : (
                <button type="button" onClick={() => onNavigate(entry.id)}>
                  {entry.title}
                </button>
              )}
            </li>
          ))}
        </ol>
      </nav>

      {page.trashedAt && (
        <div className="form-error-summary" role="status">
          Deze pagina staat in de prullenbak.
          <button
            type="button"
            className="secondary-action"
            onClick={() => void handleRestore()}
          >
            Herstellen
          </button>
        </div>
      )}

      {actionError && (
        <div className="form-error-summary" role="alert">
          {actionError}
        </div>
      )}

      <div className="page-heading">
        <div>
          <p className="eyebrow">
            {knowledgeLayerLabels[layer]} ·{" "}
            {documentTypeLabels[page.documentType] ?? page.documentType}
          </p>
          <h1>{page.title}</h1>
        </div>
        <div className="page-heading-aside">
          <span className="status-chip">
            {documentStatusLabels[page.documentStatus] ?? page.documentStatus}
          </span>
          {!page.trashedAt && <FavoriteToggle pageId={page.id} />}
        </div>
      </div>

      {tags.content.length > 0 && (
        <ul className="tag-list" aria-label="Labels">
          {tags.content.map((tag) => (
            <li key={tag} className="tag-chip">
              {tag}
            </li>
          ))}
        </ul>
      )}

      {page.origin && <PageOriginBanner origin={page.origin} />}

      {!page.trashedAt && (
        <ContentReview
          page={page}
          canReview={canEdit}
          onReviewed={(reviewed) => setState({ kind: "ready", page: reviewed })}
          onReload={() => {
            setState({ kind: "loading" });
            setLoadAttempt((attempt) => attempt + 1);
          }}
        />
      )}

      {canEdit && !page.trashedAt && (
        <PageActions
          page={page}
          onEdit={() => onEdit(page.id)}
          onCreateChild={() => onCreateChild(page.id)}
          onNavigate={onNavigate}
          onUpdated={(updated) => {
            setState({ kind: "ready", page: updated });
            onChanged();
          }}
          onTrash={() => void handleTrash()}
        />
      )}

      {/* Server-sanitized HTML only (docs/11-markdown-and-linking.md): never raw
          author-controlled Markdown rendered as HTML on the client. */}
      <div className={outline.length >= 2 ? "document-body has-outline" : "document-body"}>
        <DocumentOutline headings={outline} contentRef={contentRef} />
        <article
          ref={contentRef}
          className="page-content"
          dangerouslySetInnerHTML={contentHtml}
        />
      </div>

      {(tags.provenance.length > 0 || tags.workflow.length > 0) && (
        <details className="provenance-panel">
          <summary>Broninformatie en beheerstatus</summary>
          <p>
            Deze technische metadata ondersteunt herleidbaarheid en
            gecontroleerde synchronisatie. Ze is geen inhoudelijk label.
          </p>
          <dl className="provenance-grid">
            <div>
              <dt>Kennislaag</dt>
              <dd>{knowledgeLayerLabels[layer]}</dd>
            </div>
            {tags.provenance.length > 0 && (
              <div>
                <dt>Herkomst</dt>
                <dd>{tags.provenance.join(", ")}</dd>
              </div>
            )}
            {tags.workflow.length > 0 && (
              <div>
                <dt>Workflow</dt>
                <dd>{tags.workflow.join(", ")}</dd>
              </div>
            )}
          </dl>
        </details>
      )}

      <div className="page-supplemental">
        <Attachments pageId={page.id} />
        <Backlinks pageId={page.id} onNavigate={onNavigate} />
        <RevisionHistory
          pageId={page.id}
          currentETag={page.eTag}
          currentMarkdown={page.markdown}
          onRestored={(restored) => setState({ kind: "ready", page: restored })}
        />
      </div>
    </main>
  );
}
