import { QueryClient } from "@tanstack/react-query";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Outlet, Route, Routes } from "react-router";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import type { PersonalPageItem } from "../../api/personalNavigation";
import { QueryProvider } from "../../query/QueryProvider";
import KnowledgeRoutePage from "./KnowledgeRoutePage";

const rootPageId = "11111111-1111-1111-1111-111111111111";
const childPageId = "22222222-2222-2222-2222-222222222222";

function json(body: unknown, status = 200, headers: Record<string, string> = {}) {
  return Promise.resolve(Response.json(body, { status, headers }));
}

function pageDetail(id: string, title: string) {
  return {
    id,
    workspaceId: "33333333-3333-3333-3333-333333333333",
    parentPageId: null,
    title,
    slug: title.toLowerCase(),
    markdown: `# ${title}`,
    renderedHtml: `<p>Inhoud van ${title}.</p>`,
    documentType: "WikiPage",
    documentStatus: "Active",
    currentRevisionNumber: 1,
    tags: [],
    breadcrumb: [{ id, title }],
    createdBy: null,
    updatedBy: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    publishedAt: "2026-01-01T00:00:00Z",
    trashedAt: null,
    eTag: `etag-${id}`,
  };
}

function personalItem(pageId: string, title: string, documentType = "WikiPage"): PersonalPageItem {
  return { pageId, parentPageId: null, title, slug: title.toLowerCase(), documentType, at: "2026-10-22T08:00:00Z" };
}

const titles: Record<string, string> = { [rootPageId]: "Overzicht", [childPageId]: "Netwerk" };

type Request = { method: string; url: string; ifMatch: string | null };

/** In-memory stand-in for the personal navigation API (ADR-038) plus the page reads
 * the knowledge area needs. Records every request for assertions. */
function stubServer({
  favoriteReadFailures = 0,
  favoriteConflicts = 0,
  visitFails = false,
  favorites = [] as PersonalPageItem[],
  recent = [] as PersonalPageItem[],
  legacySharedFavorites = [] as string[],
} = {}) {
  const state = { version: favorites.length > 0 ? 1 : 0, favorites: [...favorites], recent: [...recent] };
  let favoriteReads = 0;
  let conflictsLeft = favoriteConflicts;
  const requests: Request[] = [];
  const favoritesBody = () => ({ eTag: String(state.version), items: state.favorites });

  vi.stubGlobal("fetch", vi.fn().mockImplementation((url: string, init?: RequestInit) => {
    const method = init?.method ?? "GET";
    const headers = (init?.headers ?? {}) as Record<string, string>;
    requests.push({ method, url, ifMatch: headers["If-Match"] ?? null });

    if (url === "/api/v1/auth/csrf") return json({ token: "csrf", headerName: "X-CSRF-TOKEN" });
    if (url.startsWith("/api/v1/pages/roots")) {
      return json({
        items: [rootPageId, childPageId].map((id) => ({
          id, parentPageId: null, title: titles[id], slug: titles[id]!.toLowerCase(), documentType: "WikiPage",
          documentStatus: "Active", hasChildren: false, updatedAt: "2026-01-01T00:00:00Z",
        })),
        nextCursor: null,
      });
    }
    if (url === "/api/v1/me/favorites" && method === "GET") {
      favoriteReads += 1;
      if (favoriteReads <= favoriteReadFailures) return json({ title: "Tijdelijk niet beschikbaar" }, 403);
      return json(favoritesBody(), 200, { ETag: `"${state.version}"` });
    }
    const favoriteMatch = /^\/api\/v1\/me\/favorites\/(.+)$/.exec(url);
    if (favoriteMatch) {
      const pageId = favoriteMatch[1]!;
      if (conflictsLeft > 0) {
        conflictsLeft -= 1;
        state.version += 1; // another tab changed the list in the meantime
        return json({ title: "Versieconflict." }, 412);
      }
      if (headers["If-Match"] !== `"${state.version}"`) return json({ title: "Versieconflict." }, 412);
      if (!titles[pageId]) return json({ title: "Niet gevonden" }, 404);
      if (method === "PUT" && !state.favorites.some((item) => item.pageId === pageId)) {
        state.favorites.push(personalItem(pageId, titles[pageId]));
        state.version += 1;
      }
      if (method === "DELETE" && state.favorites.some((item) => item.pageId === pageId)) {
        state.favorites = state.favorites.filter((item) => item.pageId !== pageId);
        state.version += 1;
      }
      return json(favoritesBody(), 200, { ETag: `"${state.version}"` });
    }
    if (url.startsWith("/api/v1/me/recent-pages?")) return json({ items: state.recent });
    const visitMatch = /^\/api\/v1\/me\/recent-pages\/(.+)$/.exec(url);
    if (visitMatch && method === "POST") {
      if (visitFails) return json({ title: "Serverfout" }, 500);
      const pageId = visitMatch[1]!;
      if (!titles[pageId]) return json({ title: "Niet gevonden" }, 404);
      state.recent = [personalItem(pageId, titles[pageId]), ...state.recent.filter((item) => item.pageId !== pageId)];
      return Promise.resolve(new Response(null, { status: 204 }));
    }
    if (url.startsWith("/api/v1/search?")) {
      return json({
        items: legacySharedFavorites.map((id) => ({
          id, parentPageId: null, title: titles[id] ?? "Verdwenen pagina", slug: "x", documentType: "WikiPage",
          documentStatus: "Active", tags: ["favorite"], updatedAt: "2026-01-01T00:00:00Z", snippet: "",
        })),
        nextCursor: null,
      });
    }
    const pageMatch = /^\/api\/v1\/pages\/([^/?]+)$/.exec(url);
    if (pageMatch && method === "GET" && titles[pageMatch[1]!]) return json(pageDetail(pageMatch[1]!, titles[pageMatch[1]!]!));
    if (url.includes("/attachments")) return json({ items: [] });
    if (url.includes("/backlinks")) return json({ items: [] });
    if (url.includes("/revisions")) return json([]);

    throw new Error(`Unexpected fetch: ${method} ${url}`);
  }));

  return { state, requests };
}

function renderAt(path: string, { role = "Editor", userId = "u1" } = {}) {
  const session = { userId, email: "owner@example.test", displayName: "Owner", role };
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  return render(
    <QueryProvider client={client}>
      <MemoryRouter initialEntries={[path]}>
        <Routes>
          <Route element={<Outlet context={{ session }} />}>
            <Route path="/knowledge" element={<KnowledgeRoutePage />} />
            <Route path="/knowledge/:pageId" element={<KnowledgeRoutePage />} />
            <Route path="/knowledge/:pageId/:slug" element={<KnowledgeRoutePage />} />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryProvider>,
  );
}

async function enabledButton(name: string) {
  const button = await screen.findByRole("button", { name });
  await waitFor(() => expect(button).toBeEnabled());
  return button;
}

describe("KnowledgeRoutePage", () => {
  beforeEach(() => window.localStorage.clear());
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("keeps the document tree visible alongside an opened page, instead of replacing it", async () => {
    stubServer();
    renderAt(`/knowledge/${rootPageId}`);

    expect(await screen.findByRole("heading", { name: "Alle kennis" })).toBeInTheDocument();
    expect(await screen.findByRole("heading", { name: "Overzicht", level: 1 })).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Netwerk" })).toBeInTheDocument();
  });

  it.each([["Reader", false], ["Editor", true], ["Administrator", true]] as const)(
    "shows the appropriate library actions to a %s",
    async (role, canCreate) => {
      stubServer();
      renderAt("/knowledge", { role });
      const main = await screen.findByRole("main");
      expect(within(main).getByRole("searchbox", { name: "Zoeken in de kennisbank" })).toBeEnabled();
      expect(within(main).getByRole("link", { name: "Labels" })).toHaveAttribute("href", "/knowledge/labels");
      const create = within(main).queryByRole("link", { name: "Nieuwe pagina" });
      if (canCreate) expect(create).toHaveAttribute("href", "/knowledge/new");
      else expect(create).not.toBeInTheDocument();
      await screen.findByText("Nog geen recente pagina’s");
    },
  );

  it("navigating to a sibling page via the tree keeps the tree mounted (no full remount)", async () => {
    stubServer();
    renderAt(`/knowledge/${rootPageId}`);

    await screen.findByRole("heading", { name: "Overzicht", level: 1 });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Netwerk" }));

    expect(await screen.findByRole("heading", { name: "Netwerk", level: 1 })).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Alle kennis" })).toBeInTheDocument();
  });

  it("hides the tree off-canvas on a mobile viewport until the toggle is used", async () => {
    vi.stubGlobal("innerWidth", 375);
    vi.stubGlobal(
      "matchMedia",
      (query: string) => ({
        matches: query.includes("760px"),
        media: query,
        onchange: null,
        addEventListener: () => undefined,
        removeEventListener: () => undefined,
        addListener: () => undefined,
        removeListener: () => undefined,
        dispatchEvent: () => false,
      }),
    );
    stubServer();
    renderAt(`/knowledge/${rootPageId}`);

    await screen.findByRole("heading", { name: "Overzicht", level: 1 });
    const treePanel = screen.getByLabelText<HTMLDialogElement>("Kennisboom navigatie");
    // jsdom does not implement the dialog top layer. The mobile browser test
    // exercises its actual focus, nested menu and Escape behaviour.
    treePanel.showModal = () => treePanel.setAttribute("open", "");
    treePanel.close = () => treePanel.removeAttribute("open");
    const toggle = screen.getByRole("button", { name: "Kennisboom" });
    expect(toggle).toHaveAttribute("aria-controls", treePanel.id);
    expect(treePanel).not.toHaveAttribute("open");

    const user = userEvent.setup();
    await user.click(toggle);
    expect(treePanel).toHaveAttribute("open");
    await user.click(within(treePanel).getByRole("button", { name: "Kennisboom sluiten" }));
    expect(treePanel).not.toHaveAttribute("open");
    expect(toggle).toHaveAttribute("aria-expanded", "false");
  });

  it("shows the user's own server-side favourites and recent pages on the start page", async () => {
    stubServer({
      favorites: [personalItem(rootPageId, "Favoriete back-uprunbook", "Runbook")],
      recent: [personalItem(childPageId, "Netwerk")],
    });
    renderAt("/knowledge");

    expect(await screen.findByRole("button", { name: /Favoriete back-uprunbook/ })).toBeInTheDocument();
    const recentPanel = (await screen.findByRole("heading", { name: "Recent" })).closest("article")!;
    expect(await within(recentPanel).findByRole("button", { name: /^Netwerk/ })).toBeInTheDocument();
  });

  it("does not present a failed favorites request as an honestly empty list and can retry", async () => {
    stubServer({ favoriteReadFailures: 1, favorites: [personalItem(rootPageId, "Favoriete back-uprunbook", "Runbook")] });
    renderAt("/knowledge");

    expect(await screen.findByRole("alert")).toHaveTextContent("Favorieten konden niet worden geladen");
    expect(screen.queryByText(/Nog geen favorieten/)).not.toBeInTheDocument();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByRole("button", { name: /Favoriete back-uprunbook/ })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("lets a reader add and remove a personal favourite without editing the page", async () => {
    const server = stubServer();
    renderAt(`/knowledge/${rootPageId}`, { role: "Reader" });
    const user = userEvent.setup();

    await user.click(await enabledButton("Aan favorieten toevoegen"));
    expect(await screen.findByRole("status")).toHaveTextContent("Toegevoegd aan je favorieten.");
    await user.click(await enabledButton("Uit favorieten verwijderen"));
    expect(await screen.findByRole("status")).toHaveTextContent("Verwijderd uit je favorieten.");

    const favouriteWrites = server.requests.filter((request) => request.url.startsWith("/api/v1/me/favorites/"));
    expect(favouriteWrites.map((request) => [request.method, request.ifMatch])).toEqual([["PUT", '"0"'], ["DELETE", '"1"']]);
    expect(server.requests.some((request) => request.url.startsWith("/api/v1/pages/") && request.method !== "GET")).toBe(false);
    expect(server.state.favorites).toEqual([]);
  });

  it("lets an editor favourite another page from the tree menu without editing it", async () => {
    const server = stubServer();
    renderAt(`/knowledge/${rootPageId}`);
    const user = userEvent.setup();
    await enabledButton("Aan favorieten toevoegen");

    await user.click(await screen.findByRole("button", { name: "Acties voor Netwerk" }));
    await user.click(await screen.findByRole("menuitem", { name: "Aan favorieten toevoegen" }));

    await waitFor(() => expect(server.state.favorites.map((item) => item.pageId)).toEqual([childPageId]));
    expect(server.requests.some((request) => request.url.startsWith("/api/v1/pages/") && request.method !== "GET")).toBe(false);
  });

  it("re-reads the list once and re-applies the change when another tab changed favourites", async () => {
    const server = stubServer({ favoriteConflicts: 1 });
    renderAt(`/knowledge/${rootPageId}`);
    const user = userEvent.setup();

    await user.click(await enabledButton("Aan favorieten toevoegen"));

    expect(await screen.findByRole("button", { name: "Uit favorieten verwijderen" })).toBeInTheDocument();
    const writes = server.requests.filter((request) => request.url.startsWith("/api/v1/me/favorites/"));
    expect(writes.map((request) => request.ifMatch)).toEqual(['"0"', '"1"']);
    expect(server.state.favorites.map((item) => item.pageId)).toEqual([rootPageId]);
  });

  it("records a visit only after the page loaded, and a failed visit never hides the page", async () => {
    const server = stubServer({ visitFails: true });
    renderAt(`/knowledge/${rootPageId}`);

    expect(await screen.findByRole("heading", { name: "Overzicht", level: 1 })).toBeInTheDocument();
    await waitFor(() => expect(server.requests.some((request) =>
      request.method === "POST" && request.url === `/api/v1/me/recent-pages/${rootPageId}`)).toBe(true));
    expect(screen.queryByText("Pagina kon niet worden geladen")).not.toBeInTheDocument();
    expect(screen.getByText("Inhoud van Overzicht.")).toBeInTheDocument();
  });

  it("takes over shared favourites and this browser's recents only on explicit request", async () => {
    window.localStorage.setItem("itworx.preferences.v1.u1.recent-knowledge", JSON.stringify([
      { id: rootPageId, title: "Overzicht", slug: "overzicht", documentType: "WikiPage", updatedAt: "2026-01-01T00:00:00Z" },
    ]));
    const unavailablePageId = "44444444-4444-4444-4444-444444444444";
    const server = stubServer({ legacySharedFavorites: [childPageId, unavailablePageId] });
    renderAt("/knowledge");

    await screen.findByRole("heading", { name: "Eerdere favorieten en recente pagina’s overnemen" });
    expect(server.requests.some((request) => request.method !== "GET")).toBe(false);
    const user = userEvent.setup();
    await user.click(await enabledButton("Overnemen in mijn lijsten"));

    expect(await screen.findByText(/1 favoriet en 1 recente pagina overgenomen\. 1 pagina was niet meer beschikbaar\./)).toBeInTheDocument();
    expect(server.state.favorites.map((item) => item.pageId)).toEqual([childPageId]);
    expect(server.state.recent.map((item) => item.pageId)).toEqual([rootPageId]);
    expect(window.localStorage.getItem("itworx.preferences.v1.u1.personal-navigation-takeover")).toBe("settled");
    // The old browser list is kept, not deleted.
    expect(window.localStorage.getItem("itworx.preferences.v1.u1.recent-knowledge")).not.toBeNull();
  });

  it("can dismiss the takeover without changing anything", async () => {
    const server = stubServer({ legacySharedFavorites: [childPageId] });
    renderAt("/knowledge");
    const user = userEvent.setup();

    await user.click(await enabledButton("Niet overnemen"));

    expect(screen.queryByRole("heading", { name: /overnemen/ })).not.toBeInTheDocument();
    expect(server.requests.some((request) => request.method !== "GET")).toBe(false);
    expect(window.localStorage.getItem("itworx.preferences.v1.u1.personal-navigation-takeover")).toBe("settled");
  });
});
