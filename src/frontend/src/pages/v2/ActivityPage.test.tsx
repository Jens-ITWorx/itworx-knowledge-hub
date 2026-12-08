import { QueryProvider } from "../../query/QueryProvider";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import ActivityPage from "./ActivityPage";

describe("ActivityPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("renders server audit records and filters without fabricated events", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue({
        ok: true,
        status: 200,
        headers: new Headers({ "content-type": "application/json" }),
        json: () =>
          Promise.resolve({
            items: [
              {
                id: 2,
                actorKind: "User",
                actorId: "user-1",
                source: "web",
                action: "page.created",
                targetType: "page",
                targetId: "page-1",
                summary: "Pagina 'Herstel' aangemaakt.",
                occurredAt: "2026-08-02T01:00:00Z",
              },
              {
                id: 1,
                actorKind: "ServiceAccount",
                actorId: null,
                source: "service-token",
                action: "inventory.synchronized",
                targetType: "inventory-snapshot",
                targetId: "snapshot-1",
                summary: "Inventaris gesynchroniseerd.",
                occurredAt: "2026-08-02T00:00:00Z",
              },
            ],
          }),
      }),
    );
    const user = userEvent.setup();
    render(<QueryProvider><ActivityPage /></QueryProvider>);

    expect(
      await screen.findByText("Pagina 'Herstel' aangemaakt."),
    ).toBeInTheDocument();
    expect(
      screen.getByText("Inventaris gesynchroniseerd."),
    ).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Inventaris" }));
    expect(
      screen.queryByText("Pagina 'Herstel' aangemaakt."),
    ).not.toBeInTheDocument();
    expect(
      screen.getByText("Inventaris gesynchroniseerd."),
    ).toBeInTheDocument();
  });
});
