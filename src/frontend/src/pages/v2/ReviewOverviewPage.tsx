import { ClipboardCheck } from "lucide-react";
import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { getReviewQueue, getReviewSummary, type ReviewQueueItem, type ReviewState, type ReviewSummary } from "../../api/curation";
import { documentTypeLabels } from "../../api/knowledgeTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

const tabs: { state: ReviewState; label: string; explanation: (summary: ReviewSummary) => string }[] = [
  { state: "outdated", label: "Gewijzigd sinds review", explanation: () => "Na de laatste controle is een nieuwe versie gepubliceerd." },
  { state: "never", label: "Nooit nagekeken", explanation: () => "Deze pagina's werden nog nooit als gecontroleerd gemarkeerd." },
  { state: "due", label: "Review verouderd", explanation: (summary) => `De huidige versie werd langer dan ${summary.dueAfterDays} dagen geleden nagekeken.` }
];

type ListState = { request: string } & ({ kind: "error" } | { kind: "ready"; items: ReviewQueueItem[]; nextCursor: string | null });

const date = (value: string) => new Date(value).toLocaleDateString("nl-BE", { day: "numeric", month: "short", year: "numeric" });

/** Which pages need a content check (M12): never reviewed, changed since the review, or
 * reviewed too long ago. Reviewing itself stays on the page ("Nagekeken"). */
export default function ReviewOverviewPage() {
  useDocumentTitle("Herziening");
  const [params, setParams] = useSearchParams();
  const requested = params.get("status");
  const state: ReviewState = requested === "never" || requested === "due" ? requested : "outdated";
  const [summary, setSummary] = useState<ReviewSummary | null>(null);
  const [summaryFailed, setSummaryFailed] = useState(false);
  const [loaded, setLoaded] = useState<ListState | null>(null);
  const [loadingMore, setLoadingMore] = useState(false);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    getReviewSummary(controller.signal)
      .then((value) => { setSummary(value); setSummaryFailed(false); })
      .catch(() => { if (!controller.signal.aborted) setSummaryFailed(true); });
    return () => controller.abort();
  }, [reload]);

  const request = `${state}:${reload}`;
  useEffect(() => {
    const controller = new AbortController();
    getReviewQueue(state, null, controller.signal)
      .then((page) => setLoaded({ request, kind: "ready", items: page.items, nextCursor: page.nextCursor }))
      .catch(() => { if (!controller.signal.aborted) setLoaded({ request, kind: "error" }); });
    return () => controller.abort();
  }, [state, request]);
  // A result for an earlier filter is never shown as the current one.
  const list: ListState | { kind: "loading" } = loaded && loaded.request === request ? loaded : { kind: "loading" };

  async function loadMore() {
    if (list.kind !== "ready" || !list.nextCursor) return;
    setLoadingMore(true);
    try {
      const page = await getReviewQueue(state, list.nextCursor);
      setLoaded({ request, kind: "ready", items: [...list.items, ...page.items], nextCursor: page.nextCursor });
    } catch {
      setLoaded({ request, kind: "error" });
    } finally {
      setLoadingMore(false);
    }
  }

  const active = tabs.find((tab) => tab.state === state)!;
  return <main id="main-content" tabIndex={-1} className="workspace-page review-overview-page">
    <PageHeader eyebrow="Kennisbank · Kwaliteit" title="Herziening" description="Welke pagina's verdienen een controle? Open een pagina en markeer daar de revisie als gecontroleerd zodra de inhoud klopt." />
    {summaryFailed && <p className="form-error-summary" role="alert">De aantallen konden niet worden geladen.</p>}
    <nav className="review-filter" aria-label="Soort herziening">
      {tabs.map((tab) => {
        const count = summary ? summary[tab.state] : null;
        return <button key={tab.state} type="button" className={tab.state === state ? "review-filter-option selected" : "review-filter-option"} aria-pressed={tab.state === state}
          onClick={() => setParams(tab.state === "outdated" ? {} : { status: tab.state })}>
          <strong>{count ?? "…"}</strong><span>{tab.label}</span>
        </button>;
      })}
      {summary && <p className="review-filter-current"><ClipboardCheck size={16} aria-hidden="true" />{summary.current} pagina's zijn actueel nagekeken.</p>}
    </nav>
    <section className="surface-panel" aria-labelledby="review-list-title">
      <h2 id="review-list-title">{active.label}</h2>
      <p className="field-hint">{summary ? active.explanation(summary) : null}</p>
      {list.kind === "loading" && <LoadingState label="Pagina's laden…" />}
      {list.kind === "error" && <ErrorState title="De lijst kon niet worden geladen." onRetry={() => setReload((value) => value + 1)} />}
      {list.kind === "ready" && list.items.length === 0 && <div className="large-empty"><h3>Niets te doen</h3><p>Er zijn geen pagina's in deze lijst.</p></div>}
      {list.kind === "ready" && list.items.length > 0 && <>
        <ul className="review-list">
          {list.items.map((item) => <li key={item.pageId}>
            <Link to={`/knowledge/${item.pageId}/${item.slug}`}>{item.title}</Link>
            <span className="review-meta">
              {item.parentTitle && <span>in {item.parentTitle}</span>}
              <span>{documentTypeLabels[item.documentType] ?? item.documentType}</span>
              <span>gewijzigd {date(item.updatedAt)}</span>
              {item.reviewedAt && <span>nagekeken {date(item.reviewedAt)} (versie {item.reviewedRevisionNumber} van {item.currentRevisionNumber})</span>}
            </span>
          </li>)}
        </ul>
        {list.nextCursor && <button type="button" className="secondary-action" disabled={loadingMore} onClick={() => { void loadMore(); }}>{loadingMore ? "Laden…" : "Meer laden"}</button>}
      </>}
    </section>
  </main>;
}
