import { act, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { BrowserRouter } from "react-router";
import type { SessionResponse } from "../api/types";
import { SessionContext } from "../auth/session-context";
import { TooltipProvider } from "../components/Tooltip";
import { PreferencesProvider } from "../preferences/PreferencesContext";
import { QueryProvider } from "../query/QueryProvider";
import { AuthenticatedRoutes } from "./AuthenticatedRoutes";

const session: SessionResponse = {
  authenticated: true,
  setupRequired: false,
  userId: "user-1",
  displayName: "Jens",
  email: "jens@example.test",
  workspaceId: "workspace-1",
  role: "Administrator",
};

const service = {
  service: {
    id: "service-1",
    sourceKey: "docker:postgres",
    name: "PostgreSQL",
    detectedName: "postgres",
    category: "Database",
    summary: "Relationele database",
    runtimeKind: "container",
    runtimeStatus: "running",
    health: "Healthy",
    presence: "Present",
    confidence: "High",
    imageReference: "postgres:17",
    isFavorite: false,
    isHidden: false,
    componentCount: 1,
    endpointCount: 0,
    volumeCount: 1,
    databaseCount: 1,
    lastSeenAt: "2026-08-02T00:00:00Z",
  },
  editorialProfile: null,
  editorialETag: "0",
  overrides: [],
  components: [],
  endpoints: [],
  networks: [],
  volumes: [],
  databases: [],
  dependencies: [],
  healthObservations: [],
  deployments: [],
  backups: [],
};

describe("authenticated routing", () => {
  afterEach(() => {
    window.history.replaceState({}, "", "/");
    window.localStorage.clear();
    vi.unstubAllGlobals();
  });

  // This test performs four sequential wait steps (one waitFor + three
  // findByRole), each individually budgeted up to 5000ms — correct for any single
  // step, but their combined worst case exceeds Vitest's global 5000ms per-test
  // default under real system load, causing an intermittent "Test timed out in
  // 5000ms" failure that has nothing to do with the assertions themselves (each
  // step alone resolves in well under a second in an idle run). Found via a real,
  // reproducible full-suite timeout (not a one-off), root-caused to this test's own
  // timeout budgeting rather than the routing/session code under test — fixed with
  // an explicit, generous whole-test timeout instead of loosening any assertion.
  //
  // 2026-08-05 follow-up: even with the whole-test timeout above, the *first*
  // waitFor's own individual budget (still 5000ms) started firing on its own under
  // heavier full-suite parallel load once another, unrelated test file
  // (KnowledgeRoutePage.test.tsx) was added to the suite — confirmed by excluding
  // that new file and observing this test pass cleanly again. Not a functional
  // regression in either file; the routing/session code under test is unaffected.
  // Fixed the same way as before: every individual step's own timeout raised to
  // 15000ms (still comfortably under the 20000ms whole-test ceiling), not by
  // loosening any assertion.
  it("restores a service deep link and preserves browser navigation", async () => {
    window.history.replaceState({}, "", "/infrastructure/services/service-1");
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = typeof input === "string" ? input : input instanceof URL ? input.pathname : input.url;
      const body = url === "/api/v1/me/preferences"
        ? serverPreferences
        : url === "/api/v1/infrastructure/services/service-1"
          ? service
          : { items: [], nextCursor: null };
      return Promise.resolve(new Response(JSON.stringify(body), { status: 200, headers: { "content-type": "application/json" } }));
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(
      <BrowserRouter>
        <SessionContext.Provider
          value={{
            state: { kind: "ready", session },
              refresh: () => Promise.resolve(),
          }}
        >
          <PreferencesProvider storageScope={session.userId!}>
            {/* Mirrors App.tsx: the shell's icon-only controls use Radix tooltips,
                whose provider is mounted once at the application root. */}
            <TooltipProvider>
              <QueryProvider><AuthenticatedRoutes session={session} /></QueryProvider>
            </TooltipProvider>
          </PreferencesProvider>
        </SessionContext.Provider>
      </BrowserRouter>,
    );

    await waitFor(
      () => expect(fetchMock).toHaveBeenCalledWith(
        "/api/v1/infrastructure/services/service-1",
        expect.objectContaining({ credentials: "same-origin" }),
      ),
      { timeout: 15000 },
    );
    // { level: 1 } disambiguates the main content's <h1> from the persistent
    // context-inspector rail's own <h2> (V2-R3, active-entity-context.ts), which now
    // also shows this service's name — deliberately not scoped with
    // within(screen.getByRole("main")) instead, since that binds to one live DOM
    // node and would go stale across the Suspense-driven route swap below (the
    // route's <main> is a genuinely new element after navigating, not updated
    // in place); an unscoped screen query always re-queries the live document.
    expect(
      await screen.findByRole("heading", { name: "PostgreSQL", level: 1 }, { timeout: 15000 }),
    ).toBeInTheDocument();
    const primaryNavigation = within(screen.getByRole("navigation", { name: "Hoofdnavigatie" }));
    expect(primaryNavigation.getByRole("link", { name: "Services" })).toHaveClass("active");
    expect(primaryNavigation.getByRole("link", { name: "Infrastructuur" })).not.toHaveClass("active");
    await user.click(
      within(screen.getByRole("main")).getByRole("link", { name: "Services" }),
    );
    expect(
      await screen.findByRole("heading", { name: "Services", level: 1 }, { timeout: 15000 }),
    ).toBeInTheDocument();
    expect(window.location.pathname).toBe("/infrastructure/services");

    window.history.back();
    expect(
      await screen.findByRole("heading", { name: "PostgreSQL", level: 1 }, { timeout: 15000 }),
    ).toBeInTheDocument();
    expect(window.location.pathname).toBe("/infrastructure/services/service-1");
  }, 20000);

  it("shows intake navigation and resolves the canonical queue and proposal routes only when the server enables it", async () => {
    const disabledSession = { ...session, features: { ingestionProposals: false } };
    const enabledSession = { ...session, features: { ingestionProposals: true } };
    // The queue route has a static heading, while the review heading is only
    // available after its dossier loads. Stub the canonical API response so this
    // routing test verifies the enabled route rather than an incidental network
    // failure.
    const proposal = {
      id: "proposal-1", correlationId: "corr-route-1", status: "ReadyForReview", revisionNumber: 1, sourceCount: 0,
      manifest: "# Voorstel", analysis: "Analyse", reviewerComment: null, retryCount: 0, maxPublishRetries: 3,
      isRetryEligible: false, failedLifecycleStatus: null, failedProcessingStage: null, failureErrorType: null, failureMessage: null,
      sources: [], revisions: [], etag: "proposal-rev-1", citations: [], warnings: [], duplicateCandidates: [], conflictCandidates: [],
      diff: { before: "", after: "", summary: "Nieuw voorstel" }, attachments: [], expectedTargetETag: null,
      permissions: { canEdit: true, canDecide: true, canPublish: false }, submitterId: "user-1", createdAt: "2026-09-20T12:00:00Z",
      destination: null, metadata: {}, mutationKind: "CreatePage",
    };
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) => {
      const url = typeof input === "string" ? input : input instanceof URL ? input.pathname : input.url;
      const body = url === "/api/v1/me/preferences"
        ? serverPreferences
        : url.includes("/proposal-1") ? proposal : { items: [], nextCursor: null };
      return Promise.resolve(new Response(JSON.stringify(body), { status: 200, headers: { "content-type": "application/json" } }));
    }));

    window.history.replaceState({}, "", "/knowledge/intake");
    const { unmount } = renderRoutes(disabledSession);
    expect(screen.queryByRole("link", { name: "Intake" })).not.toBeInTheDocument();
    expect(await screen.findByRole("heading", { name: "Deze werkruimte bestaat niet" }, { timeout: 15000 })).toBeInTheDocument();
    // Turning off the pilot removes only its route. The regular knowledge area
    // remains navigable for the rest of the workspace.
    const knowledgeLink = screen.getByRole("link", { name: "Kennisbank" });
    expect(knowledgeLink).toHaveAttribute("href", "/knowledge");
    await userEvent.setup().click(knowledgeLink);
    // Like the route above, /knowledge is lazily loaded. Its heading needs no data, so
    // the only wait is the first module transform, which can exceed the 1 s default
    // when the whole suite runs in parallel. Use the same budget as the route above.
    expect(await screen.findByRole("heading", { name: "Kennisbank", level: 1 }, { timeout: 15000 })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Intake" })).not.toBeInTheDocument();
    unmount();

    window.history.replaceState({}, "", "/knowledge/intake");
    renderRoutes(enabledSession);
    expect(screen.getByRole("link", { name: "Intake" })).toHaveAttribute("href", "/knowledge/intake");
    expect(await screen.findByRole("heading", { name: "Intakewachtrij" }, { timeout: 15000 })).toBeInTheDocument();

    act(() => {
      window.history.pushState({}, "", "/knowledge/intake/proposal-1");
      window.dispatchEvent(new PopStateEvent("popstate"));
    });
    expect(
      await screen.findByRole("heading", { name: "Voorstel beoordelen" }, { timeout: 15000 }),
    ).toBeInTheDocument();
  }, 20000);
});

function renderRoutes(routeSession: SessionResponse) {
  return render(
    <BrowserRouter>
      <SessionContext.Provider value={{ state: { kind: "ready", session: routeSession }, refresh: () => Promise.resolve() }}>
        <PreferencesProvider storageScope={routeSession.userId!}>
          <TooltipProvider><QueryProvider><AuthenticatedRoutes session={routeSession} /></QueryProvider></TooltipProvider>
        </PreferencesProvider>
      </SessionContext.Provider>
    </BrowserRouter>,
  );
}

const serverPreferences = {
  schemaVersion: 1,
  eTag: "0",
  isDefault: true,
  theme: "system",
  density: "comfortable",
  primaryNavigationCollapsed: false,
  contextPanelOpen: false,
  navigationOrder: ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"],
  dashboardWidgetOrder: ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"],
  hiddenDashboardWidgets: [],
  defaultLandingPage: "/",
  catalogView: "list",
  contextPanelWidth: 304,
  navigationWidth: 224,
};
