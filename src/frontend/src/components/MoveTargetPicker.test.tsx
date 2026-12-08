import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import type { PageDetail, PageSummary } from "../api/knowledgeTypes";
import { PageActions } from "./PageActions";

const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const movingPage = id(1);
const deepFolder = id(30);
const deepTarget = id(31);

const page: PageDetail = {
  id: movingPage, workspaceId: id(99), parentPageId: null, title: "Te verplaatsen", slug: "te-verplaatsen",
  markdown: "# Inhoud", renderedHtml: "<p>Inhoud</p>", documentType: "WikiPage", documentStatus: "Active",
  currentRevisionNumber: 2, tags: [], breadcrumb: [{ id: movingPage, title: "Te verplaatsen" }], createdBy: null,
  updatedBy: null, createdAt: "2026-01-01T00:00:00Z", updatedAt: "2026-01-01T00:00:00Z",
  publishedAt: "2026-01-01T00:00:00Z", trashedAt: null, eTag: "move-etag",
};

const summary = (pageId: string, title: string, parentPageId: string | null, hasChildren = false): PageSummary => ({
  id: pageId, parentPageId, title, slug: title.toLowerCase(), documentType: "WikiPage", documentStatus: "Active", hasChildren, updatedAt: "2026-01-01T00:00:00Z",
});

function stubApi() {
  const moves: { body: unknown; ifMatch: string | undefined }[] = [];
  vi.stubGlobal("fetch", vi.fn().mockImplementation((url: string, init?: RequestInit) => {
    const reply = (body: unknown) => Promise.resolve(Response.json(body));
    if (url === "/api/v1/auth/csrf") return reply({ token: "csrf", headerName: "X-CSRF-TOKEN" });
    // The page itself appears in the roots and must never be offered.
    if (url === "/api/v1/pages/roots?limit=50") {
      return reply({ items: [summary(movingPage, "Te verplaatsen", null), summary(id(2), "Eerste map", null)], nextCursor: "page-2" });
    }
    if (url === "/api/v1/pages/roots?limit=50&cursor=page-2") return reply({ items: [summary(deepFolder, "Verre map", null, true)], nextCursor: null });
    if (url === `/api/v1/pages/${deepFolder}/children?limit=50`) return reply({ items: [summary(deepTarget, "Diepe bestemming", deepFolder)], nextCursor: null });
    if (url.startsWith("/api/v1/search?")) {
      return reply({ items: [
        { ...summary(movingPage, "Te verplaatsen", null), tags: [], snippet: "" },
        { ...summary(deepTarget, "Diepe bestemming", deepFolder), tags: [], snippet: "" },
      ], nextCursor: null });
    }
    if (url === `/api/v1/pages/${movingPage}/move` && init?.method === "POST") {
      moves.push({ body: JSON.parse(init.body as string), ifMatch: (init.headers as Record<string, string>)["If-Match"] });
      return reply({ ...page, parentPageId: deepTarget, eTag: "moved-etag" });
    }
    throw new Error(`Unexpected fetch: ${url}`);
  }));
  return moves;
}

async function openMoveDialog() {
  const onUpdated = vi.fn();
  render(<PageActions page={page} onEdit={vi.fn()} onCreateChild={vi.fn()} onNavigate={vi.fn()} onUpdated={onUpdated} onTrash={vi.fn()} />);
  const user = userEvent.setup();
  await user.click(screen.getByRole("button", { name: "Meer pagina-acties" }));
  await user.click(screen.getByRole("menuitem", { name: "Verplaatsen" }));
  const dialog = await screen.findByRole("dialog", { name: "Pagina verplaatsen" });
  return { user, dialog, onUpdated };
}

describe("MoveTargetPicker", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("reaches a destination beyond the first results and below another page, by keyboard", async () => {
    const moves = stubApi();
    const { user, dialog, onUpdated } = await openMoveDialog();

    await within(dialog).findByRole("radio", { name: /Eerste map/ });
    expect(within(dialog).queryByRole("radio", { name: /Te verplaatsen/ })).not.toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Pagina verplaatsen" })).toBeDisabled();

    await user.click(within(dialog).getByRole("button", { name: "Meer bestemmingen" }));
    await user.click(await within(dialog).findByRole("button", { name: "Subpagina’s van Verre map tonen" }));
    const target = await within(dialog).findByRole("radio", { name: /Diepe bestemming/ });
    target.focus();
    await user.keyboard(" ");
    expect(target).toBeChecked();
    expect(within(dialog).getByText("Diepe bestemming", { selector: "strong" })).toBeInTheDocument();

    await user.click(within(dialog).getByRole("button", { name: "Pagina verplaatsen" }));

    expect(moves).toEqual([{ body: { newParentPageId: deepTarget, afterSiblingId: null }, ifMatch: '"move-etag"' }]);
    expect(onUpdated).toHaveBeenCalledWith(expect.objectContaining({ eTag: "moved-etag" }));
  });

  it("finds a destination by title search and never offers the page itself", async () => {
    const moves = stubApi();
    const { user, dialog } = await openMoveDialog();

    await user.type(within(dialog).getByRole("searchbox", { name: "Zoek een bestemming" }), "diep");
    const result = await within(dialog).findByRole("radio", { name: /Diepe bestemming/ }, { timeout: 2000 });
    expect(within(dialog).queryByRole("radio", { name: /Te verplaatsen/ })).not.toBeInTheDocument();
    await user.click(result);
    await user.click(within(dialog).getByRole("button", { name: "Pagina verplaatsen" }));

    expect(moves.map((move) => move.body)).toEqual([{ newParentPageId: deepTarget, afterSiblingId: null }]);
  });

  it("can move a nested page back to the knowledge base root", async () => {
    const moves = stubApi();
    const nested = { ...page, parentPageId: deepFolder, breadcrumb: [{ id: deepFolder, title: "Verre map" }, { id: movingPage, title: "Te verplaatsen" }] };
    render(<PageActions page={nested} onEdit={vi.fn()} onCreateChild={vi.fn()} onNavigate={vi.fn()} onUpdated={vi.fn()} onTrash={vi.fn()} />);
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Meer pagina-acties" }));
    await user.click(screen.getByRole("menuitem", { name: "Verplaatsen" }));
    const dialog = await screen.findByRole("dialog", { name: "Pagina verplaatsen" });

    expect(within(dialog).getByText("Verre map", { selector: "strong" })).toBeInTheDocument();
    await user.click(within(dialog).getByRole("radio", { name: /Kennisbankroot/ }));
    await user.click(within(dialog).getByRole("button", { name: "Pagina verplaatsen" }));

    expect(moves.map((move) => move.body)).toEqual([{ newParentPageId: null, afterSiblingId: null }]);
  });
});
