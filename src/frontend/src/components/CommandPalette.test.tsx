import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter, useLocation } from "react-router";
import { CommandPalette } from "./CommandPalette";

function LocationProbe() {
  const location = useLocation();
  return <output aria-label="Huidig pad">{location.pathname}</output>;
}

describe("CommandPalette", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("shows fixed navigation destinations without any query", async () => {
    vi.stubGlobal("fetch", vi.fn());
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <CommandPalette isAdministrator={false} />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole("button", { name: "Opdrachten en zoeken openen" }));
    expect(await screen.findByRole("option", { name: /Projecten/ })).toBeInTheDocument();
    expect(screen.getByRole("region", { name: "Opdrachtresultaten" })).toHaveAttribute("tabindex", "0");
    // A non-Administrator never sees the Beheer destination, matching the server-side
    // /admin route guard rather than only hiding it client-side.
    expect(screen.queryByRole("option", { name: /^Beheer/ })).not.toBeInTheDocument();
  });

  it("searches real knowledge content, not just the fixed destination list", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (typeof input === "string" && input.startsWith("/api/v1/unified-search")) {
        return Promise.resolve({
          ok: true,
          status: 200,
          headers: new Headers({ "content-type": "application/json" }),
          json: () =>
            Promise.resolve({
              items: [
                {
                  id: "page-1",
                  kind: "knowledge",
                  href: "/knowledge/page-1/postgresql-back-upprocedure",
                  summary: "",
                  title: "PostgreSQL back-upprocedure",
                  updatedAt: "2026-08-02T00:00:00Z",
                  snippet: "",
                },
              ],
              nextCursor: null,
            }),
        });
      }
      return Promise.resolve({ ok: true, status: 200, headers: new Headers(), json: () => Promise.resolve({ items: [], nextCursor: null }) });
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <CommandPalette isAdministrator={true} />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole("button", { name: "Opdrachten en zoeken openen" }));
    await user.type(screen.getByLabelText("Zoeken en opdrachten"), "PostgreSQL");

    expect(await screen.findByRole("option", { name: /PostgreSQL back-upprocedure/ })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining("/api/v1/unified-search?q=PostgreSQL"),
      expect.anything(),
    );
  });

  it("shows no results message when neither destinations nor knowledge content match", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockResolvedValue({
        ok: true,
        status: 200,
        headers: new Headers({ "content-type": "application/json" }),
        json: () => Promise.resolve({ items: [], nextCursor: null }),
      }),
    );
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <CommandPalette isAdministrator={false} />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole("button", { name: "Opdrachten en zoeken openen" }));
    await user.type(screen.getByLabelText("Zoeken en opdrachten"), "zzzz-geen-overeenkomst");

    expect(screen.getByRole("status")).toHaveTextContent("Zoeken");
    expect(screen.queryByText("Geen overeenkomsten.")).not.toBeInTheDocument();
    expect(await screen.findByText("Geen overeenkomsten.")).toBeInTheDocument();
  });

  it("moves the active option with arrow keys and opens it with Enter", async () => {
    vi.stubGlobal("fetch", vi.fn());
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <CommandPalette isAdministrator={false} />
        <LocationProbe />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole("button", { name: "Opdrachten en zoeken openen" }));
    const input = screen.getByLabelText("Zoeken en opdrachten");
    expect(screen.getByRole("option", { name: /^Home/ })).toHaveAttribute("aria-selected", "true");

    await user.type(input, "{ArrowDown}{Enter}");

    expect(screen.getByLabelText("Huidig pad")).toHaveTextContent("/infrastructure");
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("distinguishes a failed knowledge search from a real empty result and offers retry", async () => {
    const fetchMock = vi.fn().mockRejectedValue(new Error("zoekdienst onbeschikbaar"));
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <CommandPalette isAdministrator={false} />
      </MemoryRouter>,
    );

    await user.click(screen.getByRole("button", { name: "Opdrachten en zoeken openen" }));
    await user.type(screen.getByLabelText("Zoeken en opdrachten"), "zzzz-storing");

    expect(await screen.findByRole("alert")).toHaveTextContent("Zoeken is tijdelijk niet beschikbaar");
    expect(screen.queryByText("Geen overeenkomsten.")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(2));
  });
});
