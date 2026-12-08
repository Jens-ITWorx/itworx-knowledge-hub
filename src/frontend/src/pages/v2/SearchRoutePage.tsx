import { useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { useUnifiedSearch } from "../../api/domainQueries";
import { safeSearchHref, searchKindLabels, type UnifiedSearchKind } from "../../api/unifiedSearchTypes";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { HighlightedSnippet } from "../../components/HighlightedSnippet";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

const kinds = Object.keys(searchKindLabels) as UnifiedSearchKind[];

export default function SearchRoutePage() {
  useDocumentTitle("Zoeken");
  const [params, setParams] = useSearchParams();
  const queryText = params.get("q") ?? "";
  const tag = params.get("tag") ?? "";
  const rawKind = params.get("kind") ?? "all";
  const kind: UnifiedSearchKind | "all" = kinds.includes(rawKind as UnifiedSearchKind) ? rawKind as UnifiedSearchKind : "all";
  const [debouncedQuery, setDebouncedQuery] = useState(queryText);
  const [debouncedTag, setDebouncedTag] = useState(tag);
  useEffect(() => {
    const timeout = window.setTimeout(() => { setDebouncedQuery(queryText); setDebouncedTag(tag); }, 200);
    return () => window.clearTimeout(timeout);
  }, [queryText, tag]);
  const search = useUnifiedSearch(debouncedQuery, kind, 20, debouncedTag);
  const items = useMemo(() => search.data?.pages.flatMap(page => page.items) ?? [], [search.data]);
  const counts = search.data?.pages[0]?.counts;
  const hasSearch = !!(queryText.trim() || tag.trim());
  const loading = hasSearch && (queryText !== debouncedQuery || tag !== debouncedTag || (!search.data && search.isPending));
  function update(key: "q" | "kind" | "tag", value: string) {
    const next = new URLSearchParams(params);
    if (value && (key !== "kind" || value !== "all")) next.set(key, value);
    else next.delete(key);
    void setParams(next, { replace: true });
  }
  return <main id="main-content" tabIndex={-1} className="workspace-page unified-search-page">
    <h1>Zoeken</h1>
    <p>Doorzoek kennis, projecten, services, runbooks en besluiten binnen je werkruimte.</p>
    <form className="unified-search-controls" onSubmit={event => { event.preventDefault(); setDebouncedQuery(queryText); setDebouncedTag(tag); }}>
      <label htmlFor="unified-query">Zoekterm</label>
      <input id="unified-query" type="search" autoComplete="off" value={queryText} onChange={event => update("q", event.target.value)} />
      <label htmlFor="unified-kind">Onderdeel</label>
      <select id="unified-kind" value={kind} onChange={event => update("kind", event.target.value)}>
        <option value="all">Alle onderdelen</option>
        {kinds.map(value => <option key={value} value={value}>{searchKindLabels[value]}</option>)}
      </select>
      <label htmlFor="unified-tag">Label</label>
      <input id="unified-tag" value={tag} aria-describedby="unified-tag-help" onChange={event => update("tag", event.target.value)} />
      <p id="unified-tag-help">Labels filteren kennis, runbooks en besluiten.</p>
      <button type="submit" className="button primary">Zoekopdracht uitvoeren</button>
    </form>
    {!hasSearch && <p role="status">Typ een zoekterm of label om resultaten te zien.</p>}
    {loading && <LoadingState label="Zoeken…" />}
    {!loading && hasSearch && search.isError && !search.data && <ErrorState title="Zoeken is tijdelijk niet beschikbaar." onRetry={() => { void search.refetch(); }} />}
    {!loading && hasSearch && search.data && <section aria-label="Zoekresultaten">
      <CachedDataNotice failed={search.isError && !search.isFetchNextPageError} onRetry={() => { void search.refetch(); }} />
      <p role="status">{counts?.total ?? 0} resultaten in toegankelijke onderdelen</p>
      <div className="unified-search-counts" aria-label="Resultaten per onderdeel">
        {kinds.map(value => <span key={value}>{searchKindLabels[value]}: {counts?.[value] ?? 0}</span>)}
      </div>
      {items.length === 0 ? <p>Geen resultaten voor deze zoekterm.</p> : <div className="unified-search-results">
        {kinds.map(value => {
          const group = items.filter(item => item.kind === value);
          return group.length > 0 ? <section key={value} aria-labelledby={`search-${value}`}>
            <h2 id={`search-${value}`}>{searchKindLabels[value]}</h2>
            <ul>{group.map(item => <li key={`${item.kind}:${item.id}`}>
              <Link to={safeSearchHref(item.href)}>
                {item.path && (item.path.length > 0 || item.pathTruncated) && (
                  <span className="search-result-path">
                    <span className="sr-only">Locatie: </span>
                    {[...(item.pathTruncated ? ["…"] : []), ...item.path].join(" / ")}
                  </span>
                )}
                <strong>{item.title}</strong>
                {item.summary && <span>{item.summary}</span>}
                {item.snippet && item.snippet !== item.summary && <HighlightedSnippet className="search-result-snippet" snippet={item.snippet} />}
              </Link>
            </li>)}</ul>
          </section> : null;
        })}
      </div>}
      {search.isFetchNextPageError && <p role="alert">Meer resultaten laden is mislukt. Reeds geladen resultaten blijven zichtbaar.</p>}
      {search.hasNextPage && <button type="button" className="secondary-action" disabled={search.isFetchingNextPage} onClick={() => { void search.fetchNextPage(); }}>{search.isFetchingNextPage ? "Meer laden…" : search.isFetchNextPageError ? "Opnieuw proberen" : "Meer laden"}</button>}
    </section>}
  </main>;
}
