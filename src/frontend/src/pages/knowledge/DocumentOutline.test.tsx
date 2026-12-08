import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import type { PageDetail } from "../../api/knowledgeTypes";
import { extractOutline } from "./outlineHeadings";
import { PageViewPage } from "./PageViewPage";

const pageId = "11111111-1111-1111-1111-111111111111";

function detail(renderedHtml: string): PageDetail {
  return {
    id: pageId, workspaceId: "22222222-2222-2222-2222-222222222222", parentPageId: null, title: "Handleiding",
    slug: "handleiding", markdown: "", renderedHtml, documentType: "WikiPage", documentStatus: "Active",
    currentRevisionNumber: 1, tags: [], breadcrumb: [{ id: pageId, title: "Handleiding" }], createdBy: null,
    updatedBy: null, createdAt: "2026-01-01T00:00:00Z", updatedAt: "2026-01-01T00:00:00Z",
    publishedAt: "2026-01-01T00:00:00Z", trashedAt: null, eTag: "e",
  };
}

const longDocument = [
  '<h2 id="installatie">Installatie</h2><p>Tekst.</p>',
  '<h3 id="vereisten">Vereisten</h3><pre><code>docker compose up -d --build met een heel lange regel</code></pre>',
  '<h2 id="installatie-1">Installatie</h2><table><tr><td>a</td><td>b</td></tr></table>',
  "<h4 id=\"detail\">Detail</h4>",
].join("");

function renderPage(renderedHtml: string) {
  vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json(detail(renderedHtml)))));
  render(<PageViewPage pageId={pageId} canEdit={false} onEdit={vi.fn()} onNavigate={vi.fn()} onCreateChild={vi.fn()} onChanged={vi.fn()} />);
}

describe("document outline", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("reads h2/h3 headings with their renderer IDs and skips unusable or repeated ones", () => {
    const outline = extractOutline(
      longDocument + '<h2>Zonder id</h2><h2 id="leeg"> </h2><h3 id="vereisten">Dubbel id</h3><h2 id="x"><span>Geneste</span> tekst</h2>',
    );

    expect(outline).toEqual([
      { id: "installatie", text: "Installatie", level: 2 },
      { id: "vereisten", text: "Vereisten", level: 3 },
      { id: "installatie-1", text: "Installatie", level: 2 },
      { id: "x", text: "Geneste tekst", level: 2 },
    ]);
  });

  it("links equal headings to their own section and moves focus to the heading", async () => {
    renderPage(longDocument);
    const outline = await screen.findByRole("navigation", { name: "Op deze pagina" });
    const links = within(outline).getAllByRole("link", { name: "Installatie" });
    expect(links.map((link) => link.getAttribute("href"))).toEqual(["#installatie", "#installatie-1"]);

    await userEvent.setup().click(links[1]!);

    const target = document.getElementById("installatie-1");
    expect(target).toHaveFocus();
    expect(links[1]).toHaveAttribute("aria-current", "location");
  });

  it("makes horizontally scrolling code blocks and tables keyboard reachable", async () => {
    renderPage(longDocument);
    await screen.findByRole("heading", { name: "Handleiding", level: 1 });

    expect(document.querySelector(".page-content pre")).toHaveAttribute("tabindex", "0");
    expect(document.querySelector(".page-content table")).toHaveAttribute("tabindex", "0");
  });

  it("keeps the rendered content (nodes, focus, attributes) across re-renders", async () => {
    vi.stubGlobal("fetch", vi.fn(() => Promise.resolve(Response.json(detail(longDocument)))));
    const props = { pageId, canEdit: false, onEdit: vi.fn(), onNavigate: vi.fn(), onCreateChild: vi.fn(), onChanged: vi.fn() };
    const { rerender } = render(<PageViewPage {...props} />);
    await screen.findByRole("heading", { name: "Handleiding", level: 1 });
    const table = document.querySelector(".page-content table");
    const heading = document.getElementById("installatie-1")!;
    heading.setAttribute("tabindex", "-1");
    heading.focus();

    rerender(<PageViewPage {...props} onChanged={vi.fn()} />);

    // Regression: a new dangerouslySetInnerHTML object on every render made React 19
    // replace the whole rendered document, dropping focus and added attributes.
    expect(document.querySelector(".page-content table")).toBe(table);
    expect(table).toHaveAttribute("tabindex", "0");
    expect(document.getElementById("installatie-1")).toHaveFocus();
  });

  it("shows no outline for a page with fewer than two headings", async () => {
    renderPage('<h2 id="enige">Enige kop</h2><p>Kort.</p>');
    await screen.findByRole("heading", { name: "Handleiding", level: 1 });

    expect(screen.queryByRole("navigation", { name: "Op deze pagina" })).not.toBeInTheDocument();
  });
});
