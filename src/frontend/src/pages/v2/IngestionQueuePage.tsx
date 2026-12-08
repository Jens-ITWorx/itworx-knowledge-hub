import { useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { ApiError } from "../../api/client";
import { getIngestionProposals, problemMessage } from "../../api/intake";
import type { IngestionQueueFilters as QueueFilters, PaginatedIngestionProposals, ProblemDetails } from "../../api/intakeTypes";
import { EmptyState } from "../../components/ingestion/EmptyState";
import { ErrorState } from "../../components/ingestion/ErrorState";
import { IngestionQueueFilters } from "../../components/ingestion/IngestionQueueFilters";
import { IngestionQueueTable } from "../../components/ingestion/IngestionQueueTable";
import { ingestionQueueDefaults, parseIngestionQueueFilters } from "../../components/ingestion/ingestionQueueFilterState";
import { LoadingState } from "../../components/ingestion/LoadingState";
import { ManualDocumentIntake } from "../../components/ingestion/ManualDocumentIntake";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
type QueueState = { kind: "loading"; previous?: PaginatedIngestionProposals } | { kind: "ready"; page: PaginatedIngestionProposals } | { kind: "error"; error: ProblemDetails; previous?: PaginatedIngestionProposals };
function problemFrom(error: unknown): ProblemDetails {
  const source = error instanceof ApiError ? error.problem : {};
  return { title: problemMessage(source).title, ...(source.status !== undefined ? { status: source.status } : {}), ...(source.correlationId ? { correlationId: source.correlationId } : {}) };
}
function toSearchParams(filters: QueueFilters): URLSearchParams { const next = new URLSearchParams(); if (filters.status) next.set("status", filters.status); if (filters.projectId) next.set("projectId", filters.projectId); if (filters.submitterId) next.set("submitterId", filters.submitterId); if (filters.minAgeDays !== undefined) next.set("minAgeDays", String(filters.minAgeDays)); if (filters.risk) next.set("risk", filters.risk); if (filters.documentType) next.set("documentType", filters.documentType); if (filters.pageSize !== ingestionQueueDefaults.pageSize) next.set("pageSize", String(filters.pageSize)); return next; }
export default function IngestionQueuePage() {
  useDocumentTitle("Kennisintake"); const [params, setParams] = useSearchParams(); const [refresh, setRefresh] = useState(0); const search = params.toString(); const filters = useMemo(() => parseIngestionQueueFilters(search), [search]); const [state, setState] = useState<QueueState>({ kind: "loading" }); const [loadingMoreFor, setLoadingMoreFor] = useState<string | null>(null); const loadMoreRequest = useRef<AbortController | null>(null); const requestKey = `${search}:${refresh}`; const loadingMore = loadingMoreFor === requestKey;
  useEffect(() => { loadMoreRequest.current?.abort(); const controller = new AbortController(); getIngestionProposals(filters, controller.signal).then((page) => { if (!controller.signal.aborted) setState({ kind: "ready", page }); }).catch((error: unknown) => { if (controller.signal.aborted) return; const problem = problemFrom(error); setState((current) => { const previous = current.kind === "ready" ? current.page : current.kind === "loading" ? current.previous : current.previous; return previous ? { kind: "error", error: problem, previous } : { kind: "error", error: problem }; }); }); return () => { controller.abort(); loadMoreRequest.current?.abort(); }; }, [filters, refresh]);
  const startLoading = () => setState((current) => { const previous = current.kind === "ready" ? current.page : current.kind === "loading" ? current.previous : current.previous; return previous ? { kind: "loading", previous } : { kind: "loading" }; });
  const updateFilters = (next: QueueFilters) => { startLoading(); setParams(toSearchParams(next)); }; const page = state.kind === "ready" ? state.page : state.previous; const error = state.kind === "error" ? state.error : undefined;
  const recovery = error ? problemMessage(error) : null;
  const recover = () => { startLoading(); setRefresh((value) => value + 1); };
  const loadMore = async () => {
    if (!page?.nextCursor || loadingMore || state.kind === "loading") return;
    const cursor = page.nextCursor;
    const requestScope = requestKey;
    const controller = new AbortController();
    loadMoreRequest.current?.abort();
    loadMoreRequest.current = controller;
    setLoadingMoreFor(requestScope);
    try {
      const nextPage = await getIngestionProposals(filters, controller.signal, cursor);
      if (controller.signal.aborted) return;
      setState((current) => {
        const currentPage = current.kind === "ready" ? current.page : current.kind === "error" ? current.previous : undefined;
        if (!currentPage || currentPage.nextCursor !== cursor) return current;
        const existingIds = new Set(currentPage.items.map((item) => item.id));
        const addedItems = nextPage.items.filter((item) => !existingIds.has(item.id));
        return { kind: "ready", page: { ...nextPage, page: currentPage.page + 1, items: [...currentPage.items, ...addedItems] } };
      });
    } catch (error) {
      if (controller.signal.aborted) return;
      const problem = problemFrom(error);
      setState((current) => {
        const previous = current.kind === "ready" ? current.page : current.kind === "loading" ? current.previous : current.previous;
        return previous ? { kind: "error", error: problem, previous } : { kind: "error", error: problem };
      });
    } finally {
      if (loadMoreRequest.current === controller) loadMoreRequest.current = null;
      setLoadingMoreFor((current) => current === requestScope ? null : current);
    }
  };
  return <main id="main-content" tabIndex={-1} className="workspace-page ingestion-queue-page"><header className="page-header"><div><p className="eyebrow">Kennisintake</p><h1>Intakewachtrij</h1><p>Beoordeel voorstellen en hun brongegevens voordat kennis wordt gepubliceerd.</p></div></header><ManualDocumentIntake onSubmitted={recover} /><IngestionQueueFilters value={filters} onChange={updateFilters} />{state.kind === "loading" && !page && <LoadingState />}{error && <div className="ingestion-queue-error"><ErrorState error={error} />{recovery?.action === "return" ? <Link className="button secondary" to="/knowledge">Terug naar kennisbank</Link> : <button type="button" className="button secondary" onClick={recover}>{recovery?.action === "refresh" ? "Voorstel vernieuwen" : "Opnieuw proberen"}</button>}{error.correlationId && <p className="ingestion-correlation">Referentie: {error.correlationId}</p>}</div>}{page && page.items.length > 0 && <IngestionQueueTable page={page} onRefresh={recover} onLoadMore={() => { void loadMore(); }} loadingMore={loadingMore} />}{page && page.items.length === 0 && !error && <EmptyState message="Geen voorstellen in de wachtrij." />}</main>;
}
