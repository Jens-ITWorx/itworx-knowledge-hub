import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { PreferencesProvider } from "../../preferences/PreferencesContext";
import { requestBodyObject, requestUrl } from "../../test-utils/request";
import { KnowledgeTreeResizer } from "./KnowledgeTreeResizer";
import { useKnowledgeTreeWidth } from "./useKnowledgeTreeWidth";

function Harness() {
  const [width, setWidth] = useKnowledgeTreeWidth();
  return <KnowledgeTreeResizer width={width} onChange={setWidth} controls="tree" />;
}

function serverPreferences(extra: Record<string, unknown> = {}) {
  return {
    schemaVersion: 1, eTag: "3", isDefault: false, theme: "system", density: "comfortable",
    primaryNavigationCollapsed: false, contextPanelOpen: false,
    navigationOrder: ["/", "/knowledge"], dashboardWidgetOrder: ["projects"], hiddenDashboardWidgets: [],
    defaultLandingPage: "/", catalogView: "list", contextPanelWidth: 304, navigationWidth: 224, ...extra,
  };
}

describe("KnowledgeTreeResizer", () => {
  afterEach(() => {
    window.localStorage.clear();
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("is a keyboard-operable separator bounded to 260-500 px", async () => {
    render(<Harness />);
    const separator = screen.getByRole("separator", { name: "Breedte kennisboom" });
    expect(separator).toHaveAttribute("aria-valuenow", "340");
    expect(separator).toHaveAttribute("aria-valuemin", "260");
    expect(separator).toHaveAttribute("aria-valuemax", "500");
    const user = userEvent.setup();

    separator.focus();
    await user.keyboard("{ArrowRight}");
    expect(separator).toHaveAttribute("aria-valuenow", "360");
    await user.keyboard("{Shift>}{ArrowLeft}{/Shift}");
    expect(separator).toHaveAttribute("aria-valuenow", "300");
    await user.keyboard("{End}");
    expect(separator).toHaveAttribute("aria-valuenow", "500");
    await user.keyboard("{ArrowRight}");
    expect(separator).toHaveAttribute("aria-valuenow", "500");
    await user.keyboard("{Home}");
    expect(separator).toHaveAttribute("aria-valuenow", "260");
    expect(separator).toHaveAttribute("aria-valuetext", "260 pixels");
  });

  it("starts from the user's server preference and saves a change with the preference ETag", async () => {
    const puts: { body: Record<string, unknown>; ifMatch: string | null }[] = [];
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const path = requestUrl(input);
      if (path === "/api/v1/auth/csrf") return Promise.resolve(Response.json({ headerName: "X-CSRF", token: "t" }));
      if (path === "/api/v1/me/preferences" && init?.method === "PUT") {
        const body = requestBodyObject(init);
        puts.push({ body, ifMatch: new Headers(init.headers).get("If-Match") });
        return Promise.resolve(Response.json(serverPreferences({ ...body, eTag: "4" })));
      }
      if (path === "/api/v1/me/preferences") return Promise.resolve(Response.json(serverPreferences({ knowledgeTreeWidth: 420 })));
      throw new Error(`Unexpected request: ${path}`);
    }));
    render(<PreferencesProvider storageScope="user-7"><Harness /></PreferencesProvider>);
    const separator = screen.getByRole("separator", { name: "Breedte kennisboom" });
    await waitFor(() => expect(separator).toHaveAttribute("aria-valuenow", "420"));

    separator.focus();
    await userEvent.setup().keyboard("{ArrowRight}");

    await waitFor(() => expect(puts).toHaveLength(1));
    expect(puts[0]?.body).toMatchObject({ knowledgeTreeWidth: 440 });
    expect(puts[0]?.ifMatch).toBe('"3"');
  });

  it("uses the 340 px default when the server predates the preference", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json(serverPreferences()))));
    render(<PreferencesProvider storageScope="user-8"><Harness /></PreferencesProvider>);

    const separator = screen.getByRole("separator", { name: "Breedte kennisboom" });
    await waitFor(() => expect(vi.mocked(fetch)).toHaveBeenCalled());
    expect(separator).toHaveAttribute("aria-valuenow", "340");
  });
});
