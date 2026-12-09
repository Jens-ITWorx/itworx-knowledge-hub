import { useQueryClient } from "@tanstack/react-query";
import { ArrowRight, BookOpenText, ClipboardCheck, Clock3, FilePlus2, History, PanelLeftOpen, Search, Star, Tags, X } from "lucide-react";
import { useEffect, useId, useMemo, useRef, useState, type CSSProperties } from "react";
import { Link, useNavigate, useOutletContext, useParams } from "react-router";
import type { SessionResponse } from "../../api/types";
import { documentTypeLabels } from "../../api/knowledgeTypes";
import {
  takeOverPersonalNavigation,
  useFavorites,
  useLegacySharedFavorites,
  useRecentPages,
  useRecordPageVisit,
  type PersonalPageItem,
  type TakeoverResult,
} from "../../api/personalNavigation";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { useMobileViewport } from "../../hooks/useMobileViewport";
import { FavoriteControlsContext, useFavoriteControlsValue } from "../knowledge/favoriteControls";
import { KnowledgeTree } from "../knowledge/KnowledgeTree";
import { KnowledgeTreeResizer } from "../knowledge/KnowledgeTreeResizer";
import { useKnowledgeTreeWidth } from "../knowledge/useKnowledgeTreeWidth";
import { PageViewPage } from "../knowledge/PageViewPage";
import {
  isPersonalNavigationTakeoverSettled,
  readRecentKnowledge,
  settlePersonalNavigationTakeover,
} from "../knowledge/recentKnowledge";

/**
 * Keeps the document tree mounted as a persistent sidebar for the whole /knowledge
 * area (both the index and any open page) instead of replacing it with the opened
 * page, matching the desktop "navigation tree, document area and optional context
 * panel" layout. Previously opening any page
 * unmounted the tree entirely (the KnowledgeIndex-only <KnowledgeTree>), losing
 * expand/scroll state and making it hard to navigate to a sibling page without going
 * back to the Kennisbank index first. On mobile, the tree is off-canvas by default
 * (one primary pane at a time) and closes automatically after selecting a page,
 * mirroring the same pattern AppShell already uses for the primary app navigation.
 *
 * Personal favourites and recent visits are server-side per user (ADR-038). This
 * route provides the favourite controls to the page view and the tree, and records a
 * visit only after a page has loaded successfully.
 */
export default function KnowledgeRoutePage() {
  const { pageId } = useParams();
  const navigate = useNavigate();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  useDocumentTitle(pageId ? "Kennisdocument" : "Kennisbank");
  const canEdit = session.role === "Editor" || session.role === "Administrator";
  const [refreshToken, setRefreshToken] = useState(0);
  const [mobileTreeOpen, setMobileTreeOpen] = useState(false);
  const isMobile = useMobileViewport(() => setMobileTreeOpen(false));
  const drawer = useRef<HTMLDialogElement>(null);
  const drawerId = useId();
  useEffect(() => {
    const dialog = drawer.current;
    if (!dialog) return;
    if (mobileTreeOpen && !dialog.open) dialog.showModal();
    if (!mobileTreeOpen && dialog.open) dialog.close();
  }, [mobileTreeOpen, isMobile]);
  const bumpRefresh = () => setRefreshToken((value) => value + 1);
  const favoriteControls = useFavoriteControlsValue();
  const recordVisit = useRecordPageVisit();
  // Root-to-page IDs of the page that actually loaded, so the tree can reveal it.
  const [loadedPath, setLoadedPath] = useState<{ pageId: string; path: string[] } | null>(null);
  const [treeWidth, setTreeWidth] = useKnowledgeTreeWidth();
  const treePanelId = useId();

  // Closing the off-canvas tree on every route change (not only on an explicit
  // selection) covers every way a page can change out from under it — creating a
  // page, opening a favorite/recent link, browser back/forward — without needing a
  // separate handler at each call site. Adjusting state during render (React's
  // documented pattern for "reset state when a prop changes") rather than in a
  // useEffect, which would run one paint too late and briefly flash the tree open.
  const [lastPageId, setLastPageId] = useState(pageId);
  if (pageId !== lastPageId) {
    setLastPageId(pageId);
    setMobileTreeOpen(false);
  }

  const tree = (
    <div id={treePanelId} className="knowledge-tree-scroll">
      <div className="section-heading knowledge-tree-panel-heading">
        <div>
          <p className="eyebrow">Documentstructuur</p>
          <h2>Alle kennis</h2>
        </div>
        <button
          type="button"
          className="icon-button mobile-only"
          aria-label="Kennisboom sluiten"
          onClick={() => setMobileTreeOpen(false)}
        >
          <X aria-hidden="true" size={18} />
        </button>
      </div>
      <KnowledgeTree
        selectedPageId={pageId ?? null}
        selectedPath={loadedPath?.pageId === pageId ? loadedPath?.path : undefined}
        refreshToken={refreshToken}
        canEdit={canEdit}
        onSelect={(id) => {
          setMobileTreeOpen(false);
          void navigate(`/knowledge/${id}`);
        }}
        onCreateChild={(id) => {
          setMobileTreeOpen(false);
          void navigate(`/knowledge/new?parent=${id}`);
        }}
        onEdit={(id) => {
          setMobileTreeOpen(false);
          void navigate(`/knowledge/${id}/edit`);
        }}
        onChanged={bumpRefresh}
      />
    </div>
  );

  return (
    <FavoriteControlsContext.Provider value={favoriteControls}>
      <div className="knowledge-shell" style={{ "--knowledge-tree-width": `${treeWidth}px` } as CSSProperties}>
        <button
          type="button"
          className="button secondary knowledge-tree-mobile-toggle mobile-only"
          aria-expanded={mobileTreeOpen}
          aria-haspopup="dialog"
          aria-controls={isMobile ? drawerId : undefined}
          onClick={() => setMobileTreeOpen(true)}
        >
          <PanelLeftOpen aria-hidden="true" size={16} />
          Kennisboom
        </button>
        {isMobile ? (
          <dialog id={drawerId} ref={drawer} className="surface-panel knowledge-tree-panel knowledge-tree-drawer"
            aria-label="Kennisboom navigatie" onClose={() => setMobileTreeOpen(false)}
            onClick={(event) => {
              if (event.target !== event.currentTarget) return;
              const bounds = event.currentTarget.getBoundingClientRect();
              if (event.clientX < bounds.left || event.clientX > bounds.right || event.clientY < bounds.top || event.clientY > bounds.bottom) {
                setMobileTreeOpen(false);
              }
            }}>
            {tree}
          </dialog>
        ) : (
          <aside className="surface-panel knowledge-tree-panel" aria-label="Kennisboom navigatie">
            {tree}
            <KnowledgeTreeResizer width={treeWidth} onChange={setTreeWidth} controls={treePanelId} />
          </aside>
        )}
        <div className="knowledge-content">
          {pageId ? (
            <PageViewPage
              key={pageId}
              pageId={pageId}
              canEdit={canEdit}
              onEdit={(id) => {
                void navigate(`/knowledge/${id}/edit`);
              }}
              onNavigate={(id) => {
                void navigate(`/knowledge/${id}`);
              }}
              onCreateChild={(parent) => {
                void navigate(`/knowledge/new?parent=${parent}`);
              }}
              onChanged={bumpRefresh}
              onLoaded={(page) => {
                setLoadedPath({ pageId: page.id, path: page.breadcrumb.map((entry) => entry.id) });
                return recordVisit(page.id);
              }}
            />
          ) : (
            <KnowledgeStart userId={session.userId ?? "anonymous"} canEdit={canEdit} navigate={navigate} />
          )}
        </div>
      </div>
    </FavoriteControlsContext.Provider>
  );
}

function KnowledgeStart({
  userId,
  canEdit,
  navigate,
}: {
  userId: string;
  canEdit: boolean;
  navigate: ReturnType<typeof useNavigate>;
}) {
  const favorites = useFavorites();
  const recents = useRecentPages(8);
  const [query, setQuery] = useState("");
  const openPage = (page: PersonalPageItem) => {
    void navigate(`/knowledge/${page.pageId}/${page.slug}`);
  };
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page knowledge-index">
      <header className="knowledge-library-header">
        <div className="knowledge-library-title">
          <span className="library-icon"><BookOpenText aria-hidden="true" size={26} /></span>
          <h1>Kennisbank</h1>
          {canEdit && (
            <Link to="/knowledge/new" className="button primary">
              <FilePlus2 aria-hidden="true" size={16} />Nieuwe pagina
            </Link>
          )}
        </div>
        <form
          className="knowledge-library-search"
          role="search"
          aria-label="Kennisbank"
          onSubmit={(event) => {
            event.preventDefault();
            const params = new URLSearchParams({ kind: "knowledge" });
            if (query.trim()) params.set("q", query.trim());
            void navigate(`/search?${params}`);
          }}
        >
          <label htmlFor="knowledge-start-query">Zoeken in de kennisbank</label>
          <div className="library-query-row">
            <Search aria-hidden="true" size={19} />
            <input id="knowledge-start-query" type="search" value={query}
              placeholder="Titel of inhoud" onChange={(event) => setQuery(event.target.value)} />
            <button className="button secondary" type="submit">Zoeken<ArrowRight aria-hidden="true" size={15} /></button>
          </div>
        </form>
        <nav className="library-utilities" aria-label="Kennisbankoverzichten">
          <Link to="/knowledge/labels"><Tags aria-hidden="true" size={16} />Labels</Link>
          <Link to="/knowledge/review"><ClipboardCheck aria-hidden="true" size={16} />Herziening</Link>
        </nav>
      </header>
      <section className="knowledge-start">
        <PersonalNavigationTakeover userId={userId} />
        <div className="library-shelves">
          <article className="surface-panel library-shelf">
            <h2><Star size={18} aria-hidden="true" />Favorieten</h2>
            <PersonalList
              state={favorites}
              items={favorites.data?.items}
              noun="Favorieten"
              empty="Nog geen favorieten. Gebruik ‘Aan favorieten toevoegen’ op een pagina."
              onOpen={openPage}
            />
          </article>
          <article className="surface-panel library-shelf">
            <h2><Clock3 size={18} aria-hidden="true" />Recent</h2>
            <PersonalList
              state={recents}
              items={recents.data?.items}
              noun="Recente pagina’s"
              empty="Nog geen recente pagina’s"
              onOpen={openPage}
            />
          </article>
        </div>
      </section>
    </main>
  );
}

type ListQueryState = { isPending: boolean; isError: boolean; isFetching: boolean; refetch: () => unknown };

function PersonalList({
  state,
  items,
  noun,
  empty,
  onOpen,
}: {
  state: ListQueryState;
  items: PersonalPageItem[] | undefined;
  noun: string;
  empty: string;
  onOpen: (page: PersonalPageItem) => void;
}) {
  if (state.isPending) {
    return <span className="empty-inline" role="status">{noun} worden geladen…</span>;
  }
  if (state.isError || !items) {
    return (
      <div className="inline-recovery" role="alert">
        <span>{noun} konden niet worden geladen.</span>
        <button
          type="button"
          className="secondary-action"
          disabled={state.isFetching}
          onClick={() => {
            void state.refetch();
          }}
        >
          Opnieuw proberen
        </button>
      </div>
    );
  }
  if (items.length === 0) {
    return <span className="empty-inline">{empty}</span>;
  }
  return (
    <ul className="knowledge-shortlist">
      {items.map((page) => (
        <li key={page.pageId}>
          <button type="button" onClick={() => onOpen(page)}>
            {page.title}
            <small>{documentTypeLabels[page.documentType] ?? page.documentType}</small>
          </button>
        </li>
      ))}
    </ul>
  );
}

type TakeoverState =
  | { kind: "idle" }
  | { kind: "running" }
  | { kind: "done"; result: TakeoverResult }
  | { kind: "error"; message: string };

function plural(count: number, one: string, many: string) {
  return `${count} ${count === 1 ? one : many}`;
}

/** Explicit and repeatable takeover of the old shared `favorite` tag and this
 * browser's old recent list into the user's own server-side lists (ADR-038). Nothing
 * is deleted; the offer is hidden once completed or dismissed. */
function PersonalNavigationTakeover({ userId }: { userId: string }) {
  const client = useQueryClient();
  const [settled, setSettled] = useState(() => isPersonalNavigationTakeoverSettled(userId));
  const browserRecents = useMemo(() => readRecentKnowledge(userId), [userId]);
  const favorites = useFavorites();
  const legacy = useLegacySharedFavorites(!settled);
  const [state, setState] = useState<TakeoverState>({ kind: "idle" });

  if (state.kind === "done") {
    const { favoritesAdded, visitsAdded, unavailable } = state.result;
    return (
      <div className="surface-panel takeover-panel" role="status">
        <p>
          {plural(favoritesAdded, "favoriet", "favorieten")} en{" "}
          {plural(visitsAdded, "recente pagina", "recente pagina’s")} overgenomen.
          {unavailable > 0 && ` ${plural(unavailable, "pagina was", "pagina’s waren")} niet meer beschikbaar.`}
        </p>
      </div>
    );
  }
  if (settled || !favorites.data || !legacy.data) return null;

  const personalIds = new Set(favorites.data.items.map((item) => item.pageId));
  const pendingFavorites = legacy.data.filter((page) => !personalIds.has(page.id));
  if (pendingFavorites.length === 0 && browserRecents.length === 0) return null;

  async function takeOver() {
    setState({ kind: "running" });
    try {
      const result = await takeOverPersonalNavigation(
        client,
        pendingFavorites.map((page) => page.id),
        browserRecents.map((page) => page.id),
      );
      settlePersonalNavigationTakeover(userId);
      setSettled(true);
      setState({ kind: "done", result });
    } catch (caught) {
      setState({ kind: "error", message: caught instanceof Error ? caught.message : "Overnemen is mislukt." });
    }
  }

  const running = state.kind === "running";
  return (
    <section className="surface-panel takeover-panel" aria-labelledby="takeover-title">
      <History size={18} aria-hidden="true" />
      <h3 id="takeover-title">Eerdere favorieten en recente pagina’s overnemen</h3>
      <p>
        Favorieten en recente pagina’s zijn nu persoonlijk en worden op de server bewaard.
        {pendingFavorites.length > 0 &&
          ` Vroegere gedeelde favorieten die nog niet in jouw lijst staan: ${pendingFavorites.length}.`}
        {browserRecents.length > 0 &&
          ` Recente pagina’s die alleen in deze browser bewaard zijn: ${browserRecents.length}.`}
        {" "}Overnemen verwijdert niets: labels en andere gegevens blijven ongewijzigd.
      </p>
      {state.kind === "error" && (
        <p className="form-error-summary" role="alert">
          {state.message}
        </p>
      )}
      <div className="takeover-actions">
        <button
          type="button"
          className="button primary"
          disabled={running}
          onClick={() => {
            void takeOver();
          }}
        >
          {running ? "Bezig met overnemen…" : "Overnemen in mijn lijsten"}
        </button>
        <button
          type="button"
          className="button secondary"
          disabled={running}
          onClick={() => {
            settlePersonalNavigationTakeover(userId);
            setSettled(true);
          }}
        >
          Niet overnemen
        </button>
      </div>
    </section>
  );
}
