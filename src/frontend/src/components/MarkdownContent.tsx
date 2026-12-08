import { useEffect, useState } from "react";
import { apiPost } from "../api/client";

type PreviewMarkdownResponse = { renderedHtml: string };

type MarkdownContentProps = {
  markdown: string;
  emptyMessage: string;
  className?: string;
};

/**
 * Renders a free-text Markdown field (project `currentStateMarkdown`, an update's
 * `summaryMarkdown`, etc.) through the exact same server-side, sanitized rendering
 * pipeline real wiki pages use — `POST /api/v1/pages/preview`
 * (docs/adr/ADR-029-v2-r5-final-hardening.md). Never `dangerouslySetInnerHTML`s
 * unsanitized text: the HTML this component sets always came back from the server's
 * own Markdig + HtmlSanitizer pass, the same trust boundary `PageViewPage.tsx`/
 * `PageEditorPage.tsx`'s live preview already rely on.
 */
export function MarkdownContent({ markdown, emptyMessage, className }: MarkdownContentProps) {
  const trimmed = markdown.trim();
  const [result, setResult] = useState<
    { kind: "loading" } | { kind: "error" } | { kind: "ready"; content: { __html: string } }
  >({ kind: "loading" });

  useEffect(() => {
    if (!trimmed) {
      return;
    }
    let cancelled = false;
    apiPost<PreviewMarkdownResponse>("/api/v1/pages/preview", { markdown })
      .then((response) => {
        if (!cancelled) // One stable object per response: React 19 re-assigns innerHTML whenever
          // the dangerouslySetInnerHTML object changes identity.
          setResult({ kind: "ready", content: { __html: response.renderedHtml } });
      })
      .catch(() => {
        if (!cancelled) setResult({ kind: "error" });
      });
    return () => {
      cancelled = true;
    };
  }, [markdown, trimmed]);

  if (!trimmed) {
    return <p className="field-hint">{emptyMessage}</p>;
  }
  if (result.kind === "loading") {
    return <p className="field-hint" role="status">Inhoud wordt weergegeven…</p>;
  }
  if (result.kind === "error") {
    // Falls back to plain, safely React-escaped text — never raw HTML, and never a
    // blank/broken panel just because the render call failed.
    return <p>{markdown}</p>;
  }
  return <div className={className ?? "page-content"} dangerouslySetInnerHTML={result.content} />;
}
