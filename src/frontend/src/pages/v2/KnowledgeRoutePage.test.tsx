import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Outlet, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import KnowledgeRoutePage from "./KnowledgeRoutePage";

const rootPageId = "11111111-1111-1111-1111-111111111111";
const childPageId = "22222222-2222-2222-2222-222222222222";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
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

function stubFetch({ favoriteFailures = 0 }: { favoriteFailures?: number } = {}) {
  let favoriteAttempts = 0;
  vi.stubGlobal(
    "fetch",
    vi.fn().mockImplementation((input: string) => {
      const url = input;

      if (url.includes("/api/v1/pages/roots")) {
        return jsonResponse({
          items: [
            {
              id: rootPageId,
              parentPageId: null,
              title: "Overzicht",
              slug: "overzicht",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: false,
              updatedAt: "2026-01-01T00:00:00Z",
            },
            {
              id: childPageId,
              parentPageId: null,
              title: "Netwerk",
              slug: "netwerk",
              documentType: "WikiPage",
              documentStatus: "Active",
              hasChildren: false,
              updatedAt: "2026-01-01T00:00:00Z",
            },
          ],
          nextCursor: null,
        });
      }
      if (url.includes("/api/v1/search?q=&tag=favorite")) {
        favoriteAttempts += 1;
        if (favoriteAttempts <= favoriteFailures) return Promise.reject(new Error("favorieten onbereikbaar"));
        return jsonResponse({
          items: [{
            id: rootPageId,
            parentPageId: null,
            title: "Favoriete back-uprunbook",
            slug: "favoriete-back-uprunbook",
            documentType: "Runbook",
            documentStatus: "Active",
            tags: ["favorite"],
            updatedAt: "2026-01-01T00:00:00Z",
            snippet: "",
          }],
          nextCursor: null,
        });
      }
      if (url === `/api/v1/pages/${rootPageId}`) {
        return jsonResponse(pageDetail(rootPageId, "Overzicht"));
      }
      if (url === `/api/v1/pages/${childPageId}`) {
        return jsonResponse(pageDetail(childPageId, "Netwerk"));
      }
      if (url.includes("/attachments")) return jsonResponse({ items: [] });
      if (url.includes("/backlinks")) return jsonResponse({ items: [] });
      if (url.includes("/revisions")) return jsonResponse([]);

      throw new Error(`Unexpected fetch: ${url}`);
    }),
  );
}

function renderAt(path: string) {
  const session = { userId: "u1", email: "owner@example.test", displayName: "Owner", role: "Editor" };
  return render(
    <MemoryRouter initialEntries={[path]}>
      <Routes>
        <Route element={<Outlet context={{ session }} />}>
          <Route path="/knowledge" element={<KnowledgeRoutePage />} />
          <Route path="/knowledge/:pageId" element={<KnowledgeRoutePage />} />
        </Route>
      </Routes>
    </MemoryRouter>,
  );
}

describe("KnowledgeRoutePage", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("keeps the document tree visible alongside an opened page, instead of replacing it", async () => {
    stubFetch();
    renderAt(`/knowledge/${rootPageId}`);

    // The regression this proves: previously, opening any page unmounted the tree
    // entirely (KnowledgeRoutePage rendered only <PageViewPage>). Both the tree's
    // "Alle kennis" heading and the opened page's own <h1> must be present at once.
    expect(await screen.findByRole("heading", { name: "Alle kennis" })).toBeInTheDocument();
    expect(await screen.findByRole("heading", { name: "Overzicht", level: 1 })).toBeInTheDocument();
    expect(await screen.findByRole("button", { name: "Netwerk" })).toBeInTheDocument();
  });

  it("navigating to a sibling page via the tree keeps the tree mounted (no full remount)", async () => {
    stubFetch();
    renderAt(`/knowledge/${rootPageId}`);

    await screen.findByRole("heading", { name: "Overzicht", level: 1 });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Netwerk" }));

    expect(await screen.findByRole("heading", { name: "Netwerk", level: 1 })).toBeInTheDocument();
    // The tree itself is still there, not just re-created from scratch mid-navigation.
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
    stubFetch();
    renderAt(`/knowledge/${rootPageId}`);

    await screen.findByRole("heading", { name: "Overzicht", level: 1 });
    const treePanel = screen.getByLabelText("Kennisboom navigatie");
    expect(treePanel).toHaveAttribute("hidden");

    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: /Kennisboom/ }));
    expect(treePanel).not.toHaveAttribute("hidden");
  });

  it("does not present a failed favorites request as an honestly empty list and can retry", async () => {
    stubFetch({ favoriteFailures: 1 });
    renderAt("/knowledge");

    expect(await screen.findByRole("alert")).toHaveTextContent("Favorieten konden niet worden geladen");
    expect(screen.queryByText("Nog geen favorieten")).not.toBeInTheDocument();
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByRole("button", { name: /Favoriete back-uprunbook/ })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
