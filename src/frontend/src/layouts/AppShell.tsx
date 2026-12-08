import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import {
  Activity,
  BookOpenText,
  ClipboardCheck,
  Box,
  ChevronDown,
  ChevronsLeft,
  ChevronsRight,
  CircleHelp,
  FolderKanban,
  Gauge,
  LogOut,
  Menu,
  PanelRightClose,
  PanelRightOpen,
  Search,
  Server,
  Settings,
  ShieldCheck,
  TerminalSquare,
  X,
} from "lucide-react";
import {
  Suspense,
  useEffect,
  useRef,
  useState,
  type CSSProperties,
  type PointerEvent as ReactPointerEvent,
} from "react";
import { NavLink, Outlet, useLocation, useNavigate } from "react-router";
import { apiPost } from "../api/client";
import type { SessionResponse } from "../api/types";
import { useSession } from "../auth/session-context";
import { CommandPalette } from "../components/CommandPalette";
import { Tooltip } from "../components/Tooltip";
import { activeShortcuts } from "./context-shortcuts";
import { useMobileViewport, useNarrowViewport } from "../hooks/useMobileViewport";
import { ErrorBoundary } from "../notifications/ErrorBoundary";
import { usePreferences } from "../preferences/preferences-context";
import { RouteSkeleton } from "../pages/v2/RouteStates";
import { ActiveEntityContext, type ActiveEntitySummary } from "./active-entity-context";

const roleLabels: Record<string, string> = {
  Reader: "Lezer",
  Editor: "Redacteur",
  Administrator: "Beheerder",
};

// Must match the context-panel breakpoint in design-system/responsive.css.
const NARROW_CONTEXT_PANEL_QUERY = "(max-width: 1280px)";
/** Must match the icon-only navigation band in design-system/responsive.css. */
const TABLET_NAVIGATION_QUERY = "(max-width: 1024px) and (min-width: 761px)";

const primaryNavigation = [
  { to: "/", label: "Home", icon: Gauge, end: true },
  // Keep the parent route exact: React Router otherwise treats
  // `/infrastructure/services` and its detail pages as active Infrastructure
  // destinations too, which leaves both sidebar items highlighted at once.
  { to: "/infrastructure", label: "Infrastructuur", icon: Server, end: true },
  { to: "/infrastructure/services", label: "Services", icon: Box },
  { to: "/projects", label: "Projecten", icon: FolderKanban },
  { to: "/runbooks", label: "Runbooks", icon: TerminalSquare },
  { to: "/knowledge", label: "Kennisbank", icon: BookOpenText },
  { to: "/activity", label: "Activiteit", icon: Activity },
  { to: "/search", label: "Zoeken", icon: Search },
] as const;

export function AppShell({ session }: { session: SessionResponse }) {
  const { refresh } = useSession();
  const preferences = usePreferences();
  const location = useLocation();
  const navigate = useNavigate();
  const [mobileNavigationOpen, setMobileNavigationOpen] = useState(false);
  // Auto-close the off-canvas navigation when the viewport grows back past the
  // mobile breakpoint, so it never stays "open" across a resize.
  const mobileViewport = useMobileViewport(() => setMobileNavigationOpen(false));
  // Between 761px and 1024px responsive.css hides `.navigation-item span`, so the
  // primary navigation is icon-only there even though it is still permanently docked;
  // above 1024px the same happens whenever the user collapses it themselves. A native
  // `title` was the only explanation, and a `title` never reaches a keyboard user.
  const tabletNavigation = useNarrowViewport(TABLET_NAVIGATION_QUERY);
  const navigationLabelsHidden =
    !mobileViewport && (tabletNavigation || preferences.primaryNavigationCollapsed);
  // The context inspector's own, *separate*, always-starts-closed drawer state for
  // narrow viewports (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md — fixing a
  // real regression this same round introduced: `preferences.contextPanelOpen`
  // defaults to `true` and is a *desktop* layout preference, persisted across
  // sessions. Reusing it directly to decide whether the narrow-viewport drawer is
  // visible meant the drawer silently rendered as a full interactive overlay on every
  // narrow viewport by default — intercepting clicks on whatever was underneath it —
  // found by a real, full-suite Playwright regression, not by inspection).
  const [mobileContextOpen, setMobileContextOpen] = useState(false);
  const isNarrowForContextPanel = useNarrowViewport(NARROW_CONTEXT_PANEL_QUERY, () => setMobileContextOpen(false));
  const contextPanelVisible = isNarrowForContextPanel ? mobileContextOpen : preferences.contextPanelOpen;
  const contextWidth = preferences.contextPanelWidth;
  const navigationWidth = preferences.navigationWidth;
  const setContextWidth = (value: number | ((width: number) => number)) => preferences.setContextPanelWidth(typeof value === "function" ? value(contextWidth) : value);
  const setNavigationWidth = (value: number | ((width: number) => number)) => preferences.setNavigationWidth(typeof value === "function" ? value(navigationWidth) : value);
  const [loggingOut, setLoggingOut] = useState(false);
  // Published by whichever routed detail page (ServiceDetailPage/ProjectWorkspacePage)
  // is currently mounted, via ActiveEntityContext/usePublishActiveEntity — that hook's
  // own effect cleanup (unmount, or the entity summary changing) is what clears this,
  // not anything here in AppShell; see active-entity-context.ts.
  const [activeEntity, setActiveEntity] = useState<ActiveEntitySummary | null>(null);
  const routeContainerRef = useRef<HTMLDivElement>(null);
  const previousRoutePath = useRef(location.pathname);

  // Move focus to the route content on every subsequent in-app navigation. Without
  // this, a keyboard or screen-reader user's focus silently stays on whatever nav
  // item/link they just activated even though the whole main view changed
  // underneath it — a real gap found during the V2-M2 shell audit (distinct from the
  // pre-existing skip link in index.html, which only helps on the very first Tab
  // from a fresh page load). Compare the route path instead of counting effect runs:
  // React StrictMode replays mount effects in development, and a boolean first-run
  // guard mistakes that replay for navigation, stealing focus from the skip link.
  // A fresh page load/deep link/reload therefore keeps document focus at the top;
  // only an actual path change moves focus. The container is focused, not a specific
  // heading, since every route's own top-level element varies; `tabIndex={-1}` makes
  // it script-focusable without joining the normal Tab order (see the existing global
  // `[tabindex]:focus-visible` rule in design-system/base.css for the resulting
  // focus ring).
  useEffect(() => {
    if (previousRoutePath.current === location.pathname) {
      return;
    }
    previousRoutePath.current = location.pathname;
    routeContainerRef.current?.focus();
  }, [location.pathname]);

  async function logout() {
    setLoggingOut(true);
    try {
      await apiPost("/api/v1/auth/logout");
    } finally {
      await refresh();
      setLoggingOut(false);
    }
  }

  function beginResize(event: ReactPointerEvent<HTMLDivElement>) {
    event.currentTarget.setPointerCapture(event.pointerId);
    const startX = event.clientX;
    const startWidth = contextWidth;
    const handleMove = (moveEvent: PointerEvent) =>
      setContextWidth(
        Math.min(440, Math.max(256, startWidth - (moveEvent.clientX - startX))),
      );
    const handleUp = () => {
      window.removeEventListener("pointermove", handleMove);
      window.removeEventListener("pointerup", handleUp);
    };
    window.addEventListener("pointermove", handleMove);
    window.addEventListener("pointerup", handleUp);
  }

  function beginNavigationResize(event: ReactPointerEvent<HTMLDivElement>) {
    event.currentTarget.setPointerCapture(event.pointerId);
    const startX = event.clientX;
    const startWidth = navigationWidth;
    const handleMove = (moveEvent: PointerEvent) =>
      setNavigationWidth(
        Math.min(320, Math.max(192, startWidth + moveEvent.clientX - startX)),
      );
    const handleUp = () => {
      window.removeEventListener("pointermove", handleMove);
      window.removeEventListener("pointerup", handleUp);
    };
    window.addEventListener("pointermove", handleMove);
    window.addEventListener("pointerup", handleUp);
  }

  const initials = (session.displayName ?? "IW")
    .split(/\s+/)
    .slice(0, 2)
    .map((part) => part[0])
    .join("")
    .toUpperCase();
  const isAdministrator = session.role === "Administrator";
  const canEdit = isAdministrator || session.role === "Editor";
  const collapseNavigationLabel = preferences.primaryNavigationCollapsed
    ? "Navigatie uitklappen"
    : "Navigatie inklappen";
  const contextToggleLabel = contextPanelVisible
    ? "Contextpaneel sluiten"
    : "Contextpaneel openen";
  const intakeNavigation = session.features?.ingestionProposals
    ? [{ to: "/knowledge/intake", label: "Intake", icon: ClipboardCheck }]
    : [];
  const orderedNavigation = [...primaryNavigation, ...intakeNavigation].sort((left, right) => {
    const leftIndex = preferences.navigationOrder.indexOf(left.to);
    const rightIndex = preferences.navigationOrder.indexOf(right.to);
    return (leftIndex < 0 ? Number.MAX_SAFE_INTEGER : leftIndex) - (rightIndex < 0 ? Number.MAX_SAFE_INTEGER : rightIndex);
  });

  return (
    <div
      className={
        preferences.primaryNavigationCollapsed
          ? "product-shell nav-collapsed"
          : "product-shell"
      }
      style={{ "--navigation-width": `${navigationWidth}px` } as CSSProperties}
    >
      {/* The skip link itself lives in index.html (outside the React root, so it
          works identically on the pre-auth login/setup screens too) and targets
          #main-content, which every route's own top-level <main> element already
          provides — do not add a second one here. */}
      <header className="product-topbar">
        <button
          className="icon-button mobile-only"
          type="button"
          aria-label="Navigatie openen"
          onClick={() => setMobileNavigationOpen(true)}
        >
          <Menu aria-hidden="true" size={20} />
        </button>
        <NavLink
          to="/"
          className="product-brand"
          aria-label="ItWorx Knowledge Hub, home"
        >
          <span className="product-mark" aria-hidden="true">
            <span />
          </span>
          <span className="brand-copy">
            <strong>ItWorx</strong>
            <small>Knowledge Hub</small>
          </span>
        </NavLink>
        <CommandPalette isAdministrator={isAdministrator} />
        <div className="topbar-actions">
          <Tooltip side="bottom" label={contextToggleLabel}>
            <button
              className="icon-button context-toggle"
              type="button"
              aria-label={contextToggleLabel}
              onClick={() =>
                isNarrowForContextPanel
                  ? setMobileContextOpen((open) => !open)
                  : preferences.setContextPanelOpen(!preferences.contextPanelOpen)
              }
            >
              {contextPanelVisible ? (
                <PanelRightClose aria-hidden="true" size={18} />
              ) : (
                <PanelRightOpen aria-hidden="true" size={18} />
              )}
            </button>
          </Tooltip>
          <DropdownMenu.Root>
            <DropdownMenu.Trigger
              className="account-trigger"
              aria-label="Accountmenu"
            >
              <span className="avatar" aria-hidden="true">
                {initials}
              </span>
              <span className="account-copy">
                <strong>{session.displayName}</strong>
                <small>{roleLabels[session.role ?? ""] ?? session.role}</small>
              </span>
              <ChevronDown aria-hidden="true" size={14} />
            </DropdownMenu.Trigger>
            <DropdownMenu.Portal>
              <DropdownMenu.Content
                className="dropdown-content"
                align="end"
                sideOffset={8}
              >
                <DropdownMenu.Item
                  className="dropdown-item"
                  onSelect={() => {
                    void navigate("/settings");
                  }}
                >
                  <Settings aria-hidden="true" size={16} />
                  Instellingen
                </DropdownMenu.Item>
                <DropdownMenu.Item
                  className="dropdown-item"
                  onSelect={() => {
                    void navigate("/knowledge");
                  }}
                >
                  <CircleHelp aria-hidden="true" size={16} />
                  Documentatie
                </DropdownMenu.Item>
                <DropdownMenu.Separator className="dropdown-separator" />
                <DropdownMenu.Item
                  className="dropdown-item danger"
                  disabled={loggingOut}
                  onSelect={() => {
                    void logout();
                  }}
                >
                  <LogOut aria-hidden="true" size={16} />
                  Afmelden
                </DropdownMenu.Item>
              </DropdownMenu.Content>
            </DropdownMenu.Portal>
          </DropdownMenu.Root>
        </div>
      </header>

      <aside
        className={
          mobileNavigationOpen
            ? "primary-navigation mobile-open"
            : "primary-navigation"
        }
        aria-hidden={mobileViewport && !mobileNavigationOpen}
        inert={mobileViewport && !mobileNavigationOpen}
        hidden={mobileViewport && !mobileNavigationOpen}
      >
        <div className="mobile-navigation-heading mobile-only">
          <strong>Navigatie</strong>
          <button
            type="button"
            className="icon-button"
            aria-label="Navigatie sluiten"
            onClick={() => setMobileNavigationOpen(false)}
          >
            <X aria-hidden="true" size={20} />
          </button>
        </div>
        <nav className="navigation-list" aria-label="Hoofdnavigatie">
          {orderedNavigation.map(({ to, label, icon: Icon, ...item }) => (
            <Tooltip key={to} label={label} enabled={navigationLabelsHidden}>
              <NavLink
                to={to}
                end={"end" in item ? item.end : false}
                onClick={() => setMobileNavigationOpen(false)}
                className={({ isActive }) =>
                  isActive ? "navigation-item active" : "navigation-item"
                }
                aria-label={label}
              >
                <Icon aria-hidden="true" size={18} />
                <span>{label}</span>
              </NavLink>
            </Tooltip>
          ))}
        </nav>
        <div className="navigation-footer">
          {isAdministrator && (
            <Tooltip label="Beheer" enabled={navigationLabelsHidden}>
              <NavLink
                to="/admin"
                aria-label="Beheer"
                className={({ isActive }) =>
                  isActive ? "navigation-item active" : "navigation-item"
                }
              >
                <ShieldCheck aria-hidden="true" size={18} />
                <span>Beheer</span>
              </NavLink>
            </Tooltip>
          )}
          <Tooltip label="Instellingen" enabled={navigationLabelsHidden}>
            <NavLink
              to="/settings"
              aria-label="Instellingen"
              className={({ isActive }) =>
                isActive ? "navigation-item active" : "navigation-item"
              }
            >
              <Settings aria-hidden="true" size={18} />
              <span>Instellingen</span>
            </NavLink>
          </Tooltip>
          <Tooltip label={collapseNavigationLabel} enabled={navigationLabelsHidden}>
            <button
              type="button"
              className="navigation-item nav-collapse"
              aria-label={collapseNavigationLabel}
              onClick={() =>
                preferences.setPrimaryNavigationCollapsed(
                  !preferences.primaryNavigationCollapsed,
                )
              }
            >
              {preferences.primaryNavigationCollapsed ? (
                <ChevronsRight aria-hidden="true" size={18} />
              ) : (
                <ChevronsLeft aria-hidden="true" size={18} />
              )}
              <span>Inklappen</span>
            </button>
          </Tooltip>
        </div>
        {!preferences.primaryNavigationCollapsed && (
          <div
            className="navigation-resizer"
            role="separator"
            aria-label="Breedte hoofdnavigatie"
            aria-orientation="vertical"
            aria-valuemin={192}
            aria-valuemax={320}
            aria-valuenow={navigationWidth}
            tabIndex={0}
            onPointerDown={beginNavigationResize}
            onKeyDown={(event) => {
              if (event.key === "ArrowLeft")
                setNavigationWidth((width) => Math.max(192, width - 16));
              if (event.key === "ArrowRight")
                setNavigationWidth((width) => Math.min(320, width + 16));
            }}
          />
        )}
      </aside>
      {mobileNavigationOpen && (
        <button
          type="button"
          className="mobile-scrim"
          aria-label="Navigatie sluiten"
          onClick={() => setMobileNavigationOpen(false)}
        />
      )}

      <div className="workspace-frame">
        <div
          className="route-workspace"
          id="route-focus-target"
          ref={routeContainerRef}
          tabIndex={-1}
        >
          {/* Route-level error boundary (docs/adr/ADR-025-v2-r1-data-integrity-
              remediation.md, audit finding M4): a crash in one routed page never takes
              down the persistent navigation rail/shell around it, and navigating to a
              different route (a new pathname) automatically recovers instead of
              permanently showing the fallback. */}
          <ErrorBoundary resetKey={location.pathname} label="Deze pagina kon niet worden geladen">
            <Suspense fallback={<RouteSkeleton />}>
              <ActiveEntityContext.Provider value={{ activeEntity, setActiveEntity }}>
                <Outlet context={{ session }} />
              </ActiveEntityContext.Provider>
            </Suspense>
          </ErrorBoundary>
        </div>
        {contextPanelVisible && (
          <>
            {/* Below 1280px .context-panel becomes a fixed off-canvas drawer
                (responsive.css), with its own independent open/closed state
                (mobileContextOpen, always starts closed) instead of simply
                disappearing (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md) — this
                scrim is its narrow-viewport-only backdrop, closing the drawer on
                click/tap. Only ever rendered at all when the drawer itself is (see
                contextPanelVisible above), so it never exists as a stray full-screen
                click-interceptor on a desktop viewport. */}
            {isNarrowForContextPanel && (
              <button
                type="button"
                className="context-scrim"
                aria-label="Contextpaneel sluiten"
                onClick={() => setMobileContextOpen(false)}
              />
            )}
            <aside className="context-panel-region" aria-label="Context">
              {!isNarrowForContextPanel && (
                <div
                  className="context-resizer"
                  role="separator"
                  aria-label="Breedte contextpaneel"
                  aria-controls="context-panel"
                  aria-orientation="vertical"
                  aria-valuemin={256}
                  aria-valuemax={440}
                  aria-valuenow={contextWidth}
                  aria-valuetext={`${contextWidth} pixels`}
                  tabIndex={0}
                  onPointerDown={beginResize}
                  onKeyDown={(event) => {
                    if (event.key === "ArrowLeft")
                      setContextWidth((width) => Math.min(440, width + 16));
                    if (event.key === "ArrowRight")
                      setContextWidth((width) => Math.max(256, width - 16));
                  }}
                />
              )}
              <div
                className="context-panel"
                id="context-panel"
                style={isNarrowForContextPanel ? undefined : { width: contextWidth }}
              >
                <ContextPanel
                  pathname={location.pathname}
                  activeEntity={activeEntity}
                  canEdit={canEdit}
                />
              </div>
            </aside>
          </>
        )}
      </div>
    </div>
  );
}

function ContextPanel({
  pathname,
  activeEntity,
  canEdit,
}: {
  pathname: string;
  activeEntity: ActiveEntitySummary | null;
  canEdit: boolean;
}) {
  const section = pathname.startsWith("/infrastructure")
    ? "Infrastructuur"
    : pathname.startsWith("/projects")
      ? "Project"
      : pathname.startsWith("/runbooks")
        ? "Runbook"
        : pathname.startsWith("/knowledge")
          ? "Kennis"
          : "Werkruimte";
  // The provenance key explains the coloured source dots, which only appear on the
  // structured-infrastructure surfaces. Everywhere else it was a legend for something
  // not on screen.
  const showsSourceKey =
    pathname.startsWith("/infrastructure") || pathname.startsWith("/projects");
  const shortcuts = activeShortcuts(pathname, canEdit);
  return (
    <div className="context-panel-inner">
      <div className="context-heading">
        <span className="eyebrow">Context</span>
        <h2>{activeEntity?.title ?? section}</h2>
      </div>
      {/* The context-inspector entity summary (V2-R3, docs/adr/ADR-027-v2-r3-
          context-inspector-and-daily-ux-completeness.md): the currently-viewed
          service/project publishes its own compact fact list here via
          ActiveEntityContext — the same persistent panel every route already had,
          now genuinely showing what it's for instead of only a generic legend. */}
      {activeEntity && (
        <section className="context-section context-entity-summary">
          <p className="eyebrow">{activeEntity.kind}</p>
          {activeEntity.badges && <div className="context-entity-badges">{activeEntity.badges}</div>}
          <dl className="context-fact-list">
            {activeEntity.facts.map((fact) => (
              <div key={fact.label}>
                <dt>{fact.label}</dt>
                <dd>{fact.value}</dd>
              </div>
            ))}
          </dl>
          {activeEntity.tags && activeEntity.tags.length > 0 && (
            <div className="tag-row">
              {activeEntity.tags.map((tag) => (
                <span key={tag}>{tag}</span>
              ))}
            </div>
          )}
          {activeEntity.links && activeEntity.links.length > 0 && (
            <ul className="context-entity-links">
              {activeEntity.links.map((link) => (
                <li key={link.href}>
                  <a href={link.href} target="_blank" rel="noreferrer">
                    {link.label}
                  </a>
                </li>
              ))}
            </ul>
          )}
        </section>
      )}
      {showsSourceKey && (
        <section className="context-section">
          <h3>Bronstatus</h3>
          <div className="source-key">
            <span className="source-dot automated" />
            Automatisch vastgesteld
          </div>
          <div className="source-key">
            <span className="source-dot editorial" />
            Redactioneel
          </div>
          <div className="source-key">
            <span className="source-dot overridden" />
            Handmatig gecorrigeerd
          </div>
        </section>
      )}
      <section className="context-section">
        <h3>Sneltoetsen</h3>
        <dl className="shortcut-list">
          {shortcuts.map((shortcut) => (
            <div key={shortcut.keys}>
              <dt>{shortcut.label}</dt>
              <dd>
                <kbd>{shortcut.keys}</kbd>
              </dd>
            </div>
          ))}
        </dl>
      </section>
      {!activeEntity && (
        <section className="context-section">
          <h3>Nog geen selectie</h3>
          <p>
            Open een service, project, runbook of kennispagina; de details daarvan
            verschijnen hier.
          </p>
        </section>
      )}
    </div>
  );
}
