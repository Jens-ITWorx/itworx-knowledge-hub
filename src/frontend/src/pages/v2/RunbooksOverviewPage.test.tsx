import { QueryProvider } from "../../query/QueryProvider";
import { render, screen } from "@testing-library/react";
import { MemoryRouter, Outlet, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import RunbooksOverviewPage from "./RunbooksOverviewPage";

function renderWithSession() {
  const session = { userId: "u1", email: "owner@example.test", displayName: "Owner", role: "Administrator" };
  return render(
    <QueryProvider><MemoryRouter initialEntries={["/runbooks"]}>
      <Routes>
        <Route element={<Outlet context={{ session }} />}>
          <Route path="/runbooks" element={<RunbooksOverviewPage />} />
        </Route>
      </Routes>
    </MemoryRouter></QueryProvider>,
  );
}

describe("RunbooksOverviewPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows the risk level translated to Dutch, not the raw English enum value", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      headers: new Headers({ "content-type": "application/json" }),
      json: () => Promise.resolve({
        items: [{
          id: "r1", pageId: "p1", title: "Wekelijkse back-uprestoretest", riskLevel: "Medium",
          status: "Draft", isStale: false, lastValidatedAt: null, updatedAt: "2026-08-01T00:00:00Z",
        }],
        nextCursor: null,
      }),
    }));

    renderWithSession();

    expect(await screen.findByText("Gemiddeld risico")).toBeInTheDocument();
    expect(screen.queryByText(/^Medium risk$/)).not.toBeInTheDocument();
    expect(screen.queryByText("Medium risico")).not.toBeInTheDocument();
  });
});
