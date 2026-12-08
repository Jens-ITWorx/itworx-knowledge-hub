import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import type { PageDetail } from "../api/knowledgeTypes";
import { PageActions } from "./PageActions";

const page: PageDetail = {
  id: "11111111-1111-1111-1111-111111111111",
  workspaceId: "22222222-2222-2222-2222-222222222222",
  parentPageId: null,
  title: "Unraid-overzicht",
  slug: "unraid-overzicht",
  markdown: "# Unraid",
  renderedHtml: "<h1>Unraid</h1>",
  documentType: "WikiPage",
  documentStatus: "Active",
  currentRevisionNumber: 3,
  tags: ["infrastructuur"],
  breadcrumb: [],
  createdBy: null,
  updatedBy: null,
  createdAt: "2026-08-02T00:00:00Z",
  updatedAt: "2026-08-02T00:00:00Z",
  publishedAt: "2026-08-02T00:00:00Z",
  trashedAt: null,
  eTag: "page-etag",
};

function response(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

describe("PageActions", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("archives a page with its content, tags and ETag, and no longer edits a shared favourite tag", async () => {
    const onUpdated = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") {
        return response({ token: "csrf", headerName: "X-CSRF-Token" });
      }
      if (input === `/api/v1/pages/${page.id}` && init?.method === "PUT") {
        expect((init.headers as Record<string, string>)["If-Match"]).toBe('"page-etag"');
        expect(JSON.parse(init.body as string)).toMatchObject({
          markdown: "# Unraid",
          documentStatus: "Archived",
          tags: ["infrastructuur"],
        });
        return response({ ...page, documentStatus: "Archived", eTag: "next-etag" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(
      <PageActions
        page={page}
        onEdit={vi.fn()}
        onCreateChild={vi.fn()}
        onNavigate={vi.fn()}
        onUpdated={onUpdated}
        onTrash={vi.fn()}
      />,
    );

    await user.click(screen.getByRole("button", { name: "Meer pagina-acties" }));
    // Favourites are personal now (ADR-038): the editorial menu must not offer to
    // change the shared "favorite" tag any more.
    expect(screen.queryByRole("menuitem", { name: /favoriet/i })).not.toBeInTheDocument();
    await user.click(screen.getByRole("menuitem", { name: "Archiveren" }));

    expect(onUpdated).toHaveBeenCalledWith(expect.objectContaining({ eTag: "next-etag" }));
  });

  it("updates page metadata without rewriting markdown", async () => {
    const onUpdated = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") {
        return response({ token: "csrf", headerName: "X-CSRF-Token" });
      }
      if (input === `/api/v1/pages/${page.id}` && init?.method === "PUT") {
        expect(JSON.parse(init.body as string)).toMatchObject({ title: "Unraid server", markdown: "# Unraid" });
        return response({ ...page, title: "Unraid server", eTag: "metadata-etag" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(
      <PageActions
        page={page}
        onEdit={vi.fn()}
        onCreateChild={vi.fn()}
        onNavigate={vi.fn()}
        onUpdated={onUpdated}
        onTrash={vi.fn()}
      />,
    );

    await user.click(screen.getByRole("button", { name: "Metadata" }));
    const title = screen.getByLabelText("Titel");
    await user.clear(title);
    await user.type(title, "Unraid server");
    await user.click(screen.getByRole("button", { name: "Metadata opslaan" }));

    expect(onUpdated).toHaveBeenCalledWith(expect.objectContaining({ title: "Unraid server" }));
  });
});
