import { fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { App } from "./App";
import type { SessionResponse } from "./api/types";

function mockSessionFetch(session: SessionResponse) {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockImplementation((input: string) => {
      let body: unknown = session;
      if (input.includes("/api/v1/pages/roots") || input.includes("/api/v1/projects") || input.includes("/api/v1/runbooks") || input.includes("/api/v1/activity")) {
        body = { items: [], nextCursor: null };
      } else if (input.includes("/api/v1/infrastructure/overview")) {
        body = {
          latestSnapshot: null,
          hosts: [],
          serviceCount: 0,
          proposedServiceCount: 0,
          missingServiceCount: 0,
          unhealthyServiceCount: 0,
          unprotectedServiceCount: 0
        };
      } else if (input.includes("/api/v1/infrastructure/services")) {
        body = { items: [], nextCursor: null };
      } else if (input.includes("/api/v1/auth/external/providers")) {
        body = { providers: [] };
      }

      return Promise.resolve({
        ok: true,
        status: 200,
        headers: new Headers({ "content-type": "application/json" }),
        json: () => Promise.resolve(body)
      });
    })
  );
}

describe("App", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("shows the first-run setup form when the installation has no owner yet", async () => {
    mockSessionFetch({
      authenticated: false,
      setupRequired: true,
      userId: null,
      displayName: null,
      email: null,
      workspaceId: null,
      role: null
    });

    render(<App />);

    expect(
      await screen.findByRole("heading", { name: "ItWorx Knowledge Hub instellen" })
    ).toBeInTheDocument();
    expect(screen.queryByLabelText("Installatiecode")).not.toBeInTheDocument();
  });

  it("shows the login form when setup is complete but no session exists", async () => {
    mockSessionFetch({
      authenticated: false,
      setupRequired: false,
      userId: null,
      displayName: null,
      email: null,
      workspaceId: null,
      role: null
    });

    render(<App />);

    expect(await screen.findByRole("heading", { name: "Aanmelden" })).toBeInTheDocument();
    expect(screen.getByLabelText("E-mailadres")).toBeInTheDocument();
  });

  it("shows the authenticated shell with the user's name and role once signed in", async () => {
    mockSessionFetch({
      authenticated: true,
      setupRequired: false,
      userId: "11111111-1111-1111-1111-111111111111",
      displayName: "Eigenaar Testpersoon",
      email: "eigenaar@itworx.test",
      workspaceId: "22222222-2222-2222-2222-222222222222",
      role: "Administrator"
    });

    render(<App />);

    expect(await screen.findByRole("button", { name: "Accountmenu" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "ItWorx Knowledge Hub, home" })).toBeInTheDocument();
    expect(screen.getByRole("navigation", { name: "Hoofdnavigatie" })).toBeInTheDocument();
  });

  it("keeps the closed mobile navigation out of the accessibility tree", async () => {
    vi.stubGlobal("matchMedia", vi.fn().mockReturnValue({
      matches: true,
      addEventListener: vi.fn(),
      removeEventListener: vi.fn(),
    }));
    mockSessionFetch({
      authenticated: true,
      setupRequired: false,
      userId: "11111111-1111-1111-1111-111111111111",
      displayName: "Eigenaar Testpersoon",
      email: "eigenaar@itworx.test",
      workspaceId: "22222222-2222-2222-2222-222222222222",
      role: "Administrator"
    });

    render(<App />);

    const openNavigation = await screen.findByRole("button", { name: "Navigatie openen" });
    expect(screen.queryByRole("navigation", { name: "Hoofdnavigatie" })).not.toBeInTheDocument();
    await userEvent.click(openNavigation);
    expect(screen.getByRole("navigation", { name: "Hoofdnavigatie" })).toBeInTheDocument();
  });

  it("resizes and persists the desktop navigation with the keyboard", async () => {
    mockSessionFetch({
      authenticated: true,
      setupRequired: false,
      userId: "11111111-1111-1111-1111-111111111111",
      displayName: "Eigenaar Testpersoon",
      email: "eigenaar@itworx.test",
      workspaceId: "22222222-2222-2222-2222-222222222222",
      role: "Administrator"
    });

    render(<App />);

    const resizer = await screen.findByRole("separator", { name: "Breedte hoofdnavigatie" });
    fireEvent.keyDown(resizer, { key: "ArrowRight" });
    expect(window.localStorage.getItem(
      "itworx.preferences.v1.11111111-1111-1111-1111-111111111111.navigation-width",
    )).toBe("240");
  });

  it("shows a clear API error state when the session cannot be loaded", async () => {
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(new Error("offline")));

    render(<App />);

    expect(await screen.findByRole("alert")).toHaveTextContent("API niet bereikbaar");
  });
});
