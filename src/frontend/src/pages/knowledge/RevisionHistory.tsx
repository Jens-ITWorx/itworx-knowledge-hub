import { useId, useState } from "react";
import { apiGet, apiPost, ApiError, ifMatchHeader } from "../../api/client";
import type {
  PageDetail,
  PageRevisionDetailResponse,
  PageRevisionSummary,
} from "../../api/knowledgeTypes";
import { buildLineDiff } from "./revisionDiff";
import { useStableHtml } from "../../hooks/useStableHtml";

export type RevisionHistoryProps = {
  pageId: string;
  currentETag: string;
  currentMarkdown?: string;
  onRestored: (page: PageDetail) => void;
};

type ListState =
  | { kind: "idle" }
  | { kind: "loading" }
  | { kind: "error" }
  | { kind: "ready"; items: PageRevisionSummary[] };

type PreviewState =
  | { kind: "closed" }
  | { kind: "loading"; revisionNumber: number }
  | { kind: "error"; revisionNumber: number }
  | { kind: "ready"; revision: PageRevisionDetailResponse };

/**
 * Revision history: browsing and restoring past revisions (M3-A02). Restoring never
 * rewrites history — it publishes a new current revision with the chosen snapshot's
 * content, so nothing that existed before is ever lost.
 */
export function RevisionHistory({
  pageId,
  currentETag,
  currentMarkdown = "",
  onRestored,
}: RevisionHistoryProps) {
  const headingId = useId();
  const [list, setList] = useState<ListState>({ kind: "idle" });
  const [preview, setPreview] = useState<PreviewState>({ kind: "closed" });
  const [restoring, setRestoring] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [previewMode, setPreviewMode] = useState<"diff" | "preview">("diff");
  const revisionHtml = useStableHtml(preview.kind === "ready" ? preview.revision.renderedHtml : null);

  function handleToggle(event: React.SyntheticEvent<HTMLDetailsElement>) {
    if (!event.currentTarget.open || list.kind !== "idle") {
      return;
    }

    setList({ kind: "loading" });
    apiGet<PageRevisionSummary[]>(`/api/v1/pages/${pageId}/revisions`)
      .then((items) => setList({ kind: "ready", items }))
      .catch(() => setList({ kind: "error" }));
  }

  async function handleShowRevision(revisionNumber: number) {
    setPreview({ kind: "loading", revisionNumber });
    try {
      const revision = await apiGet<PageRevisionDetailResponse>(
        `/api/v1/pages/${pageId}/revisions/${revisionNumber}`,
      );
      setPreview({ kind: "ready", revision });
    } catch {
      setPreview({ kind: "error", revisionNumber });
    }
  }

  async function handleRestore(revisionNumber: number) {
    setRestoring(true);
    setError(null);
    try {
      const restored = await apiPost<PageDetail>(
        `/api/v1/pages/${pageId}/revisions/${revisionNumber}/restore`,
        undefined,
        ifMatchHeader(currentETag),
      );
      setPreview({ kind: "closed" });
      // Refresh the list in place rather than only resetting to "idle": the <details>
      // element's open/closed state is uncontrolled (native DOM state), so if the panel
      // was already open when the restore happened, nothing would otherwise trigger a
      // re-fetch until the user closes and reopens it.
      const items = await apiGet<PageRevisionSummary[]>(
        `/api/v1/pages/${pageId}/revisions`,
      );
      setList({ kind: "ready", items });
      onRestored(restored);
    } catch (caught) {
      setError(
        caught instanceof ApiError
          ? caught.message
          : "Herstellen van deze revisie is mislukt.",
      );
    } finally {
      setRestoring(false);
    }
  }

  return (
    <details className="revision-history" onToggle={handleToggle}>
      <summary id={headingId}>Revisiegeschiedenis</summary>

      {list.kind === "loading" && <p role="status">Revisies worden geladen…</p>}
      {list.kind === "error" && (
        <p role="alert" className="tree-error">
          Revisies konden niet worden geladen.
        </p>
      )}

      {error && (
        <div className="form-error-summary" role="alert">
          {error}
        </div>
      )}

      {list.kind === "ready" && list.items.length === 0 && (
        <p>Nog geen revisies.</p>
      )}

      {list.kind === "ready" && list.items.length > 0 && (
        <ul className="revision-list" aria-labelledby={headingId}>
          {list.items.map((item) => (
            <li key={item.revisionNumber}>
              <button
                type="button"
                className="secondary-action"
                onClick={() => {
                  void handleShowRevision(item.revisionNumber);
                }}
              >
                Revisie {item.revisionNumber}: {item.title}
              </button>
              <span className="revision-meta">
                {new Date(item.createdAt).toLocaleString("nl-BE")}
                {item.changeSummary ? ` — ${item.changeSummary}` : ""}
              </span>
            </li>
          ))}
        </ul>
      )}

      {preview.kind === "loading" && (
        <p role="status">Revisie wordt geladen…</p>
      )}
      {preview.kind === "error" && (
        <p role="alert" className="tree-error">
          Revisie kon niet worden geladen.
        </p>
      )}

      {preview.kind === "ready" && (
        <div className="revision-preview">
          {/* h2, not h3: the page's only other heading is the page-level h1 (title);
              nothing on this page uses h2, so an h3 here skipped a level — a real
              axe "heading-order" violation found while writing the V2-M3 revision-
              diff Playwright test, not by inspection. */}
          <h2>
            Revisie {preview.revision.revisionNumber}: {preview.revision.title}
          </h2>
          <div
            className="revision-view-toggle"
            role="group"
            aria-label="Revisieweergave"
          >
            <button
              type="button"
              aria-pressed={previewMode === "diff"}
              onClick={() => setPreviewMode("diff")}
            >
              Verschillen
            </button>
            <button
              type="button"
              aria-pressed={previewMode === "preview"}
              onClick={() => setPreviewMode("preview")}
            >
              Voorbeeld
            </button>
          </div>
          {previewMode === "diff" ? (
            <div
              className="revision-diff"
              aria-label={`Verschil tussen revisie ${preview.revision.revisionNumber} en de huidige versie`}
            >
              {buildLineDiff(preview.revision.markdown, currentMarkdown).map(
                (line, index) => (
                  <div
                    key={`${index}-${line.kind}`}
                    className={`diff-line ${line.kind}`}
                  >
                    <span aria-hidden="true">
                      {line.kind === "added"
                        ? "+"
                        : line.kind === "removed"
                          ? "−"
                          : " "}
                    </span>
                    <code>{line.text || " "}</code>
                  </div>
                ),
              )}
            </div>
          ) : (
            <article
              className="page-content"
              dangerouslySetInnerHTML={revisionHtml}
            />
          )}
          <button
            type="button"
            className="primary-action page-action-button"
            disabled={restoring}
            onClick={() => {
              void handleRestore(preview.revision.revisionNumber);
            }}
          >
            {restoring ? "Bezig met herstellen…" : "Deze revisie herstellen"}
          </button>
        </div>
      )}
    </details>
  );
}
