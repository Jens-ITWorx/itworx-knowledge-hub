import { act, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { SearchPage } from "./SearchPage";

function jsonResponse(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body)
  });
}

function result(id: string, title: string) {
  return {
    id,
    parentPageId: null,
    title,
    slug: title.toLocaleLowerCase("nl-BE").replaceAll(" ", "-"),
    documentType: "Runbook",
    documentStatus: "Active",
    tags: [],
    updatedAt: "2026-01-01T00:00:00Z",
    snippet: "",
  };
}

describe("SearchPage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("searches and renders results with a safely highlighted snippet", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      expect(input).toContain("q=runbook");
      return jsonResponse({
        items: [
          {
            id: "11111111-1111-1111-1111-111111111111",
            parentPageId: null,
            title: "Back-uprunbook",
            slug: "back-uprunbook",
            documentType: "Runbook",
            documentStatus: "Active",
            tags: ["source:canvas", "course:zc0026"],
            updatedAt: "2026-01-01T00:00:00Z",
            snippet: "Stappen om een **back-up** te herstellen <script>."
          }
        ],
        nextCursor: null
      });
    });
    vi.stubGlobal("fetch", fetchMock);

    const onNavigate = vi.fn();
    const user = userEvent.setup();

    render(<SearchPage onNavigate={onNavigate} />);

    await user.type(screen.getByLabelText("Zoekterm"), "runbook");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));

    expect(await screen.findByText("Back-uprunbook")).toBeInTheDocument();
    expect(screen.getByText("Bronarchief")).toBeInTheDocument();
    expect(screen.getByText("ZC0026")).toBeInTheDocument();

    // The snippet's own literal "<script>" text must never become a real element —
    // only the safe **-wrapped highlight becomes <strong>.
    expect(document.querySelector("script")).toBeNull();
    const snippet = document.querySelector(".search-result-snippet");
    expect(snippet?.querySelector("strong")).toHaveTextContent("back-up");
    expect(snippet?.textContent).toContain("<script>");

    await user.click(screen.getByRole("button", { name: /Back-uprunbook/ }));
    expect(onNavigate).toHaveBeenCalledWith("11111111-1111-1111-1111-111111111111");
  });

  it("shows an empty state when there are no results", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => jsonResponse({ items: [], nextCursor: null })));
    const user = userEvent.setup();

    render(<SearchPage onNavigate={vi.fn()} />);

    await user.type(screen.getByLabelText("Zoekterm"), "niets");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));

    expect(await screen.findByText("Geen resultaten gevonden.")).toBeInTheDocument();
  });

  it("appends a cursor page without replacing the results already on screen", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) =>
      jsonResponse(
        input.includes("cursor=cursor-2")
          ? { items: [result("page-2", "Tweede resultaat")], nextCursor: null }
          : { items: [result("page-1", "Eerste resultaat")], nextCursor: "cursor-2" },
      ),
    );
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<SearchPage onNavigate={vi.fn()} />);
    await user.type(screen.getByLabelText("Zoekterm"), "runbook");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));
    await screen.findByText("Eerste resultaat");

    await user.click(screen.getByRole("button", { name: "Meer laden" }));

    expect(await screen.findByText("Tweede resultaat")).toBeInTheDocument();
    expect(screen.getByText("Eerste resultaat")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("cursor=cursor-2"), expect.anything());
  });

  it("keeps current results visible when a cursor page fails and can retry", async () => {
    let cursorAttempts = 0;
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (!input.includes("cursor=cursor-2")) {
          return jsonResponse({ items: [result("page-1", "Bewaard resultaat")], nextCursor: "cursor-2" });
        }
        cursorAttempts += 1;
        return cursorAttempts === 1
          ? Promise.reject(new Error("tijdelijke storing"))
          : jsonResponse({ items: [result("page-2", "Hersteld resultaat")], nextCursor: null });
      }),
    );
    const user = userEvent.setup();

    render(<SearchPage onNavigate={vi.fn()} />);
    await user.type(screen.getByLabelText("Zoekterm"), "runbook");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));
    await screen.findByText("Bewaard resultaat");
    await user.click(screen.getByRole("button", { name: "Meer laden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("huidige resultaten blijven zichtbaar");
    expect(screen.getByText("Bewaard resultaat")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByText("Hersteld resultaat")).toBeInTheDocument();
    expect(screen.getByText("Bewaard resultaat")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("keeps cursor criteria stable and ignores a late page after a newer search", async () => {
    type JsonResponse = Awaited<ReturnType<typeof jsonResponse>>;
    let resolveCursor!: (response: JsonResponse) => void;
    const cursorResponse = new Promise<JsonResponse>((resolve) => {
      resolveCursor = resolve;
    });
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("cursor=cursor-2")) return cursorResponse;
      if (input.includes("q=beta")) {
        return jsonResponse({ items: [result("beta", "Nieuw resultaat")], nextCursor: null });
      }
      return jsonResponse({ items: [result("alpha", "Oud resultaat")], nextCursor: "cursor-2" });
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<SearchPage onNavigate={vi.fn()} />);
    const queryInput = screen.getByLabelText("Zoekterm");
    await user.type(queryInput, "alpha");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));
    await screen.findByText("Oud resultaat");

    await user.clear(queryInput);
    await user.type(queryInput, "beta");
    await user.click(screen.getByRole("button", { name: "Meer laden" }));
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringMatching(/q=alpha.*cursor=cursor-2/),
      expect.anything(),
    );
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));
    expect(await screen.findByText("Nieuw resultaat")).toBeInTheDocument();

    await act(async () => {
      resolveCursor(await jsonResponse({ items: [result("stale", "Verouderd resultaat")], nextCursor: null }));
    });

    expect(screen.getByText("Nieuw resultaat")).toBeInTheDocument();
    expect(screen.queryByText("Verouderd resultaat")).not.toBeInTheDocument();
    expect(screen.queryByText("Oud resultaat")).not.toBeInTheDocument();
  });
});
