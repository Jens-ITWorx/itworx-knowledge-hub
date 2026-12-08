import type { PreferencesResponse } from "../preferences/preferences-context";

/** Stateful API fixture: preferences survive a provider remount through the server. */
export function preferencesApiFixture() {
  let state: PreferencesResponse = {
    schemaVersion: 1, eTag: "0", isDefault: true,
    theme: "system", density: "comfortable", primaryNavigationCollapsed: false,
    contextPanelOpen: false, navigationOrder: ["/", "/infrastructure", "/infrastructure/services", "/projects", "/runbooks", "/knowledge", "/activity", "/search"],
    dashboardWidgetOrder: ["attention", "server", "projects", "activity", "runbooks", "favorites", "quick-actions"],
    hiddenDashboardWidgets: [], defaultLandingPage: "/", catalogView: "list",
    contextPanelWidth: 304, navigationWidth: 224, knowledgeTreeWidth: 340,
  };
  return (input: string, init?: RequestInit): Response | null => {
    if (input.includes("/api/v1/auth/csrf")) return Response.json({ token: "test-token", headerName: "X-CSRF-TOKEN" });
    if (!input.includes("/api/v1/me/preferences")) return null;
    if (init?.method === "PUT") {
      if (typeof init.body !== "string") throw new Error("Expected a JSON preferences request body.");
      state = {
        ...JSON.parse(init.body) as PreferencesResponse,
        schemaVersion: 1, isDefault: false,
        eTag: String(Number(state.eTag) + 1),
      };
    }
    return Response.json(state, { headers: { ETag: `"${state.eTag}"` } });
  };
}
