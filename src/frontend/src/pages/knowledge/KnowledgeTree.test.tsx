import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { KnowledgeTree } from "./KnowledgeTree";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

function stubTreeFetch() {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockImplementation((input: string) => {
      const url = input;

      if (url.includes("/api/v1/pages/roots")) {
        return jsonResponse({
          items: [
            {
              id: "11111111-1111-1111-1111-111111111111",
              parentPageId: null,
              title: "Overzicht",
              slug: "overzicht",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: true,
              updatedAt: "2026-01-01T00:00:00Z"
            }
          ],
          nextCursor: null
        });
      }

      if (url.includes("/api/v1/pages/11111111-1111-1111-1111-111111111111/children")) {
        return jsonResponse({
          items: [
            {
              id: "22222222-2222-2222-2222-222222222222",
              parentPageId: "11111111-1111-1111-1111-111111111111",
              title: "Subpagina",
              slug: "subpagina",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: false,
              updatedAt: "2026-01-01T00:00:00Z"
            }
          ],
          nextCursor: null
        });
      }

      throw new Error(`Unexpected fetch: ${url}`);
    })
  );
}

describe("KnowledgeTree", () => {
  it("refreshes opened branches after a move without collapsing them", async () => {
    let moved = false;
    const item = (id: string, title: string, parentPageId: string | null, hasChildren = false) => ({
      id, title, parentPageId, hasChildren, slug: id, documentType: "WikiPage", documentStatus: "Active", updatedAt: "2026-01-01T00:00:00Z"
    });
    vi.stubGlobal("fetch", vi.fn().mockImplementation((url: string) => {
      if (url.includes("/roots")) return jsonResponse({ items: [item("a", "Tak A", null, true), item("b", "Tak B", null, true)], nextCursor: null });
      const parent = url.includes("/a/children") ? "a" : "b";
      return jsonResponse({ items: parent === (moved ? "b" : "a") ? [item("child", moved ? "Verplaatst kind" : "Oud kind", parent)] : [], nextCursor: null });
    }));
    const props = { selectedPageId: null, onSelect: vi.fn() };
    const { rerender } = render(<KnowledgeTree {...props} refreshToken={0} />);
    const user = userEvent.setup();
    await user.click(await screen.findByRole("button", { name: "Tak A uitklappen" }));
    await user.click(screen.getByRole("button", { name: "Tak B uitklappen" }));
    await screen.findByRole("button", { name: "Oud kind" });
    moved = true;
    rerender(<KnowledgeTree {...props} refreshToken={1} />);
    await screen.findByRole("button", { name: "Verplaatst kind" });
    await waitFor(() => expect(screen.queryByRole("button", { name: "Oud kind" })).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: "Tak A inklappen" })).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("button", { name: "Tak B inklappen" })).toHaveAttribute("aria-expanded", "true");
  });

  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("loads the root pages and lazily loads a branch's children when expanded", async () => {
    stubTreeFetch();
    const user = userEvent.setup();
    const onSelect = vi.fn();

    render(<KnowledgeTree selectedPageId={null} onSelect={onSelect} refreshToken={0} />);

    expect(await screen.findByRole("button", { name: "Overzicht" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Subpagina" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Overzicht uitklappen" }));

    expect(await screen.findByRole("button", { name: "Subpagina" })).toBeInTheDocument();
  });

  it("marks the selected page as the current page", async () => {
    stubTreeFetch();

    render(
      <KnowledgeTree
        selectedPageId="11111111-1111-1111-1111-111111111111"
        onSelect={vi.fn()}
        refreshToken={0}
      />
    );

    const item = await screen.findByRole("button", { name: "Overzicht" });
    expect(item).toHaveAttribute("aria-current", "page");
  });

  it("shows an accessible error state when the tree cannot be loaded", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({ ok: false, status: 500, headers: new Headers(), json: () => Promise.resolve({}) }));

    render(<KnowledgeTree selectedPageId={null} onSelect={vi.fn()} refreshToken={0} />);

    expect(await screen.findByRole("alert")).toHaveTextContent("Kennisboom kon niet worden geladen.");
  });

  // A large root-level tree (docs/27-acceptance-matrix.md, M2-A07) must remain fully
  // reachable — this reproduces the real defect found via a Playwright run where a
  // page created past the first page of results never appeared in the tree at all.
  it("loads additional root pages via the load-more control instead of truncating the tree", async () => {
    const user = userEvent.setup();
    const onSelect = vi.fn();

    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input.includes("cursor=next-page")) {
          return jsonResponse({
            items: [
              {
                id: "33333333-3333-3333-3333-333333333333",
                parentPageId: null,
                title: "Later toegevoegde pagina",
                slug: "later-toegevoegd",
                documentType: "WikiPage",
                documentStatus: "Active",
                hasChildren: false,
                updatedAt: "2026-01-01T00:00:00Z"
              }
            ],
            nextCursor: null
          });
        }

        if (input.includes("/api/v1/pages/roots")) {
          return jsonResponse({
            items: [
              {
                id: "11111111-1111-1111-1111-111111111111",
                parentPageId: null,
                title: "Overzicht",
                slug: "overzicht",
                documentType: "WikiPage",
                documentStatus: "Active",
                hasChildren: false,
                updatedAt: "2026-01-01T00:00:00Z"
              }
            ],
            nextCursor: "next-page"
          });
        }

        throw new Error(`Unexpected fetch: ${input}`);
      })
    );

    render(<KnowledgeTree selectedPageId={null} onSelect={onSelect} refreshToken={0} />);

    expect(await screen.findByRole("button", { name: "Overzicht" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Later toegevoegde pagina" })).not.toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Meer hoofdpagina's laden" }));

    expect(await screen.findByRole("button", { name: "Later toegevoegde pagina" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Meer hoofdpagina's laden" })).not.toBeInTheDocument();
  });

  it("labels branch pagination with its parent and appends the next group of children", async () => {
    const rootId = "11111111-1111-1111-1111-111111111111";
    const user = userEvent.setup();

    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input.includes(`/api/v1/pages/${rootId}/children?limit=100&cursor=child-cursor`)) {
          return jsonResponse({
            items: [{
              id: "33333333-3333-3333-3333-333333333333",
              parentPageId: rootId,
              title: "Latere subpagina",
              slug: "latere-subpagina",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: false,
              updatedAt: "2026-01-01T00:00:00Z",
            }],
            nextCursor: null,
          });
        }
        if (input.includes(`/api/v1/pages/${rootId}/children?limit=100`)) {
          return jsonResponse({
            items: [{
              id: "22222222-2222-2222-2222-222222222222",
              parentPageId: rootId,
              title: "Eerste subpagina",
              slug: "eerste-subpagina",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: false,
              updatedAt: "2026-01-01T00:00:00Z",
            }],
            nextCursor: "child-cursor",
          });
        }
        if (input.includes("/api/v1/pages/roots")) {
          return jsonResponse({
            items: [{
              id: rootId,
              parentPageId: null,
              title: "Overzicht",
              slug: "overzicht",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: true,
              updatedAt: "2026-01-01T00:00:00Z",
            }],
            nextCursor: null,
          });
        }
        throw new Error(`Unexpected fetch: ${input}`);
      }),
    );

    render(<KnowledgeTree selectedPageId={null} onSelect={vi.fn()} refreshToken={0} />);
    await user.click(await screen.findByRole("button", { name: "Overzicht uitklappen" }));
    expect(await screen.findByRole("button", { name: "Eerste subpagina" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Meer subpagina's van Overzicht laden" }));

    expect(await screen.findByRole("button", { name: "Latere subpagina" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Eerste subpagina" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Meer subpagina's van Overzicht laden" })).not.toBeInTheDocument();
  });

  it("keeps the current root tree available when loading a later page fails and can retry", async () => {
    const user = userEvent.setup();
    let cursorAttempts = 0;
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input.includes("cursor=next-page")) {
          cursorAttempts += 1;
          return cursorAttempts === 1
            ? Promise.reject(new Error("tijdelijke storing"))
            : jsonResponse({
                items: [{
                  id: "33333333-3333-3333-3333-333333333333",
                  parentPageId: null,
                  title: "Herstelde hoofdpagina",
                  slug: "herstelde-hoofdpagina",
                  documentType: "WikiPage",
                  documentStatus: "Active",
                  hasChildren: false,
                  updatedAt: "2026-01-01T00:00:00Z",
                }],
                nextCursor: null,
              });
        }
        return jsonResponse({
          items: [{
            id: "11111111-1111-1111-1111-111111111111",
            parentPageId: null,
            title: "Bewaarde hoofdpagina",
            slug: "bewaarde-hoofdpagina",
            documentType: "WikiPage",
            documentStatus: "Active",
            hasChildren: false,
            updatedAt: "2026-01-01T00:00:00Z",
          }],
          nextCursor: "next-page",
        });
      }),
    );

    render(<KnowledgeTree selectedPageId={null} onSelect={vi.fn()} refreshToken={0} />);
    await screen.findByRole("button", { name: "Bewaarde hoofdpagina" });
    await user.click(screen.getByRole("button", { name: "Meer hoofdpagina's laden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("huidige kennisboom blijft beschikbaar");
    expect(screen.getByRole("button", { name: "Bewaarde hoofdpagina" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Hoofdpagina's opnieuw laden" }));

    expect(await screen.findByRole("button", { name: "Herstelde hoofdpagina" })).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Bewaarde hoofdpagina" })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("offers keyboard-accessible tree actions and reorders with the current ETag", async () => {
    const firstId = "11111111-1111-1111-1111-111111111111";
    const secondId = "22222222-2222-2222-2222-222222222222";
    const onChanged = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/pages/roots?limit=100") return jsonResponse({ items: [
        { id: firstId, parentPageId: null, title: "Eerste", slug: "eerste", documentType: "WikiPage", documentStatus: "Active", hasChildren: false, updatedAt: "2026-01-01T00:00:00Z" },
        { id: secondId, parentPageId: null, title: "Tweede", slug: "tweede", documentType: "WikiPage", documentStatus: "Active", hasChildren: false, updatedAt: "2026-01-01T00:00:00Z" },
      ], nextCursor: null });
      if (input === `/api/v1/pages/${firstId}` && !init?.method) return jsonResponse({ id: firstId, parentPageId: null, title: "Eerste", markdown: "# Eerste", documentType: "WikiPage", documentStatus: "Active", tags: [], eTag: "tree-etag" });
      if (input === `/api/v1/pages/${firstId}/move`) {
        expect((init?.headers as Record<string, string>)["If-Match"]).toBe('"tree-etag"');
        expect(JSON.parse(init?.body as string)).toEqual({ newParentPageId: null, afterSiblingId: secondId });
        return jsonResponse({});
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(<KnowledgeTree selectedPageId={null} onSelect={vi.fn()} refreshToken={0} canEdit onChanged={onChanged} />);

    await user.click(await screen.findByRole("button", { name: "Acties voor Eerste" }));
    await user.click(screen.getByRole("menuitem", { name: "Eén positie omlaag" }));

    expect(onChanged).toHaveBeenCalledOnce();
  });
});
