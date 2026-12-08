import { ChevronRight, Search } from "lucide-react";
import { useEffect, useId, useState } from "react";
import { apiGet } from "../api/client";
import type { PageChildrenResponse, SearchResponse } from "../api/knowledgeTypes";
import { documentTypeLabels } from "../api/knowledgeTypes";

export type MoveTarget = { id: string | null; title: string };

type Crumb = { id: string | null; title: string };
type Option = { id: string; title: string; documentType: string; hasChildren: boolean };
type LevelState =
  | { kind: "loading" }
  | { kind: "error" }
  | { kind: "ready"; items: Option[]; nextCursor: string | null; loadingMore: boolean; loadMoreError: boolean };

const RootTarget: MoveTarget = { id: null, title: "Kennisbankroot" };

const childrenUrl = (parentId: string | null, cursor: string | null) => {
  const base = parentId === null ? "/api/v1/pages/roots?limit=50" : `/api/v1/pages/${parentId}/children?limit=50`;
  return cursor ? `${base}&cursor=${encodeURIComponent(cursor)}` : base;
};

/**
 * Chooses a new parent for a page anywhere in the hierarchy (M10 L05). Browse one
 * level at a time — with paging, so a destination beyond the first results stays
 * reachable — or search by title. Every choice is a native radio button, so the
 * picker works with keyboard, screen reader and touch alike. The page itself is never
 * offered; the server still rejects cycles and foreign workspaces.
 */
export function MoveTargetPicker({
  pageId,
  initialTarget,
  onChange,
}: {
  pageId: string;
  initialTarget: MoveTarget;
  onChange: (target: MoveTarget) => void;
}) {
  const groupName = useId();
  const searchId = useId();
  const [selected, setSelected] = useState<MoveTarget>(initialTarget);
  const [trail, setTrail] = useState<Crumb[]>([RootTarget]);
  const [level, setLevel] = useState<LevelState>({ kind: "loading" });
  const [levelAttempt, setLevelAttempt] = useState(0);
  const [query, setQuery] = useState("");
  const [search, setSearch] = useState<{ query: string; state: "loading" | "error" | "ready"; items: Option[] } | null>(null);
  const current = trail[trail.length - 1] ?? RootTarget;

  useEffect(() => {
    let cancelled = false;
    apiGet<PageChildrenResponse>(childrenUrl(current.id, null))
      .then((response) => {
        if (cancelled) return;
        setLevel({
          kind: "ready",
          items: response.items.filter((item) => item.id !== pageId).map((item) => ({ id: item.id, title: item.title, documentType: item.documentType, hasChildren: item.hasChildren })),
          nextCursor: response.nextCursor,
          loadingMore: false,
          loadMoreError: false,
        });
      })
      .catch(() => { if (!cancelled) setLevel({ kind: "error" }); });
    return () => { cancelled = true; };
  }, [current.id, pageId, levelAttempt]);

  useEffect(() => {
    const trimmed = query.trim();
    if (trimmed.length < 2) return;
    let cancelled = false;
    const timer = window.setTimeout(() => {
      apiGet<SearchResponse>(`/api/v1/search?${new URLSearchParams({ q: trimmed, limit: "20" })}`)
        .then((response) => {
          if (cancelled) return;
          setSearch({
            query: trimmed,
            state: "ready",
            items: response.items.filter((item) => item.id !== pageId).map((item) => ({ id: item.id, title: item.title, documentType: item.documentType, hasChildren: false })),
          });
        })
        .catch(() => { if (!cancelled) setSearch({ query: trimmed, state: "error", items: [] }); });
    }, 250);
    return () => { cancelled = true; window.clearTimeout(timer); };
  }, [query, pageId]);

  function choose(target: MoveTarget) {
    setSelected(target);
    onChange(target);
  }

  function open(crumb: Crumb) {
    setLevel({ kind: "loading" });
    setTrail((value) => [...value, crumb]);
  }

  function goTo(index: number) {
    setLevel({ kind: "loading" });
    setTrail((value) => value.slice(0, index + 1));
  }

  async function loadMore() {
    if (level.kind !== "ready" || !level.nextCursor || level.loadingMore) return;
    const parentId = current.id;
    setLevel({ ...level, loadingMore: true, loadMoreError: false });
    try {
      const response = await apiGet<PageChildrenResponse>(childrenUrl(parentId, level.nextCursor));
      setLevel((state) => state.kind !== "ready" ? state : {
        ...state,
        loadingMore: false,
        items: [...state.items, ...response.items.filter((item) => item.id !== pageId).map((item) => ({ id: item.id, title: item.title, documentType: item.documentType, hasChildren: item.hasChildren }))],
        nextCursor: response.nextCursor,
      });
    } catch {
      setLevel((state) => state.kind !== "ready" ? state : { ...state, loadingMore: false, loadMoreError: true });
    }
  }

  const trimmedQuery = query.trim();
  const searching = trimmedQuery.length >= 2;
  const searchState = searching && search?.query === trimmedQuery ? search : null;

  const radio = (target: MoveTarget, detail?: string) => (
    <label className="move-target-option">
      <input
        type="radio"
        name={groupName}
        value={target.id ?? ""}
        checked={selected.id === target.id}
        onChange={() => choose(target)}
      />
      <span>{target.title}</span>
      {detail && <small>{detail}</small>}
    </label>
  );

  return (
    <div className="move-target-picker">
      <p className="move-target-selected" aria-live="polite">
        Gekozen bestemming: <strong>{selected.title}</strong>
      </p>
      <label htmlFor={searchId} className="move-target-search">
        <Search aria-hidden="true" size={15} />
        Zoek een bestemming
      </label>
      <input
        id={searchId}
        type="search"
        value={query}
        onChange={(event) => setQuery(event.target.value)}
        placeholder="Minstens 2 tekens"
        autoComplete="off"
      />
      <fieldset className="move-target-list">
        <legend>{searching ? `Zoekresultaten voor “${trimmedQuery}”` : "Bestemmingen"}</legend>
        {searching ? (
          !searchState || searchState.state === "loading" ? (
            <p role="status">Zoeken…</p>
          ) : searchState.state === "error" ? (
            <p role="alert">Zoeken is mislukt. Pas de zoekterm aan om het opnieuw te proberen.</p>
          ) : searchState.items.length === 0 ? (
            <p>Geen pagina’s gevonden.</p>
          ) : (
            <ul>
              {searchState.items.map((item) => (
                <li key={item.id}>{radio({ id: item.id, title: item.title }, documentTypeLabels[item.documentType] ?? item.documentType)}</li>
              ))}
            </ul>
          )
        ) : (
          <>
            <nav aria-label="Locatie in de kiezer" className="move-target-trail">
              <ol>
                {trail.map((crumb, index) => (
                  <li key={crumb.id ?? "root"}>
                    {index === trail.length - 1 ? (
                      <span aria-current="location">{crumb.title}</span>
                    ) : (
                      <button type="button" className="link-button" onClick={() => goTo(index)}>{crumb.title}</button>
                    )}
                  </li>
                ))}
              </ol>
            </nav>
            <ul>
              <li>{radio({ id: current.id, title: current.title }, current.id === null ? "Hoogste niveau" : "Deze pagina als ouder")}</li>
              {level.kind === "loading" && <li><p role="status">Laden…</p></li>}
              {level.kind === "error" && (
                <li>
                  <p role="alert">
                    Bestemmingen konden niet worden geladen.{" "}
                    <button type="button" className="secondary-action" onClick={() => { setLevel({ kind: "loading" }); setLevelAttempt((value) => value + 1); }}>Opnieuw proberen</button>
                  </p>
                </li>
              )}
              {level.kind === "ready" && level.items.map((item) => (
                <li key={item.id} className="move-target-row">
                  {radio({ id: item.id, title: item.title }, documentTypeLabels[item.documentType] ?? item.documentType)}
                  {item.hasChildren && (
                    <button type="button" className="icon-button" aria-label={`Subpagina’s van ${item.title} tonen`} onClick={() => open({ id: item.id, title: item.title })}>
                      <ChevronRight aria-hidden="true" size={16} />
                    </button>
                  )}
                </li>
              ))}
            </ul>
            {level.kind === "ready" && level.loadMoreError && <p role="alert">Meer bestemmingen konden niet worden geladen.</p>}
            {level.kind === "ready" && level.nextCursor && (
              <button type="button" className="tree-load-more" disabled={level.loadingMore} onClick={() => { void loadMore(); }}>
                {level.loadingMore ? "Laden…" : level.loadMoreError ? "Opnieuw proberen" : "Meer bestemmingen"}
              </button>
            )}
          </>
        )}
      </fieldset>
    </div>
  );
}
