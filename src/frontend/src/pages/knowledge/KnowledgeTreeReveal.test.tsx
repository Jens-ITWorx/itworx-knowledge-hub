import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import type { PageSummary } from "../../api/knowledgeTypes";
import { KnowledgeTree } from "./KnowledgeTree";

const id = (n: number) => `00000000-0000-0000-0000-${String(n).padStart(12, "0")}`;
const ancestor = id(901);
const parent = id(902);
const selected = id(903);
const sibling = id(904);

function summary(pageId: string, title: string, parentPageId: string | null, hasChildren = false): PageSummary {
  return { id: pageId, parentPageId, title, slug: title.toLowerCase(), documentType: "WikiPage", documentStatus: "Active", hasChildren, updatedAt: "2026-01-01T00:00:00Z" };
}

/** Roots: a full first page (cursor set) without the ancestor, the ancestor on page 2. The ancestor's children: the
 * parent only on page 2. The parent's single child is the selected page. */
function stubDeepTree() {
  const fillers = Array.from({ length: 3 }, (_, index) => summary(id(index + 1), `Vuller ${index + 1}`, null));
  const calls: string[] = [];
  vi.stubGlobal("fetch", vi.fn().mockImplementation((url: string) => {
    calls.push(url);
    const reply = (items: PageSummary[], nextCursor: string | null) =>
      Promise.resolve(Response.json({ items, nextCursor }));
    if (url === "/api/v1/pages/roots?limit=100") return reply(fillers, "roots-2");
    if (url === "/api/v1/pages/roots?limit=100&cursor=roots-2") return reply([summary(ancestor, "Voorouder", null, true), summary(sibling, "Zijtak", null, true)], null);
    if (url === `/api/v1/pages/${ancestor}/children?limit=100`) return reply([summary(id(950), "Eerste kind", ancestor)], "kids-2");
    if (url === `/api/v1/pages/${ancestor}/children?limit=100&cursor=kids-2`) return reply([summary(parent, "Ouder", ancestor, true)], null);
    if (url === `/api/v1/pages/${parent}/children?limit=100`) return reply([summary(selected, "Geselecteerd", parent)], null);
    if (url === `/api/v1/pages/${sibling}/children?limit=100`) return reply([summary(id(960), "Kind van zijtak", sibling)], null);
    throw new Error(`Unexpected fetch: ${url}`);
  }));
  return calls;
}

describe("KnowledgeTree reveal", () => {
  const scrollIntoView = vi.fn();
  beforeEach(() => {
    scrollIntoView.mockReset();
    Element.prototype.scrollIntoView = scrollIntoView;
  });
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("opens exactly the selected page's path, across cursor pages, and scrolls it into view without focus", async () => {
    stubDeepTree();
    render(
      <KnowledgeTree selectedPageId={selected} selectedPath={[ancestor, parent, selected]} onSelect={vi.fn()} refreshToken={0} />,
    );

    const item = await screen.findByRole("button", { name: "Geselecteerd" });
    expect(item).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("button", { name: "Voorouder inklappen" })).toHaveAttribute("aria-expanded", "true");
    expect(screen.getByRole("button", { name: "Ouder inklappen" })).toHaveAttribute("aria-expanded", "true");
    // Unrelated branches stay closed.
    expect(screen.getByRole("button", { name: "Zijtak uitklappen" })).toHaveAttribute("aria-expanded", "false");
    await waitFor(() => expect(scrollIntoView).toHaveBeenCalledTimes(1));
    expect(scrollIntoView).toHaveBeenCalledWith({ block: "nearest" });
    expect(document.activeElement).not.toBe(item);
  });

  it("keeps manual navigation after revealing and does not scroll back", async () => {
    stubDeepTree();
    const path = [ancestor, parent, selected];
    const { rerender } = render(
      <KnowledgeTree selectedPageId={selected} selectedPath={path} onSelect={vi.fn()} refreshToken={0} />,
    );
    await screen.findByRole("button", { name: "Geselecteerd" });
    await waitFor(() => expect(scrollIntoView).toHaveBeenCalledTimes(1));
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: "Voorouder inklappen" }));
    await user.click(screen.getByRole("button", { name: "Zijtak uitklappen" }));
    await screen.findByRole("button", { name: "Kind van zijtak" });
    rerender(<KnowledgeTree selectedPageId={selected} selectedPath={[...path]} onSelect={vi.fn()} refreshToken={0} />);

    expect(screen.getByRole("button", { name: "Voorouder uitklappen" })).toHaveAttribute("aria-expanded", "false");
    expect(scrollIntoView).toHaveBeenCalledTimes(1);
  });

  it("stops quietly when an ancestor cannot be found, without unbounded requests", async () => {
    const calls = stubDeepTree();
    render(
      <KnowledgeTree selectedPageId={selected} selectedPath={[id(999), selected]} onSelect={vi.fn()} refreshToken={0} />,
    );

    await screen.findByRole("button", { name: "Voorouder uitklappen" });
    await waitFor(() => expect(calls.filter((url) => url.includes("roots"))).toHaveLength(2));
    expect(calls.every((url) => url.includes("roots"))).toBe(true);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(scrollIntoView).not.toHaveBeenCalled();
  });
});
