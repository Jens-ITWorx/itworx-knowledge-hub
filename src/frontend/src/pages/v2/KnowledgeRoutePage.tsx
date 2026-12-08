import { BookOpenText, Clock3, FilePlus2, PanelLeftOpen, Search, Star, X } from "lucide-react";
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useOutletContext, useParams } from "react-router";
import type { SessionResponse } from "../../api/types";
import { apiGet } from "../../api/client";
import type { SearchResponse } from "../../api/knowledgeTypes";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { useMobileViewport } from "../../hooks/useMobileViewport";
import { KnowledgeTree } from "../knowledge/KnowledgeTree";
import { PageViewPage } from "../knowledge/PageViewPage";
import { readRecentKnowledge, recordRecentKnowledge } from "../knowledge/recentKnowledge";

/**
 * Keeps the document tree mounted as a persistent sidebar for the whole /knowledge
 * area (both the index and any open page) instead of replacing it with the opened
 * page, matching the desktop "navigation tree, document area and optional context
 * panel" layout CLAUDE.md's UI section requires — previously opening any page
 * unmounted the tree entirely (the KnowledgeIndex-only <KnowledgeTree>), losing
 * expand/scroll state and making it hard to navigate to a sibling page without going
 * back to the Kennisbank index first. On mobile, the tree is off-canvas by default
 * (one primary pane at a time) and closes automatically after selecting a page,
 * mirroring the same pattern AppShell already uses for the primary app navigation.
 */
export default function KnowledgeRoutePage() {
  const { pageId } = useParams();
  const navigate = useNavigate();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  useDocumentTitle(pageId ? "Kennisdocument" : "Kennisbank");
  const canEdit = session.role !== "Reader";
  const isMobile = useMobileViewport();
  const [refreshToken, setRefreshToken] = useState(0);
  const [mobileTreeOpen, setMobileTreeOpen] = useState(false);
  const bumpRefresh = () => setRefreshToken((value) => value + 1);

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

  return (
    <div className="knowledge-shell">
      <button
        type="button"
        className="button secondary knowledge-tree-mobile-toggle mobile-only"
        aria-expanded={mobileTreeOpen}
        onClick={() => setMobileTreeOpen(true)}
      >
        <PanelLeftOpen aria-hidden="true" size={16} />
        Kennisboom
      </button>
      {mobileTreeOpen && (
        <button
          type="button"
          className="mobile-scrim"
          aria-label="Kennisboom sluiten"
          onClick={() => setMobileTreeOpen(false)}
        />
      )}
      <aside
        className={
          mobileTreeOpen
            ? "surface-panel knowledge-tree-panel mobile-open"
            : "surface-panel knowledge-tree-panel"
        }
        aria-label="Kennisboom navigatie"
        aria-hidden={isMobile && !mobileTreeOpen}
        inert={isMobile && !mobileTreeOpen}
        hidden={isMobile && !mobileTreeOpen}
      >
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
      </aside>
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
            onLoaded={(page) => recordRecentKnowledge(session.userId ?? "anonymous", page)}
          />
        ) : (
          <KnowledgeStart session={session} navigate={navigate} />
        )}
      </div>
    </div>
  );
}

function KnowledgeStart({
  session,
  navigate,
}: {
  session: SessionResponse;
  navigate: ReturnType<typeof useNavigate>;
}) {
  const userId = session.userId ?? "anonymous";
  const [favoritesState, setFavoritesState] = useState<
    | { kind: "loading"; userId: string }
    | { kind: "error"; userId: string }
    | { kind: "ready"; userId: string; items: SearchResponse["items"] }
  >({ kind: "loading", userId });
  const [favoritesRequest, setFavoritesRequest] = useState(0);
  const currentFavoritesState = favoritesState.userId === userId
    ? favoritesState
    : { kind: "loading" as const, userId };
  const recents = useMemo(() => readRecentKnowledge(userId), [userId]);
  useEffect(() => {
    let cancelled = false;
    apiGet<SearchResponse>("/api/v1/search?q=&tag=favorite&limit=8")
      .then((response) => {
        if (!cancelled) setFavoritesState({ kind: "ready", userId, items: response.items });
      })
      .catch(() => {
        if (!cancelled) setFavoritesState({ kind: "error", userId });
      });
    return () => { cancelled = true; };
  }, [favoritesRequest, userId]);
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page knowledge-index">
      <PageHeader
        eyebrow="Technische kennis"
        title="Kennisbank"
        description="Vrije documentatie met een rustige leeservaring, traceerbare revisies en sterke relaties."
        actions={
          <>
            <button
              className="button secondary"
              type="button"
              onClick={() => {
                void navigate("/search");
              }}
            >
              <Search size={16} />
              Zoeken
            </button>
            <button
              className="button primary"
              type="button"
              onClick={() => {
                void navigate("/knowledge/new");
              }}
            >
              <FilePlus2 size={16} />
              Nieuwe pagina
            </button>
          </>
        }
      />
      <section className="knowledge-start">
        <article className="knowledge-feature">
          <div className="feature-icon">
            <BookOpenText size={24} />
          </div>
          <h2>Documentatie die prettig leest</h2>
          <p>
            Open een pagina in de boom of maak een nieuwe technische notitie,
            ADR, referentie of checklist.
          </p>
        </article>
        <div className="two-column-grid">
          <article className="surface-panel">
            <Star size={18} />
            <h3>Favorieten</h3>
            <p>Belangrijke pagina’s voor dagelijkse toegang.</p>
            {currentFavoritesState.kind === "loading" ? (
              <span className="empty-inline" role="status">Favorieten worden geladen…</span>
            ) : currentFavoritesState.kind === "error" ? (
              <div className="inline-recovery" role="alert">
                <span>Favorieten konden niet worden geladen.</span>
                <button
                  type="button"
                  className="secondary-action"
                  onClick={() => {
                    setFavoritesState({ kind: "loading", userId });
                    setFavoritesRequest((current) => current + 1);
                  }}
                >
                  Opnieuw proberen
                </button>
              </div>
            ) : currentFavoritesState.items.length === 0 ? (
              <span className="empty-inline">Nog geen favorieten</span>
            ) : (
              <ul className="knowledge-shortlist">{currentFavoritesState.items.map((page) => <li key={page.id}><button type="button" onClick={() => { void navigate(`/knowledge/${page.id}/${page.slug}`); }}>{page.title}<small>{page.documentType}</small></button></li>)}</ul>
            )}
          </article>
          <article className="surface-panel">
            <Clock3 size={18} />
            <h3>Recent</h3>
            <p>Je laatst geopende kennis komt hier terug.</p>
            {recents.length === 0 ? <span className="empty-inline">Nog geen recente pagina’s</span> : <ul className="knowledge-shortlist">{recents.map((page) => <li key={page.id}><button type="button" onClick={() => { void navigate(`/knowledge/${page.id}/${page.slug}`); }}>{page.title}<small>{page.documentType}</small></button></li>)}</ul>}
          </article>
        </div>
      </section>
    </main>
  );
}
