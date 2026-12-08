import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter, Route, Routes } from "react-router";
import { resetCsrfCache } from "../../api/client";
import type { SessionResponse } from "../../api/types";
import { SessionContext } from "../../auth/session-context";
import LabelsPage from "./LabelsPage";
import ReviewOverviewPage from "./ReviewOverviewPage";

type Handler = (init?: RequestInit) => { status: number; body?: unknown };

function json(status: number, body?: unknown) {
  const text = body === undefined ? "" : JSON.stringify(body);
  return Promise.resolve({ ok: status < 400, status, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body), text: () => Promise.resolve(text) });
}

function stubFetch(routes: [string, Handler][]) {
  const fetchMock = vi.fn().mockImplementation((input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
    const match = routes.find(([path]) => url.includes(path));
    if (!match) return json(404, { title: "Niet gevonden", status: 404 });
    const { status, body } = match[1](init);
    return json(status, body);
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const session = (role: string): SessionResponse => ({ authenticated: true, setupRequired: false, userId: "u", displayName: "Jens", email: "j@x", workspaceId: "w", role, features: { ingestionProposals: false } } as SessionResponse);

function renderWithRole(role: string, element: React.ReactElement, path = "/") {
  return render(<SessionContext.Provider value={{ state: { kind: "ready", session: session(role) }, refresh: () => Promise.resolve() }}>
    <MemoryRouter initialEntries={[path]}><Routes><Route path="*" element={element} /></Routes></MemoryRouter>
  </SessionContext.Provider>);
}

const tags = { items: [{ tag: "Docker", activePageCount: 3, trashedPageCount: 0 }, { tag: "school", activePageCount: 2, trashedPageCount: 1 }] };

describe("LabelsPage", () => {
  beforeEach(() => resetCsrfCache());
  afterEach(() => vi.unstubAllGlobals());

  it("shows labels read-only to readers, without actions or history", async () => {
    const fetchMock = stubFetch([["/api/v1/tags", () => ({ status: 200, body: tags })]]);
    renderWithRole("Reader", <LabelsPage />);

    expect(await screen.findByRole("rowheader", { name: "Docker" })).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Docker hernoemen" })).toBeNull();
    expect(screen.queryByRole("heading", { name: "Recente labelbewerkingen" })).toBeNull();
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes("/operations"))).toBe(false);
  });

  it("previews a rename before applying it and offers undo afterwards", async () => {
    let applied = false;
    const fetchMock = stubFetch([
      ["/api/v1/auth/csrf", () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } })],
      ["/api/v1/tags/operations/preview", () => ({ status: 200, body: { affectedPageCount: 2, samplePageTitles: ["Les 1", "Les 2"] } })],
      ["/api/v1/tags/operations/op-1/undo", () => ({ status: 200, body: { restoredPageCount: 2, skippedPageCount: 0 } })],
      ["/api/v1/tags/operations?", () => ({ status: 200, body: { items: [] } })],
      ["/api/v1/tags/operations", (init) => { if (init?.method === "POST") applied = true; return { status: 200, body: { id: "op-1", affectedPageCount: 2, samplePageTitles: [] } }; }],
      ["/api/v1/tags", () => ({ status: 200, body: tags })]
    ]);
    renderWithRole("Editor", <LabelsPage />);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "school hernoemen" }));
    const target = screen.getByLabelText("Nieuw label");
    await user.clear(target);
    await user.type(target, "Opleiding");
    await user.click(screen.getByRole("button", { name: "Voorbeeld bekijken" }));

    expect(await screen.findByText("Les 1")).toBeInTheDocument();
    expect(applied).toBe(false);
    await user.click(screen.getByRole("button", { name: "Bevestigen" }));

    const status = await screen.findByText(/2 pagina's aangepast/);
    expect(applied).toBe(true);
    const applyCall = fetchMock.mock.calls.find(([url, init]) => String(url).endsWith("/api/v1/tags/operations") && (init as RequestInit).method === "POST");
    expect(JSON.parse((applyCall![1] as RequestInit).body as string)).toEqual({ kind: "rename", sourceTags: ["school"], targetTag: "Opleiding" });

    await user.click(within(status.parentElement!).getByRole("button", { name: "Ongedaan maken" }));
    expect(await screen.findByText("Ongedaan gemaakt op 2 pagina's.")).toBeInTheDocument();
  });

  it("merges several selected labels into one", async () => {
    stubFetch([
      ["/api/v1/auth/csrf", () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } })],
      ["/api/v1/tags/operations?", () => ({ status: 200, body: { items: [] } })],
      ["/api/v1/tags", () => ({ status: 200, body: tags })]
    ]);
    renderWithRole("Administrator", <LabelsPage />);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("checkbox", { name: "Docker selecteren" }));
    expect(screen.queryByRole("button", { name: /samenvoegen/ })).toBeNull();
    await user.click(screen.getByRole("checkbox", { name: "school selecteren" }));
    await user.click(screen.getByRole("button", { name: "2 labels samenvoegen" }));

    const heading = screen.getByRole("heading", { name: "Labels samenvoegen" });
    await waitFor(() => expect(heading).toHaveFocus());
  });

  it("lists recent branch operations and undoes one later", async () => {
    let undone = false;
    const operation = {
      id: "b-1", kind: "set-status", rootPageId: "p1", rootTitle: "Unraid", status: "Active", labels: [],
      affectedPageCount: 141, skippedPageCount: 0, createdByName: "Jens", createdAt: "2026-11-19T10:00:00Z", undoneAt: null
    };
    const fetchMock = stubFetch([
      ["/api/v1/auth/csrf", () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } })],
      ["/api/v1/tags/operations?", () => ({ status: 200, body: { items: [] } })],
      ["/api/v1/branch-operations/b-1/undo", () => { undone = true; return { status: 200, body: { restoredPageCount: 140, skippedPageCount: 1 } }; }],
      ["/api/v1/branch-operations", () => ({ status: 200, body: { items: [undone ? { ...operation, undoneAt: "2026-11-19T11:00:00Z" } : operation] } })],
      ["/api/v1/tags", () => ({ status: 200, body: tags })]
    ]);
    renderWithRole("Editor", <LabelsPage />);
    const user = userEvent.setup();

    const section = (await screen.findByRole("heading", { name: "Recente takbewerkingen" })).closest("section")!;
    expect(await within(section).findByText(/Tak ‘Unraid’: status Actief · 141 pagina's · Jens/)).toBeInTheDocument();
    await user.click(within(section).getByRole("button", { name: "Ongedaan maken: Tak ‘Unraid’: status Actief" }));

    expect(await screen.findByText(/Ongedaan gemaakt op 140 pagina's. 1 pagina's zijn sindsdien gewijzigd/)).toBeInTheDocument();
    expect(await within(section).findByText(/Ongedaan gemaakt op /)).toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([url, init]) => String(url).endsWith("/api/v1/branch-operations/b-1/undo") && (init as RequestInit).method === "POST")).toBe(true);
  });

  it("still shows the labels when the branch history cannot be loaded", async () => {
    stubFetch([
      ["/api/v1/tags/operations?", () => ({ status: 200, body: { items: [] } })],
      ["/api/v1/branch-operations", () => ({ status: 500, body: { title: "Fout", status: 500 } })],
      ["/api/v1/tags", () => ({ status: 200, body: tags })]
    ]);
    renderWithRole("Administrator", <LabelsPage />);

    expect(await screen.findByRole("checkbox", { name: "Docker selecteren" })).toBeInTheDocument();
    expect(screen.getByText("Nog geen takbewerkingen.")).toBeInTheDocument();
  });
});

describe("ReviewOverviewPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  const summary = { never: 12, outdated: 1, due: 0, current: 4, dueAfterDays: 180 };
  const item = { pageId: "p1", title: "Back-ups", slug: "back-ups", documentType: "Runbook", parentTitle: "Beheer", updatedAt: "2026-10-20T10:00:00Z", currentRevisionNumber: 3, reviewedAt: "2026-09-01T10:00:00Z", reviewedRevisionNumber: 2 };

  it("shows the counts, the changed-since-review list and links to the page", async () => {
    stubFetch([
      ["/api/v1/pages/review-summary", () => ({ status: 200, body: summary })],
      ["/api/v1/pages/review-queue?state=outdated", () => ({ status: 200, body: { items: [item], nextCursor: null } })]
    ]);
    renderWithRole("Reader", <ReviewOverviewPage />);

    expect(await screen.findByRole("link", { name: "Back-ups" })).toHaveAttribute("href", "/knowledge/p1/back-ups");
    expect(screen.getByText(/versie 2 van 3/)).toBeInTheDocument();
    expect(screen.getByRole("button", { name: /12\s*Nooit nagekeken/ })).toHaveAttribute("aria-pressed", "false");
    expect(screen.getByRole("button", { name: /1\s*Gewijzigd sinds review/ })).toHaveAttribute("aria-pressed", "true");
  });

  it("switches lists and loads more pages with the cursor", async () => {
    const fetchMock = stubFetch([
      ["/api/v1/pages/review-summary", () => ({ status: 200, body: summary })],
      ["cursor=next", () => ({ status: 200, body: { items: [{ ...item, pageId: "p3", title: "Derde", reviewedAt: null, reviewedRevisionNumber: null }], nextCursor: null } })],
      ["state=never", () => ({ status: 200, body: { items: [{ ...item, pageId: "p2", title: "Tweede", reviewedAt: null, reviewedRevisionNumber: null }], nextCursor: "next" } })],
      ["state=outdated", () => ({ status: 200, body: { items: [], nextCursor: null } })]
    ]);
    renderWithRole("Reader", <ReviewOverviewPage />);
    const user = userEvent.setup();

    expect(await screen.findByText("Er zijn geen pagina's in deze lijst.")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: /Nooit nagekeken/ }));
    expect(await screen.findByRole("link", { name: "Tweede" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Meer laden" }));

    expect(await screen.findByRole("link", { name: "Derde" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Tweede" })).toBeInTheDocument();
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes("cursor=next"))).toBe(true);
  });

  it("offers a retry when the list cannot be loaded", async () => {
    stubFetch([
      ["/api/v1/pages/review-summary", () => ({ status: 200, body: summary })],
      ["/api/v1/pages/review-queue", () => ({ status: 500, body: { title: "Fout", status: 500 } })]
    ]);
    renderWithRole("Reader", <ReviewOverviewPage />);

    expect(await screen.findByText("De lijst kon niet worden geladen.")).toBeInTheDocument();
  });
});
