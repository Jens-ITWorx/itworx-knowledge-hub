import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryProvider } from "../../query/QueryProvider";
import { createQueryClient } from "../../query/queryClient";
import SearchRoutePage from "./SearchRoutePage";

function response(body: unknown) {
  return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body) });
}

function renderSearch(url: string) {
  const client = createQueryClient();
  client.setDefaultOptions({ queries: { retry: false } });
  return render(<QueryProvider client={client}><MemoryRouter initialEntries={[url]}><Routes><Route path="/search" element={<SearchRoutePage />} /></Routes></MemoryRouter></QueryProvider>);
}

describe("unified search", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("groups real server results and keeps exact authorized counts while loading the next page", async () => {
    const fetchMock = vi.fn().mockImplementation((url: string) => {
      const second = url.includes("cursor=after-one");
      return response({
        counts: { knowledge: 1, projects: 1, services: 0, runbooks: 0, decisions: 0, total: 2 },
        nextCursor: second ? null : "after-one",
        items: second
          ? [{ kind: "projects", id: "project-1", title: "PostgreSQL migratie", summary: "Plan", snippet: "", updatedAt: "2026-10-02T00:00:00Z", href: "/projects/project-1" }]
          : [{ kind: "knowledge", id: "page-1", title: "PostgreSQL herstel", summary: "", snippet: "Procedure", updatedAt: "2026-10-02T00:00:00Z", href: "/knowledge/page-1" }],
      });
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    renderSearch("/search?q=PostgreSQL");
    expect(await screen.findByRole("link", { name: /PostgreSQL herstel/ })).toHaveAttribute("href", "/knowledge/page-1");
    expect(screen.getByRole("status")).toHaveTextContent("2 resultaten");
    await user.click(screen.getByRole("button", { name: "Meer laden" }));
    expect(await screen.findByRole("link", { name: /PostgreSQL migratie/ })).toHaveAttribute("href", "/projects/project-1");
    expect(screen.getByRole("link", { name: /PostgreSQL herstel/ })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("cursor=after-one"), expect.anything());
  });

  it("applies the domain filter to the server request", async () => {
    const fetchMock = vi.fn().mockImplementation(() => response({
      counts: { knowledge: 0, projects: 0, services: 1, runbooks: 0, decisions: 0, total: 1 },
      nextCursor: null,
      items: [{ kind: "services", id: "service-1", title: "Postgres service", summary: "", snippet: "", updatedAt: "2026-10-02T00:00:00Z", href: "/infrastructure/services/service-1" }],
    }));
    vi.stubGlobal("fetch", fetchMock);
    renderSearch("/search?q=postgres&kind=services");
    expect(await screen.findByRole("link", { name: /Postgres service/ })).toHaveAttribute("href", "/infrastructure/services/service-1");
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("kind=services"), expect.anything()));
  });

  it("searches by label alone and sends changed labels to the server", async () => {
    const fetchMock = vi.fn().mockImplementation(() => response({
      counts: { knowledge: 0, projects: 0, services: 0, runbooks: 0, decisions: 0, total: 0 },
      nextCursor: null, items: [],
    }));
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    renderSearch("/search?tag=course");
    expect(await screen.findByRole("region", { name: "Zoekresultaten" })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("tag=course"), expect.anything());
    await user.clear(screen.getByLabelText("Label"));
    await user.type(screen.getByLabelText("Label"), "all");
    await user.click(screen.getByRole("button", { name: "Zoekopdracht uitvoeren" }));
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("tag=all"), expect.anything()));
  });

  it("shows each knowledge result's location and safely marks matches next to the summary", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => response({
      counts: { knowledge: 3, projects: 0, services: 0, runbooks: 0, decisions: 0, total: 3 },
      nextCursor: null,
      items: [
        { kind: "knowledge", id: "a", title: "Overzicht vlan", summary: "", snippet: "De **vlan** op school", updatedAt: "2026-10-02T00:00:00Z", href: "/knowledge/a", path: ["School", "Netwerken"], pathTruncated: false },
        { kind: "knowledge", id: "b", title: "Overzicht vlan", summary: "Thuisnetwerk", snippet: "Thuis **vlan** <script>alert(1)</script> **x**", updatedAt: "2026-10-01T00:00:00Z", href: "/knowledge/b", path: ["Tussenlaag"], pathTruncated: true },
        { kind: "knowledge", id: "c", title: "Vlan", summary: "", snippet: "", updatedAt: "2026-10-01T00:00:00Z", href: "/knowledge/c", path: [], pathTruncated: false },
      ],
    })));
    renderSearch("/search?q=vlan");

    const school = await screen.findByRole("link", { name: /Locatie: School \/ Netwerken\s*Overzicht vlan/ });
    const home = screen.getByRole("link", { name: /Locatie: … \/ Tussenlaag\s*Overzicht vlan/ });
    expect(school).toHaveAttribute("href", "/knowledge/a");
    expect(home).toHaveAttribute("href", "/knowledge/b");
    // The summary does not hide the matching snippet any more.
    expect(home).toHaveTextContent("Thuisnetwerk");
    expect([...home.querySelectorAll("mark")].map((mark) => mark.textContent)).toEqual(["vlan", "x"]);
    expect(home).toHaveTextContent("<script>alert(1)</script>");
    expect(document.querySelector("script")).toBeNull();
    expect(screen.getByRole("link", { name: /^Vlan$/ })).toHaveAttribute("href", "/knowledge/c");
  });
});
