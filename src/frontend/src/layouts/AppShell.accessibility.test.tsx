import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, describe, expect, it } from "vitest";
import type { SessionResponse } from "../api/types";
import { SessionContext } from "../auth/session-context";
import { TooltipProvider } from "../components/Tooltip";
import { PreferencesProvider } from "../preferences/PreferencesContext";
import { AppShell } from "./AppShell";

const session: SessionResponse = {
  authenticated: true,
  setupRequired: false,
  userId: "context-resizer-user",
  displayName: "Beheerder",
  email: "beheerder@example.test",
  workspaceId: "workspace-1",
  role: "Editor",
};

describe("AppShell context panel resizing accessibility", () => {
  afterEach(() => {
    window.localStorage.clear();
  });

  it("exposes a labelled separator with its bounds and current width inside the context landmark", async () => {
    window.localStorage.setItem(
      `itworx.preferences.v1.${session.userId}.context-open`,
      "true",
    );
    const user = userEvent.setup();

    render(
      <MemoryRouter initialEntries={["/"]}>
        <SessionContext.Provider
          value={{ state: { kind: "ready", session }, refresh: () => Promise.resolve() }}
        >
          <PreferencesProvider storageScope={session.userId!}>
            <TooltipProvider>
              <Routes>
                <Route element={<AppShell session={session} />}>
                  <Route index element={<main><h1>Werkruimte</h1></main>} />
                </Route>
              </Routes>
            </TooltipProvider>
          </PreferencesProvider>
        </SessionContext.Provider>
      </MemoryRouter>,
    );

    const context = screen.getByRole("complementary", { name: "Context" });
    const resizer = within(context).getByRole("separator", {
      name: "Breedte contextpaneel",
    });

    expect(resizer).toHaveAttribute("aria-controls", "context-panel");
    expect(resizer).toHaveAttribute("aria-orientation", "vertical");
    expect(resizer).toHaveAttribute("aria-valuemin", "256");
    expect(resizer).toHaveAttribute("aria-valuemax", "440");
    expect(resizer).toHaveAttribute("aria-valuenow", "304");
    expect(resizer).toHaveAttribute("aria-valuetext", "304 pixels");

    resizer.focus();
    await user.keyboard("{ArrowLeft}");

    expect(resizer).toHaveAttribute("aria-valuenow", "320");
    expect(resizer).toHaveAttribute("aria-valuetext", "320 pixels");
  });
});
