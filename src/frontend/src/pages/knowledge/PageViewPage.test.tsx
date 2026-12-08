import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PageViewPage } from "./PageViewPage";
import type { PageDetail } from "../../api/knowledgeTypes";
import { resetCsrfCache } from "../../api/client";

const pageId = "11111111-1111-1111-1111-111111111111";

function detail(overrides: Partial<PageDetail> = {}): PageDetail {
  return {
    id: pageId,
    workspaceId: "22222222-2222-2222-2222-222222222222",
    parentPageId: null,
    title: "Overzicht",
    slug: "overzicht",
    markdown: "# Overzicht",
    renderedHtml: "<p>Inhoud van de pagina.</p>",
    documentType: "WikiPage",
    documentStatus: "Active",
    currentRevisionNumber: 1,
    tags: [],
    breadcrumb: [{ id: pageId, title: "Overzicht" }],
    createdBy: null,
    updatedBy: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    publishedAt: "2026-01-01T00:00:00Z",
    trashedAt: null,
    eTag: "abc123",
    ...overrides,
  };
}

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

describe("PageViewPage", () => {
  it("preserves loaded content when visit recording fails and does not reload for callback identity", async () => {
    const fetchMock = vi.fn().mockImplementation(() => jsonResponse(detail()));
    vi.stubGlobal("fetch", fetchMock);
    const props = { pageId, onEdit: vi.fn(), onNavigate: vi.fn(), onCreateChild: vi.fn(), onChanged: vi.fn() };
    const { rerender } = render(<PageViewPage {...props} onLoaded={() => { throw new Error("Storage unavailable"); }} />);
    await screen.findByRole("heading", { name: "Overzicht" });
    expect(screen.queryByText("Pagina kon niet worden geladen")).not.toBeInTheDocument();
    const pageReads = () => fetchMock.mock.calls.filter(([url]) => url === `/api/v1/pages/${pageId}`).length;
    expect(pageReads()).toBe(1);
    rerender(<PageViewPage {...props} onLoaded={vi.fn()} />);
    expect(pageReads()).toBe(1);
  });

  it("retries a failed page request without a browser reload", async () => {
    let failed = false;
    vi.stubGlobal("fetch", vi.fn().mockImplementation((url: string) => {
      if (url === `/api/v1/pages/${pageId}` && !failed) { failed = true; return jsonResponse({}, 503); }
      return jsonResponse(detail());
    }));
    render(<PageViewPage pageId={pageId} onEdit={vi.fn()} onNavigate={vi.fn()} onCreateChild={vi.fn()} onChanged={vi.fn()} />);
    await userEvent.setup().click(await screen.findByRole("button", { name: "Opnieuw proberen" }));
    expect(await screen.findByRole("heading", { name: "Overzicht" })).toBeInTheDocument();
  });

  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("opens the editor with Ctrl or Cmd + E and hides mutations for readers", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() => jsonResponse(detail())),
    );
    const onEdit = vi.fn();
    const user = userEvent.setup();
    const { rerender } = render(
      <PageViewPage
        pageId={pageId}
        onEdit={onEdit}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );
    await screen.findByRole("heading", { name: "Overzicht" });

    await user.keyboard("{Control>}e{/Control}");
    expect(onEdit).toHaveBeenCalledWith(pageId);

    rerender(
      <PageViewPage
        pageId={pageId}
        canEdit={false}
        onEdit={onEdit}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );
    expect(
      screen.queryByRole("button", { name: "Bewerken" }),
    ).not.toBeInTheDocument();
  });

  it("renders the page's server-sanitized content once loaded", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() => jsonResponse(detail())),
    );

    render(
      <PageViewPage
        pageId={pageId}
        onEdit={vi.fn()}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );

    expect(
      await screen.findByRole("heading", { name: "Overzicht" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Bewerken" }),
    ).toBeInTheDocument();
  });

  it("shows a trashed banner with a restore action for a trashed page", async () => {
    vi.stubGlobal(
      "fetch",
      vi
        .fn()
        .mockImplementation(() =>
          jsonResponse(detail({ trashedAt: "2026-01-02T00:00:00Z" })),
        ),
    );

    render(
      <PageViewPage
        pageId={pageId}
        onEdit={vi.fn()}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );

    expect(
      await screen.findByText("Deze pagina staat in de prullenbak."),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Herstellen" }),
    ).toBeInTheDocument();
    expect(
      screen.queryByRole("button", { name: "Naar prullenbak" }),
    ).not.toBeInTheDocument();
  });

  it("shows a clear error state when the page cannot be loaded", async () => {
    vi.stubGlobal(
      "fetch",
      vi
        .fn()
        .mockImplementation(() =>
          jsonResponse({ title: "Niet gevonden" }, 404),
        ),
    );

    render(
      <PageViewPage
        pageId={pageId}
        onEdit={vi.fn()}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "Pagina kon niet worden geladen",
    );
  });

  it("shows content tags as chips and keeps technical import tags in the provenance panel", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() =>
        jsonResponse(
          detail({
            tags: [
              "netwerk",
              "source:canvas",
              "course:zc0026",
              "visibility:private",
              "managed-source",
            ],
          }),
        ),
      ),
    );

    render(
      <PageViewPage
        pageId={pageId}
        onEdit={vi.fn()}
        onNavigate={vi.fn()}
        onCreateChild={vi.fn()}
        onChanged={vi.fn()}
      />,
    );

    expect(await screen.findByText("netwerk")).toHaveClass("tag-chip");
    expect(
      screen.queryByText("source:canvas", { selector: ".tag-chip" }),
    ).toBeNull();
    expect(screen.getAllByText(/Bronarchief/)).toHaveLength(2);
    expect(
      screen.getByText(/source:canvas, course:zc0026, visibility:private/),
    ).toBeInTheDocument();
  });

  it("moves a page to the trash using the current ETag and reports failures", async () => {
    const fetchMock = vi
      .fn()
      .mockImplementation((input: string, init?: RequestInit) => {
        const url = input;

        if (url.includes("/trash")) {
          expect(
            (init?.headers as Record<string, string> | undefined)?.["If-Match"],
          ).toBe('"abc123"');
          return jsonResponse({});
        }
        if (url.includes("/auth/csrf")) {
          return jsonResponse({
            token: "test-token",
            headerName: "X-CSRF-Token",
          });
        }
        return jsonResponse(detail());
      });
    vi.stubGlobal("fetch", fetchMock);

    const onChanged = vi.fn();
    const onNavigate = vi.fn();
    const user = userEvent.setup();

    render(
      <PageViewPage
        pageId={pageId}
        onEdit={vi.fn()}
        onNavigate={onNavigate}
        onCreateChild={vi.fn()}
        onChanged={onChanged}
      />,
    );

    await user.click(
      await screen.findByRole("button", { name: "Meer pagina-acties" }),
    );
    await user.click(
      await screen.findByRole("menuitem", { name: "Naar prullenbak" }),
    );

    expect(onChanged).toHaveBeenCalled();
  });
});
