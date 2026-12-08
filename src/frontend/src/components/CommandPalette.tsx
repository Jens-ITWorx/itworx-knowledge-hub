import * as Dialog from "@radix-ui/react-dialog";
import {
  BookOpenText, Box, FolderKanban, Gauge, HardDrive, Search, Server, Settings,
  ShieldCheck, TerminalSquare, X
} from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { useNavigate } from "react-router";
import { apiGet } from "../api/client";
import { safeSearchHref, searchKindLabels, type UnifiedSearchItem, type UnifiedSearchResponse } from "../api/unifiedSearchTypes";

const destinations = [
  { label: "Home", description: "Operationeel overzicht", path: "/", icon: Gauge },
  { label: "Infrastructuur", description: "Hosts, capaciteit en relaties", path: "/infrastructure", icon: Server },
  { label: "Services", description: "Applicaties en stacks", path: "/infrastructure/services", icon: Box },
  { label: "Opslag", description: "Volumes en capaciteit", path: "/infrastructure/storage", icon: HardDrive },
  { label: "Projecten", description: "Projectworkspaces", path: "/projects", icon: FolderKanban },
  { label: "Runbooks", description: "Veilige operationele procedures", path: "/runbooks", icon: TerminalSquare },
  { label: "Kennisbank", description: "Vrije technische documentatie", path: "/knowledge", icon: BookOpenText },
  { label: "Zoeken", description: "Doorzoek alle onderdelen", path: "/search", icon: Search },
  { label: "Beheer", description: "Gebruikers en beveiliging", path: "/admin", icon: ShieldCheck },
  { label: "Instellingen", description: "Thema, dichtheid en navigatie", path: "/settings", icon: Settings }
] as const;

// A palette-only query long enough to be worth a real search request — matches the
// editor's own internal-link-autocomplete threshold (PageEditorPage.tsx).
const minSearchLength = 1;

export function CommandPalette({ isAdministrator }: { isAdministrator: boolean }) {
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState("");
  const [unifiedResultSet, setUnifiedResultSet] = useState<{ query: string; items: UnifiedSearchItem[] }>({
    query: "",
    items: [],
  });
  const [searchingQuery, setSearchingQuery] = useState<string | null>(null);
  const [failedQuery, setFailedQuery] = useState<string | null>(null);
  const [searchAttempt, setSearchAttempt] = useState(0);
  const [selectedIndex, setSelectedIndex] = useState(0);
  const navigate = useNavigate();
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    function onKeyDown(event: KeyboardEvent) {
      if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === "k") {
        event.preventDefault();
        setOpen((current) => !current);
      }
    }
    document.addEventListener("keydown", onKeyDown);
    return () => document.removeEventListener("keydown", onKeyDown);
  }, []);

  // Real content search, not just the fixed navigation-destination list below — this
  // is what makes the command palette a genuine "search reachable from every
  // workspace" (V2_PRODUCT_REQUIREMENTS.md §6), matching the locked Stitch reference
  // (03-global-search-command.png shows real infrastructure/project/service results,
  // not a static command list). Found missing during the V2-M3 LeafWiki-floor audit.
  useEffect(() => {
    const trimmed = query.trim();
    // No setState here for the below-threshold/closed case: nothing to cancel yet,
    // and rendering below only ever displays a result set when the query
    // currently qualifies (see displayedSearchResults), so a stale array from a
    // previous open simply never reaches the screen instead of needing an eager
    // effect-body reset (react-hooks/set-state-in-effect — see [[v2-m2-gotchas]]).
    if (!open || trimmed.length < minSearchLength) {
      return;
    }
    let cancelled = false;
    const timeout = window.setTimeout(() => {
      setSearchingQuery(trimmed);
      setFailedQuery(null);
      apiGet<UnifiedSearchResponse>(`/api/v1/unified-search?q=${encodeURIComponent(trimmed)}&limit=8`)
        .then((response) => {
          if (!cancelled) setUnifiedResultSet({ query: trimmed, items: response.items });
        })
        .catch(() => {
          if (!cancelled) setFailedQuery(trimmed);
        })
        .finally(() => {
          if (!cancelled) setSearchingQuery(null);
        });
    }, 200);
    return () => {
      cancelled = true;
      window.clearTimeout(timeout);
    };
  }, [open, query, searchAttempt]);

  const trimmedQuery = query.trim();
  const displayedSearchResults =
    trimmedQuery.length >= minSearchLength && unifiedResultSet.query === trimmedQuery
      ? unifiedResultSet.items
      : [];
  const searchFailed = failedQuery === trimmedQuery;
  // Treat the debounce window as pending too. Otherwise a new query briefly says
  // "Geen overeenkomsten" before its request has even started, which is a false
  // empty state and especially confusing with a slower keyboard or screen reader.
  const searching =
    trimmedQuery.length >= minSearchLength
    && !searchFailed
    && (unifiedResultSet.query !== trimmedQuery || searchingQuery === trimmedQuery);

  const destinationResults = useMemo(() => {
    const normalized = query.trim().toLocaleLowerCase("nl-BE");
    return destinations.filter((destination) =>
      (isAdministrator || destination.path !== "/admin")
      && (!normalized || `${destination.label} ${destination.description}`.toLocaleLowerCase("nl-BE").includes(normalized))
    );
  }, [isAdministrator, query]);

  function go(path: string) {
    void navigate(path);
    setOpen(false);
    setQuery("");
    setSelectedIndex(0);
  }

  const hasAnyResults = destinationResults.length > 0 || displayedSearchResults.length > 0;
  const resultCount = destinationResults.length + displayedSearchResults.length;
  const activeIndex = resultCount > 0 ? Math.min(selectedIndex, resultCount - 1) : -1;
  const activePath = activeIndex < 0
    ? null
    : activeIndex < destinationResults.length
      ? destinationResults[activeIndex]?.path ?? null
      : (() => {
          const item = displayedSearchResults[activeIndex - destinationResults.length];
          return item ? safeSearchHref(item.href) : null;
        })();
  const activeOptionId = activeIndex >= 0 ? `command-option-${activeIndex}` : undefined;

  function handleInputKeyDown(event: React.KeyboardEvent<HTMLInputElement>) {
    if (resultCount === 0) return;
    if (event.key === "ArrowDown" || event.key === "ArrowUp") {
      event.preventDefault();
      const direction = event.key === "ArrowDown" ? 1 : -1;
      setSelectedIndex((current) => {
        const normalized = Math.min(current, resultCount - 1);
        return (normalized + direction + resultCount) % resultCount;
      });
      return;
    }
    if (event.key === "Home" || event.key === "End") {
      event.preventDefault();
      setSelectedIndex(event.key === "Home" ? 0 : resultCount - 1);
      return;
    }
    if (event.key === "Enter" && activePath) {
      event.preventDefault();
      go(activePath);
    }
  }

  return (
    <Dialog.Root open={open} onOpenChange={setOpen}>
      <Dialog.Trigger asChild>
        <button type="button" className="command-trigger" aria-label="Opdrachten en zoeken openen">
          <Search aria-hidden="true" size={16} />
          <span>Ga naar of zoek…</span>
          <kbd>Ctrl K</kbd>
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="dialog-overlay" />
        <Dialog.Content className="command-dialog" onOpenAutoFocus={(event) => {
          event.preventDefault();
          inputRef.current?.focus();
        }}>
          <Dialog.Title className="sr-only">Opdrachtenpalet</Dialog.Title>
          <Dialog.Description className="sr-only">Zoek in kennis, projecten en services, of navigeer snel naar een productonderdeel.</Dialog.Description>
          <div className="command-input-row">
            <Search aria-hidden="true" size={20} />
            <input
              ref={inputRef}
              value={query}
              onChange={(event) => {
                setQuery(event.target.value);
                setSelectedIndex(0);
              }}
              onKeyDown={handleInputKeyDown}
              placeholder="Zoek in alle onderdelen of typ een opdracht…"
              aria-label="Zoeken en opdrachten"
              aria-controls="command-result-list"
              aria-activedescendant={activeOptionId}
            />
            <Dialog.Close className="icon-button" aria-label="Sluiten"><X aria-hidden="true" size={18} /></Dialog.Close>
          </div>
          <div
            className="command-results"
            role="region"
            aria-label="Opdrachtresultaten"
            tabIndex={0}
          >
            <div id="command-result-list" role="listbox" aria-label="Resultaten" aria-busy={searching}>
              {destinationResults.length > 0 && (
                <div className="command-result-group" role="group" aria-label="Bestemmingen">
                  {destinationResults.map((destination, index) => {
                    const Icon = destination.icon;
                    return (
                      <button
                        key={destination.path}
                        id={`command-option-${index}`}
                        type="button"
                        role="option"
                        aria-selected={activeIndex === index}
                        tabIndex={-1}
                        className="command-result"
                        onClick={() => go(destination.path)}
                        onFocus={() => setSelectedIndex(index)}
                      >
                        <span className="command-result-icon"><Icon aria-hidden="true" size={18} /></span>
                        <span><strong>{destination.label}</strong><small>{destination.description}</small></span>
                        <span className="command-enter" aria-hidden="true">↵</span>
                      </button>
                    );
                  })}
                </div>
              )}
              {displayedSearchResults.length > 0 && (
                <div className="command-result-group" role="group" aria-label="Zoekresultaten">
                  <p className="command-result-group-label">Zoekresultaten</p>
                  {displayedSearchResults.map((item, itemIndex) => {
                    const index = destinationResults.length + itemIndex;
                    return (
                      <button
                        key={item.id}
                        id={`command-option-${index}`}
                        type="button"
                        role="option"
                        aria-selected={activeIndex === index}
                        tabIndex={-1}
                        className="command-result"
                        onClick={() => go(safeSearchHref(item.href))}
                        onFocus={() => setSelectedIndex(index)}
                      >
                        <span className="command-result-icon"><BookOpenText aria-hidden="true" size={18} /></span>
                        <span><strong>{item.title}</strong><small>{searchKindLabels[item.kind]}</small></span>
                        <span className="command-enter" aria-hidden="true">↵</span>
                      </button>
                    );
                  })}
                </div>
              )}
            </div>
            {searching && <div className="empty-inline" role="status">Zoeken…</div>}
            {!searching && searchFailed && (
              <div className="command-search-error" role="alert">
                <span>Zoeken is tijdelijk niet beschikbaar. Bestemmingen blijven beschikbaar.</span>
                <button
                  type="button"
                  className="secondary-action"
                  onClick={() => {
                    setFailedQuery(null);
                    setSearchAttempt((current) => current + 1);
                  }}
                >
                  Opnieuw proberen
                </button>
              </div>
            )}
            {!searching && !searchFailed && !hasAnyResults && <div className="empty-inline">Geen overeenkomsten.</div>}
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
