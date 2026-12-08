import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { Backlinks } from "./Backlinks";

function jsonResponse(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body)
  });
}

describe("Backlinks", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("lazily loads and lists the pages that link here once expanded", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() =>
        jsonResponse({
          items: [{ id: "11111111-1111-1111-1111-111111111111", title: "Bronpagina", slug: "bronpagina", documentType: "WikiPage" }]
        })
      )
    );

    const onNavigate = vi.fn();
    const user = userEvent.setup();

    render(<Backlinks pageId="22222222-2222-2222-2222-222222222222" onNavigate={onNavigate} />);

    expect(screen.getByText("Pagina's die hierheen linken")).toBeInTheDocument();
    // Not fetched until expanded.
    expect(fetch).not.toHaveBeenCalled();

    await user.click(screen.getByText("Pagina's die hierheen linken"));

    expect(await screen.findByRole("button", { name: "Bronpagina" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Bronpagina" }));
    expect(onNavigate).toHaveBeenCalledWith("11111111-1111-1111-1111-111111111111");
  });

  it("shows an empty state when no page links here", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => jsonResponse({ items: [] })));
    const user = userEvent.setup();

    render(<Backlinks pageId="22222222-2222-2222-2222-222222222222" onNavigate={vi.fn()} />);

    await user.click(screen.getByText("Pagina's die hierheen linken"));

    expect(await screen.findByText("Geen pagina's linken hierheen.")).toBeInTheDocument();
  });
});
