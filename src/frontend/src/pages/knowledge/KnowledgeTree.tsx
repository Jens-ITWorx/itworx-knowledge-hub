import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import { Archive, ArrowDown, ArrowUp, ChevronDown, ChevronRight, Copy, FilePlus2, FolderInput, MoreHorizontal, Pencil, Star, Trash2 } from "lucide-react";
import { useCallback, useEffect, useId, useRef, useState } from "react";
import { apiGet, apiPost, apiPut, ifMatchHeader } from "../../api/client";
import type { PageChildrenResponse, PageDetail, PageSummary } from "../../api/knowledgeTypes";
import { useFavoriteControls } from "./favoriteControls";

type NodeState = {
  loaded: boolean;
  loading: boolean;
  loadingMore: boolean;
  expanded: boolean;
  items: PageSummary[];
  nextCursor: string | null;
  error: boolean;
  loadMoreError: boolean;
};

function emptyNodeState(): NodeState {
  return { loaded: false, loading: false, loadingMore: false, expanded: false, items: [], nextCursor: null, error: false, loadMoreError: false };
}

export type KnowledgeTreeProps = {
  selectedPageId: string | null;
  /** Page IDs from the root down to and including the selected page (the page's
   * breadcrumb). When given, the tree opens exactly the branches on this path —
   * loading further cursor pages where an ancestor is not among the first 100 — and
   * scrolls the selected row into view without moving keyboard focus. */
  selectedPath?: readonly string[] | undefined;
  onSelect: (pageId: string) => void;
  /** Bumped by the parent whenever a page is created/moved/trashed/restored, so the
   * affected branch reloads instead of showing stale children. */
  refreshToken: number;
  canEdit?: boolean;
  onCreateChild?: (pageId: string) => void;
  onEdit?: (pageId: string) => void;
  onChanged?: () => void;
};

/**
 * Lazily loaded navigation tree: only the root list and any explicitly expanded
 * branch's children are ever fetched — never the whole hierarchy — so it stays usable
 * at very large scale (docs/27-acceptance-matrix.md, M2-A07). Uses a nested
 * disclosure/list pattern rather than the full ARIA tree role, per
 * docs/21-accessibility.md ("acceptable and often simpler").
 */
/** Upper bound on cursor pages fetched per level while revealing a path (100 items
 * each), so a missing or inconsistent ancestor can never cause an unbounded loop. */
const MaxRevealPagesPerLevel = 20;

const levelUrl = (parentId: string | null, cursor: string | null) => {
  const base = parentId === null ? "/api/v1/pages/roots?limit=100" : `/api/v1/pages/${parentId}/children?limit=100`;
  return cursor ? `${base}&cursor=${encodeURIComponent(cursor)}` : base;
};

export function KnowledgeTree({ selectedPageId, selectedPath, onSelect, refreshToken, canEdit = false, onCreateChild, onEdit, onChanged }: KnowledgeTreeProps) {
  const [root, setRoot] = useState<NodeState>(emptyNodeState());
  const [branches, setBranches] = useState<Record<string, NodeState>>({});
  const [internalRefresh, setInternalRefresh] = useState(0);
  const [actionError, setActionError] = useState<string | null>(null);
  const labelId = useId();
  const generation = useRef(0);
  const branchesRef = useRef(branches);
  useEffect(() => { branchesRef.current = branches; }, [branches]);
  const rootRef = useRef(root);
  useEffect(() => { rootRef.current = root; }, [root]);
  const navRef = useRef<HTMLElement>(null);
  // Scroll exactly once per completed reveal, never on later manual expand/collapse.
  const pendingScroll = useRef<string | null>(null);
  const [revealCount, setRevealCount] = useState(0);
  const pathKey = selectedPath?.join("/") ?? "";

  useEffect(() => {
    let cancelled = false;
    const version = ++generation.current;

    // Refresh cached children as well as roots; reject responses from before a mutation.
    for (const pageId of Object.keys(branchesRef.current)) {
      void apiGet<PageChildrenResponse>(`/api/v1/pages/${pageId}/children?limit=100`)
        .then((response) => {
          if (cancelled || generation.current !== version) return;
          setBranches((prev) => ({ ...prev, [pageId]: {
            ...(prev[pageId] ?? emptyNodeState()), loaded: true, loading: false,
            loadingMore: false, items: response.items, nextCursor: response.nextCursor,
            error: false, loadMoreError: false
          } }));
        }).catch(() => {
          if (cancelled || generation.current !== version) return;
          setBranches((prev) => ({ ...prev, [pageId]: {
            ...(prev[pageId] ?? emptyNodeState()), loaded: false, loading: false,
            loadingMore: false, error: true
          } }));
        });
    }

    apiGet<PageChildrenResponse>("/api/v1/pages/roots?limit=100")
      .then((response) => {
        if (!cancelled) {
          setRoot({
            loaded: true,
            loading: false,
            loadingMore: false,
            expanded: true,
            items: response.items,
            nextCursor: response.nextCursor,
            error: false,
            loadMoreError: false
          });
        }
      })
      .catch(() => {
        if (!cancelled) {
          setRoot((state) => ({ ...state, loaded: true, loading: false, error: true }));
        }
      });

    return () => {
      cancelled = true;
      generation.current = version + 1;
    };
  }, [refreshToken, internalRefresh]);

  // Reveal the selected page: walk its path level by level, appending cursor pages
  // where needed and expanding only the ancestors. Runs when the selected path
  // changes (deep link, search result, back/forward), not after the user collapses a
  // branch, so manual navigation is preserved.
  useEffect(() => {
    const path = pathKey ? [...new Set(pathKey.split("/"))] : [];
    if (!root.loaded || root.error || path.length === 0) return;
    let cancelled = false;
    const version = generation.current;
    const stale = () => cancelled || generation.current !== version;

    async function reveal() {
      let parentId: string | null = null;
      let items = rootRef.current.items;
      let cursor = rootRef.current.nextCursor;
      for (const [index, targetId] of path.entries()) {
        for (let pages = 0; !items.some((item) => item.id === targetId) && cursor && pages < MaxRevealPagesPerLevel; pages += 1) {
          const response: PageChildrenResponse = await apiGet<PageChildrenResponse>(levelUrl(parentId, cursor));
          if (stale()) return;
          items = [...items, ...response.items];
          cursor = response.nextCursor;
          const levelItems = items;
          const levelCursor = cursor;
          if (parentId === null) {
            setRoot((state) => ({ ...state, items: levelItems, nextCursor: levelCursor }));
          } else {
            const branchId = parentId;
            setBranches((prev) => ({ ...prev, [branchId]: { ...(prev[branchId] ?? emptyNodeState()), items: levelItems, nextCursor: levelCursor } }));
          }
        }
        if (!items.some((item) => item.id === targetId)) return;
        if (index === path.length - 1) break;

        let branch = branchesRef.current[targetId];
        if (!branch?.loaded) {
          const response = await apiGet<PageChildrenResponse>(levelUrl(targetId, null));
          if (stale()) return;
          branch = { ...emptyNodeState(), loaded: true, expanded: true, items: response.items, nextCursor: response.nextCursor };
        } else {
          branch = { ...branch, expanded: true };
        }
        const expandedBranch = branch;
        branchesRef.current = { ...branchesRef.current, [targetId]: expandedBranch };
        setBranches((prev) => ({ ...prev, [targetId]: expandedBranch }));
        parentId = targetId;
        items = expandedBranch.items;
        cursor = expandedBranch.nextCursor;
      }
      if (!stale()) {
        pendingScroll.current = path[path.length - 1] ?? null;
        setRevealCount((count) => count + 1);
      }
    }

    reveal().catch(() => {
      // Revealing is a convenience; the tree itself stays usable when it fails.
    });
    return () => { cancelled = true; };
  }, [pathKey, root.loaded, root.error]);

  useEffect(() => {
    const pageId = pendingScroll.current;
    pendingScroll.current = null;
    if (!pageId || !/^[0-9a-f-]{36}$/i.test(pageId)) return;
    const row = navRef.current?.querySelector<HTMLElement>(`[data-tree-page-id="${pageId}"]`);
    if (row && typeof row.scrollIntoView === "function") row.scrollIntoView({ block: "nearest" });
  }, [revealCount]);

  function refreshed() {
    setInternalRefresh((value) => value + 1);
    onChanged?.();
  }

  async function movePage(sourcePageId: string, newParentPageId: string | null, afterSiblingId: string | null) {
    if (sourcePageId === newParentPageId) return;
    setActionError(null);
    try {
      const source = await apiGet<PageDetail>(`/api/v1/pages/${sourcePageId}`);
      await apiPost(`/api/v1/pages/${sourcePageId}/move`, { newParentPageId, afterSiblingId }, ifMatchHeader(source.eTag));
      refreshed();
    } catch (caught) {
      setActionError(caught instanceof Error ? caught.message : "Pagina verplaatsen is mislukt.");
    }
  }

  async function loadMoreRoot() {
    if (!root.nextCursor || root.loadingMore) {
      return;
    }
    const version = generation.current;
    setRoot((state) => ({ ...state, loadingMore: true, loadMoreError: false }));
    try {
      const response = await apiGet<PageChildrenResponse>(
        `/api/v1/pages/roots?limit=100&cursor=${encodeURIComponent(root.nextCursor)}`
      );
      if (generation.current !== version) return;
      setRoot((state) => ({
        ...state,
        loadingMore: false,
        items: [...state.items, ...response.items],
        nextCursor: response.nextCursor,
        loadMoreError: false
      }));
    } catch {
      if (generation.current !== version) return;
      setRoot((state) => ({ ...state, loadingMore: false, loadMoreError: true }));
    }
  }

  async function toggleBranch(pageId: string) {
    const current = branches[pageId] ?? emptyNodeState();
    const version = generation.current;

    if (!current.loaded) {
      setBranches((prev) => ({ ...prev, [pageId]: { ...current, loading: true, expanded: true } }));
      try {
        const response = await apiGet<PageChildrenResponse>(`/api/v1/pages/${pageId}/children?limit=100`);
        if (generation.current !== version) return;
        setBranches((prev) => ({
          ...prev,
          [pageId]: {
            loaded: true,
            loading: false,
            loadingMore: false,
            expanded: true,
            items: response.items,
            nextCursor: response.nextCursor,
            error: false,
            loadMoreError: false
          }
        }));
      } catch {
        if (generation.current !== version) return;
        setBranches((prev) => ({ ...prev, [pageId]: { ...current, loading: false, error: true } }));
      }
      return;
    }

    setBranches((prev) => ({ ...prev, [pageId]: { ...current, expanded: !current.expanded } }));
  }

  async function loadMoreBranch(pageId: string) {
    const current = branches[pageId];
    const version = generation.current;
    if (!current?.nextCursor || current.loadingMore) {
      return;
    }
    setBranches((prev) => ({ ...prev, [pageId]: { ...current, loadingMore: true, loadMoreError: false } }));
    try {
      const response = await apiGet<PageChildrenResponse>(
        `/api/v1/pages/${pageId}/children?limit=100&cursor=${encodeURIComponent(current.nextCursor)}`
      );
      if (generation.current !== version) return;
      setBranches((prev) => ({
        ...prev,
        [pageId]: {
          ...current,
          loadingMore: false,
          items: [...current.items, ...response.items],
          nextCursor: response.nextCursor,
          loadMoreError: false
        }
      }));
    } catch {
      if (generation.current !== version) return;
      setBranches((prev) => ({ ...prev, [pageId]: { ...current, loadingMore: false, loadMoreError: true } }));
    }
  }

  if (root.error) {
    return (
      <p role="alert" className="tree-error">
        Kennisboom kon niet worden geladen.
      </p>
    );
  }

  if (!root.loaded) {
    return <p role="status">Kennisboom wordt geladen…</p>;
  }

  return (
    <nav aria-labelledby={labelId} ref={navRef}>
      <h2 id={labelId} className="sr-only">
        Kennisboom
      </h2>
      <TreeLevel
        items={root.items}
        branches={branches}
        selectedPageId={selectedPageId}
        onSelect={onSelect}
        onToggle={(pageId) => { void toggleBranch(pageId); }}
        onLoadMore={(pageId) => { void loadMoreBranch(pageId); }}
        canEdit={canEdit}
        onCreateChild={onCreateChild}
        onEdit={onEdit}
        onChanged={refreshed}
        onError={setActionError}
        onMove={(source, parent, after) => { void movePage(source, parent, after); }}
      />
      {actionError && <p role="alert" className="tree-status tree-error">{actionError}</p>}
      {root.loadMoreError && <p role="alert" className="tree-status tree-error">Meer hoofdpagina's konden niet worden geladen. De huidige kennisboom blijft beschikbaar.</p>}
      {root.loadingMore && <p role="status" className="tree-status">Hoofdpagina's worden geladen…</p>}
      {root.nextCursor && (
        <button
          type="button"
          className="tree-load-more"
          aria-label={root.loadMoreError ? "Hoofdpagina's opnieuw laden" : "Meer hoofdpagina's laden"}
          onClick={() => { void loadMoreRoot(); }}
          disabled={root.loadingMore}
        >
          {root.loadingMore ? "Laden…" : root.loadMoreError ? "Opnieuw proberen" : "Meer hoofdpagina's"}
        </button>
      )}
    </nav>
  );
}

function TreeLevel({
  items,
  branches,
  selectedPageId,
  onSelect,
  onToggle,
  onLoadMore,
  canEdit,
  onCreateChild,
  onEdit,
  onChanged,
  onError,
  onMove,
}: {
  items: PageSummary[];
  branches: Record<string, NodeState>;
  selectedPageId: string | null;
  onSelect: (pageId: string) => void;
  onToggle: (pageId: string) => void;
  onLoadMore: (pageId: string) => void;
  canEdit: boolean;
  onCreateChild: ((pageId: string) => void) | undefined;
  onEdit: ((pageId: string) => void) | undefined;
  onChanged: () => void;
  onError: (message: string | null) => void;
  onMove: (sourcePageId: string, parentPageId: string | null, afterSiblingId: string | null) => void;
}) {
  if (items.length === 0) {
    return null;
  }

  return (
    <ul className="tree-level">
      {items.map((item, index) => {
        const branch = branches[item.id];
        const expanded = branch?.expanded ?? false;
        const isSelected = item.id === selectedPageId;

        return (
          <li key={item.id}>
            <div className="tree-row" data-tree-page-id={item.id} draggable={canEdit} onDragStart={(event) => { event.dataTransfer.effectAllowed = "move"; event.dataTransfer.setData("application/x-itworx-page", item.id); }} onDragOver={(event) => { if (canEdit) { event.preventDefault(); event.dataTransfer.dropEffect = "move"; } }} onDrop={(event) => { if (!canEdit) return; event.preventDefault(); const source = event.dataTransfer.getData("application/x-itworx-page"); if (source) onMove(source, item.parentPageId, item.id); }}>
              {item.hasChildren ? (
                <button
                  type="button"
                  className="tree-toggle"
                  aria-expanded={expanded}
                  aria-label={expanded ? `${item.title} inklappen` : `${item.title} uitklappen`}
                  onClick={() => { void onToggle(item.id); }}
                >
                  {expanded ? <ChevronDown aria-hidden="true" size={14} /> : <ChevronRight aria-hidden="true" size={14} />}
                </button>
              ) : (
                <span className="tree-toggle-spacer" aria-hidden="true" />
              )}
              <button
                type="button"
                className={isSelected ? "tree-item active" : "tree-item"}
                aria-current={isSelected ? "page" : undefined}
                onClick={() => onSelect(item.id)}
              >
                {item.title}
              </button>
              {canEdit && <TreeItemMenu item={item} onSelect={onSelect} onCreateChild={onCreateChild} onEdit={onEdit} onChanged={onChanged} onError={onError} onMove={onMove} moveUpAfterSiblingId={index > 1 ? items[index - 2]?.id ?? null : null} canMoveUp={index > 0} moveDownAfterSiblingId={items[index + 1]?.id ?? null} />}
            </div>

            {expanded && branch?.loading && (
              <p role="status" className="tree-status">
                Laden…
              </p>
            )}
            {expanded && branch?.error && (
              <p role="alert" className="tree-status tree-error">
                Kon subpagina's niet laden.
              </p>
            )}
            {expanded && branch?.loadMoreError && (
              <p role="alert" className="tree-status tree-error">
                Meer subpagina's van {item.title} konden niet worden geladen. De huidige subpagina's blijven beschikbaar.
              </p>
            )}
            {expanded && branch?.loadingMore && (
              <p role="status" className="tree-status">
                Subpagina's van {item.title} worden geladen…
              </p>
            )}
            {expanded && branch?.loaded && (
              <>
                <TreeLevel
                  items={branch.items}
                  branches={branches}
                  selectedPageId={selectedPageId}
                  onSelect={onSelect}
                  onToggle={onToggle}
                  onLoadMore={onLoadMore}
                  canEdit={canEdit}
                  onCreateChild={onCreateChild}
                  onEdit={onEdit}
                  onChanged={onChanged}
                  onError={onError}
                  onMove={onMove}
                />
                {branch.nextCursor && (
                  <button
                    type="button"
                    className="tree-load-more"
                    aria-label={branch.loadMoreError ? `Subpagina's van ${item.title} opnieuw laden` : `Meer subpagina's van ${item.title} laden`}
                    onClick={() => onLoadMore(item.id)}
                    disabled={branch.loadingMore}
                  >
                    {branch.loadingMore ? "Laden…" : branch.loadMoreError ? "Opnieuw proberen" : "Meer subpagina's"}
                  </button>
                )}
              </>
            )}
          </li>
        );
      })}
    </ul>
  );
}

function TreeItemMenu({ item, onSelect, onCreateChild, onEdit, onChanged, onError, onMove, moveUpAfterSiblingId, canMoveUp, moveDownAfterSiblingId }: { item: PageSummary; onSelect: (pageId: string) => void; onCreateChild: ((pageId: string) => void) | undefined; onEdit: ((pageId: string) => void) | undefined; onChanged: () => void; onError: (message: string | null) => void; onMove: (sourcePageId: string, parentPageId: string | null, afterSiblingId: string | null) => void; moveUpAfterSiblingId: string | null; canMoveUp: boolean; moveDownAfterSiblingId: string | null }) {
  const favorites = useFavoriteControls();
  const [menuContainer, setMenuContainer] = useState<HTMLDialogElement | null>(null);
  const attachTrigger = useCallback((button: HTMLButtonElement | null) => {
    setMenuContainer(button?.closest("dialog") ?? null);
  }, []);
  async function withPage(action: (page: PageDetail) => Promise<void>) {
    onError(null);
    try { await action(await apiGet<PageDetail>(`/api/v1/pages/${item.id}`)); onChanged(); }
    catch (caught) { onError(caught instanceof Error ? caught.message : "Pagina-actie is mislukt."); }
  }
  return <DropdownMenu.Root><DropdownMenu.Trigger ref={attachTrigger} className="tree-menu-trigger" aria-label={`Acties voor ${item.title}`}><MoreHorizontal aria-hidden="true" size={15} /></DropdownMenu.Trigger><DropdownMenu.Portal container={menuContainer}><DropdownMenu.Content className="dropdown-content" align="start" sideOffset={4}>
    <DropdownMenu.Item className="dropdown-item" onSelect={() => onCreateChild?.(item.id)}><FilePlus2 aria-hidden="true" size={14} />Subpagina</DropdownMenu.Item>
    <DropdownMenu.Item className="dropdown-item" onSelect={() => onEdit?.(item.id)}><Pencil aria-hidden="true" size={14} />Bewerken / hernoemen</DropdownMenu.Item>
    <DropdownMenu.Item className="dropdown-item" disabled={!canMoveUp} onSelect={() => onMove(item.id, item.parentPageId, moveUpAfterSiblingId)}><ArrowUp aria-hidden="true" size={14} />Eén positie omhoog</DropdownMenu.Item>
    <DropdownMenu.Item className="dropdown-item" disabled={!moveDownAfterSiblingId} onSelect={() => onMove(item.id, item.parentPageId, moveDownAfterSiblingId)}><ArrowDown aria-hidden="true" size={14} />Eén positie omlaag</DropdownMenu.Item>
    {item.parentPageId && <DropdownMenu.Item className="dropdown-item" onSelect={() => onMove(item.id, null, null)}><FolderInput aria-hidden="true" size={14} />Naar kennisbankroot</DropdownMenu.Item>}
    <DropdownMenu.Item className="dropdown-item" onSelect={() => { void withPage(async (page) => { const created = await apiPost<PageDetail>("/api/v1/pages", { parentPageId: page.parentPageId, title: `${page.title} — kopie`, documentType: page.documentType, markdown: page.markdown, templateKey: null, tags: page.tags }); onSelect(created.id); }); }}><Copy aria-hidden="true" size={14} />Dupliceren</DropdownMenu.Item>
    {favorites?.status === "ready" && <DropdownMenu.Item className="dropdown-item" disabled={favorites.pendingPageId === item.id} onSelect={() => { const next = !favorites.isFavorite(item.id); onError(null); favorites.setFavorite(item.id, next).catch((caught: unknown) => onError(caught instanceof Error ? caught.message : "Favoriet bijwerken is mislukt.")); }}><Star aria-hidden="true" size={14} />{favorites.isFavorite(item.id) ? "Uit favorieten verwijderen" : "Aan favorieten toevoegen"}</DropdownMenu.Item>}
    <DropdownMenu.Separator className="dropdown-separator" />
    <DropdownMenu.Item className="dropdown-item" onSelect={() => { void withPage(async (page) => { await apiPut(`/api/v1/pages/${page.id}`, { title: page.title, markdown: page.markdown, documentType: page.documentType, documentStatus: "Archived", changeSummary: "Gearchiveerd vanuit kennisboom.", tags: page.tags }, ifMatchHeader(page.eTag)); }); }}><Archive aria-hidden="true" size={14} />Archiveren</DropdownMenu.Item>
    <DropdownMenu.Item className="dropdown-item danger" onSelect={() => { void withPage(async (page) => { await apiPost(`/api/v1/pages/${page.id}/trash`, undefined, ifMatchHeader(page.eTag)); }); }}><Trash2 aria-hidden="true" size={14} />Naar prullenbak</DropdownMenu.Item>
  </DropdownMenu.Content></DropdownMenu.Portal></DropdownMenu.Root>;
}
