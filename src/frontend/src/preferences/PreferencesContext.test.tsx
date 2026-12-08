import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import SettingsPage from "../pages/v2/SettingsPage";
import { PreferencesProvider } from "./PreferencesContext";
import { requestBodyObject, requestUrl } from "../test-utils/request";

/** A controllable `matchMedia` mock — unlike the global static one in
 * src/test/setup.ts (always `matches: false`, listener methods are no-ops), this
 * actually stores registered "change" listeners so a test can invoke them to
 * simulate a real OS-level `prefers-color-scheme` change. */
function stubControllableMatchMedia(initialMatches: boolean) {
  let matches = initialMatches;
  const listeners = new Set<(event: MediaQueryListEvent) => void>();
  const mediaQueryList = {
    get matches() {
      return matches;
    },
    media: "(prefers-color-scheme: dark)",
    onchange: null,
    addListener: () => undefined,
    removeListener: () => undefined,
    addEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.add(listener);
    },
    removeEventListener: (_: string, listener: (event: MediaQueryListEvent) => void) => {
      listeners.delete(listener);
    },
    dispatchEvent: () => false,
  } as unknown as MediaQueryList;

  vi.spyOn(window, "matchMedia").mockReturnValue(mediaQueryList);

  return {
    listenerCount: () => listeners.size,
    simulateChange: (newMatches: boolean) => {
      matches = newMatches;
      for (const listener of listeners) {
        listener({ matches: newMatches } as MediaQueryListEvent);
      }
    },
  };
}

describe("PreferencesProvider", () => {
  afterEach(() => {
    window.localStorage.clear();
    delete document.documentElement.dataset.theme;
    delete document.documentElement.dataset.density;
    vi.restoreAllMocks();
  });

  it("persists theme and density in a versioned per-user scope", async () => {
    const user = userEvent.setup();
    render(
      <PreferencesProvider storageScope="user-42">
        <SettingsPage />
      </PreferencesProvider>,
    );

    await user.click(screen.getByRole("button", { name: "Donker" }));
    await user.click(screen.getByRole("button", { name: /Compact/ }));

    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    expect(document.documentElement).toHaveAttribute("data-density", "compact");
    expect(
      window.localStorage.getItem("itworx.preferences.v1.user-42.theme"),
    ).toBe("dark");
    expect(
      window.localStorage.getItem("itworx.preferences.v1.user-42.density"),
    ).toBe("compact");
    expect(
      window.localStorage.getItem("itworx.preferences.v1.user-other.theme"),
    ).toBeNull();
  });

  it("persists navigation, landing page and dashboard composition per user", async () => {
    const user = userEvent.setup();
    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    await user.selectOptions(screen.getByLabelText("Standaardlandingspagina"), "/projects");
    await user.click(screen.getByRole("button", { name: "Infrastructuur omhoog" }));
    await user.click(screen.getByRole("checkbox", { name: "Operationele signalen tonen" }));

    expect(window.localStorage.getItem("itworx.preferences.v1.user-42.landing-page")).toBe("/projects");
    const navigationOrder = JSON.parse(window.localStorage.getItem("itworx.preferences.v1.user-42.navigation-order") ?? "[]") as string[];
    const hiddenWidgets = JSON.parse(window.localStorage.getItem("itworx.preferences.v1.user-42.dashboard-hidden-widgets") ?? "[]") as string[];
    expect(navigationOrder.slice(0, 2)).toEqual(["/infrastructure", "/"]);
    expect(hiddenWidgets).toContain("attention");
  });

  // V2-M6: "dashboard widget order/visibility persists per user" — the two tests
  // above already prove widget *visibility* persistence (the "attention" widget
  // hidden via its own checkbox); this proves the equivalent *order* persistence via
  // a dashboard widget's own up/down buttons specifically (distinct from navigation
  // reordering, already covered above), which had no coverage at all before.
  it("persists a dashboard widget's own reordering, not just navigation reordering", async () => {
    const user = userEvent.setup();
    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    // Default order starts server, attention, projects, ... — move "attention"
    // ("Operationele signalen") above "server" ("Unraid-overzicht").
    await user.click(screen.getByRole("button", { name: "Operationele signalen omhoog" }));

    const savedOrder = JSON.parse(
      window.localStorage.getItem("itworx.preferences.v1.user-42.dashboard-widget-order") ?? "[]",
    ) as string[];
    expect(savedOrder.slice(0, 2)).toEqual(["attention", "server"]);
  });

  it("adds newly released widgets to a previously saved dashboard without changing its order", () => {
    window.localStorage.setItem("itworx.preferences.v1.user-42.dashboard-widget-order", JSON.stringify(["attention", "server"]));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    const saved = JSON.parse(window.localStorage.getItem("itworx.preferences.v1.user-42.dashboard-widget-order") ?? "[]") as string[];
    expect(saved.slice(0, 2)).toEqual(["attention", "server"]);
    expect(saved).toEqual(expect.arrayContaining(["activity", "runbooks", "favorites"]));
  });

  // V2-R5 (docs/adr/ADR-029-v2-r5-final-hardening.md): when the preference is
  // "system", a real OS-level prefers-color-scheme change must update the rendered
  // theme live, without a reload — previously only read once at mount.
  it("live-updates from light to dark when the OS theme changes while the preference is system", async () => {
    const media = stubControllableMatchMedia(false);
    const user = userEvent.setup();

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await user.click(screen.getByRole("button", { name: "Systeem" }));

    expect(document.documentElement).toHaveAttribute("data-theme", "light");

    media.simulateChange(true);

    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
  });

  it("live-updates from dark back to light when the OS theme changes again", async () => {
    const media = stubControllableMatchMedia(true);
    const user = userEvent.setup();

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await user.click(screen.getByRole("button", { name: "Systeem" }));

    expect(document.documentElement).toHaveAttribute("data-theme", "dark");

    media.simulateChange(false);

    expect(document.documentElement).toHaveAttribute("data-theme", "light");
  });

  it("stops listening for OS theme changes once an explicit light/dark preference is chosen", async () => {
    const media = stubControllableMatchMedia(false);
    const user = userEvent.setup();

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await user.click(screen.getByRole("button", { name: "Systeem" }));
    expect(media.listenerCount()).toBe(1);

    await user.click(screen.getByRole("button", { name: "Donker" }));
    expect(media.listenerCount()).toBe(0);

    // An explicit choice must never be silently overridden by a later OS change.
    media.simulateChange(true);
    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
  });

  it("uses server preferences over a stale browser copy on another device", async () => {
    window.localStorage.setItem("itworx.preferences.v1.user-42.theme", "dark");
    const serverPreferences = preferencesResponse({ theme: "light", eTag: "7", isDefault: false });
    vi.stubGlobal("fetch", vi.fn(() => jsonResponse(serverPreferences)));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    await waitFor(() => expect(document.documentElement).toHaveAttribute("data-theme", "light"));
    expect(await screen.findByText("Voorkeuren gesynchroniseerd.")).toBeInTheDocument();
    expect(window.localStorage.getItem("itworx.preferences.v1.user-42.theme")).toBeNull();
  });

  it("migrates browser preferences only after the server confirms a successful conditional write", async () => {
    window.localStorage.setItem("itworx.preferences.v1.user-42.theme", "dark");
    const submitted: { current: { body: Record<string, unknown>; ifMatch: string | null } | null } = { current: null };
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const path = requestUrl(input);
      if (path === "/api/v1/me/preferences" && (init?.method ?? "GET") === "GET") {
        return jsonResponse(preferencesResponse({ isDefault: true }));
      }
      if (path === "/api/v1/auth/csrf") {
        return jsonResponse({ headerName: "X-CSRF", token: "csrf-token" });
      }
      if (path === "/api/v1/me/preferences" && init?.method === "PUT") {
        submitted.current = {
          body: requestBodyObject(init),
          ifMatch: new Headers(init.headers).get("If-Match")
        };
        return jsonResponse(preferencesResponse({ theme: "dark", eTag: "1", isDefault: false }));
      }
      throw new Error(`Unexpected request: ${path}`);
    }));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    await waitFor(() => expect(submitted.current).not.toBeNull());
    expect(await screen.findByText("Voorkeuren gesynchroniseerd.")).toBeInTheDocument();
    expect(submitted.current?.body).toMatchObject({ theme: "dark", contextPanelWidth: 304, navigationWidth: 224 });
    expect(submitted.current?.ifMatch).toBe('"0"');
    expect(submitted.current?.body).not.toHaveProperty("eTag");
    expect(window.localStorage.getItem("itworx.preferences.v1.user-42.theme")).toBeNull();
  });

  it("serializes queued edits with the ETag from the preceding successful save", async () => {
    const user = userEvent.setup();
    let resolveFirstWrite!: (response: Response) => void;
    const firstWrite = new Promise<Response>((resolve) => { resolveFirstWrite = resolve; });
    const ifMatches: (string | null)[] = [];
    const submittedBodies: Record<string, unknown>[] = [];
    let writes = 0;
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const path = requestUrl(input);
      if (path === "/api/v1/me/preferences" && (init?.method ?? "GET") === "GET") {
        return jsonResponse(preferencesResponse({ eTag: "5", isDefault: false }));
      }
      if (path === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF", token: "csrf-token" });
      if (path === "/api/v1/me/preferences" && init?.method === "PUT") {
        writes += 1;
        ifMatches.push(new Headers(init.headers).get("If-Match"));
        submittedBodies.push(requestBodyObject(init));
        if (writes === 1) return firstWrite;
        return jsonResponse(preferencesResponse({ eTag: "7", isDefault: false, theme: "dark", density: "compact" }));
      }
      throw new Error(`Unexpected request: ${path}`);
    }));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await screen.findByText("Voorkeuren gesynchroniseerd.");
    await user.click(screen.getByRole("button", { name: "Donker" }));
    await waitFor(() => expect(writes).toBe(1));
    await user.click(screen.getByRole("button", { name: /Compact/ }));
    await new Promise<void>((resolve) => window.setTimeout(resolve, 350));

    resolveFirstWrite(jsonResponse(preferencesResponse({ eTag: "6", isDefault: false, theme: "dark" })));
    await waitFor(() => expect(writes).toBe(2));
    await screen.findByText("Voorkeuren gesynchroniseerd.");
    expect(ifMatches).toEqual(['"5"', '"6"']);
    expect(submittedBodies[1]).toMatchObject({ theme: "dark", density: "compact" });
  });

  it("keeps local edits visible after a 412 conflict and offers an explicit retry", async () => {
    const user = userEvent.setup();
    let writes = 0;
    let reads = 0;
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const path = requestUrl(input);
      if (path === "/api/v1/me/preferences" && (init?.method ?? "GET") === "GET") {
        reads += 1;
        return jsonResponse(preferencesResponse({ eTag: reads === 1 ? "8" : "9", isDefault: false, theme: "system" }));
      }
      if (path === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF", token: "csrf-token" });
      if (path === "/api/v1/me/preferences" && init?.method === "PUT") {
        writes += 1;
        if (writes === 1) return jsonResponse({ title: "Conflict", status: 412 }, 412);
        expect(new Headers(init.headers).get("If-Match")).toBe('"9"');
        return jsonResponse(preferencesResponse({ eTag: "10", isDefault: false, theme: "dark" }));
      }
      throw new Error(`Unexpected request: ${path}`);
    }));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await screen.findByText("Voorkeuren gesynchroniseerd.");
    await user.click(screen.getByRole("button", { name: "Donker" }));

    expect(await screen.findByText("Voorkeuren zijn elders gewijzigd. Je lokale keuze is bewaard." )).toBeInTheDocument();
    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    await user.click(screen.getByRole("button", { name: "Lokale voorkeuren behouden en opnieuw proberen" }));
    await waitFor(() => expect(writes).toBe(2));
    expect(await screen.findByText("Voorkeuren gesynchroniseerd.")).toBeInTheDocument();
  });

  it("does not apply a malformed successful server response", async () => {
    window.localStorage.setItem("itworx.preferences.v1.user-42.theme", "dark");
    const malformed = preferencesResponse({ theme: "unexpected" as "light" });
    malformed.schemaVersion = 2;
    vi.stubGlobal("fetch", vi.fn(() => jsonResponse(malformed)));

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);

    expect(await screen.findByText("Servervoorkeuren zijn niet bereikbaar. Je wijzigingen blijven lokaal bewaard.")).toBeInTheDocument();
    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    expect(window.localStorage.getItem("itworx.preferences.v1.user-42.theme")).toBe("dark");
  });

  it("continues to work when browser storage is blocked or full", async () => {
    vi.spyOn(Storage.prototype, "getItem").mockImplementation(() => { throw new DOMException("Storage is blocked", "SecurityError"); });
    vi.spyOn(Storage.prototype, "setItem").mockImplementation(() => { throw new DOMException("Storage is full", "QuotaExceededError"); });
    vi.stubGlobal("fetch", vi.fn(() => new Response(null, { status: 503 })));
    const user = userEvent.setup();

    render(<PreferencesProvider storageScope="user-42"><SettingsPage /></PreferencesProvider>);
    await user.click(screen.getByRole("button", { name: "Donker" }));

    expect(document.documentElement).toHaveAttribute("data-theme", "dark");
    expect(await screen.findByText("Servervoorkeuren zijn niet bereikbaar. Je wijzigingen blijven lokaal bewaard.")).toBeInTheDocument();
  });
});

function preferencesResponse(overrides: Partial<{
  eTag: string; isDefault: boolean; theme: "system" | "light" | "dark"; density: "comfortable" | "compact";
}> = {}) {
  return {
    schemaVersion: 1,
    eTag: "0",
    isDefault: true,
    theme: "system" as const,
    density: "comfortable" as const,
    primaryNavigationCollapsed: false,
    contextPanelOpen: false,
    navigationOrder: ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"],
    dashboardWidgetOrder: ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"],
    hiddenDashboardWidgets: [],
    defaultLandingPage: "/",
    catalogView: "list" as const,
    contextPanelWidth: 304,
    navigationWidth: 224,
    ...overrides
  };
}

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}
