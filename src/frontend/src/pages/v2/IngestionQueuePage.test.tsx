import { act, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { BrowserRouter, MemoryRouter, Route, Routes } from "react-router";
import type { IngestionProposalSummary, PaginatedIngestionProposals } from "../../api/intakeTypes";
import { resetCsrfCache } from "../../api/client";
import { problemMessage } from "../../api/intake";
import IngestionQueuePage from "./IngestionQueuePage";

const proposal: IngestionProposalSummary = {
  id: "proposal-1",
  correlationId: "corr-row-1",
  status: "ReadyForReview" as const,
  revisionNumber: 2,
  sourceCount: 2,
  submitterId: "submitter-1",
  createdAt: "2026-09-17T12:00:00Z",
  destination: { pageId: "destination-1", parentPageId: null, title: "Firewall-runbook" },
  metadata: { documentType: "Runbook", documentStatus: "Active", projectId: "project-1", risk: "high" as const },
  mutationKind: "CreatePage" as const,
};

function page(
  items = [proposal],
  { page: pageNumber = 1, pageSize = 25, total = items.length, nextCursor = null }: Partial<Pick<PaginatedIngestionProposals, "page" | "pageSize" | "total" | "nextCursor">> = {},
): PaginatedIngestionProposals {
  return { items, nextCursor, page: pageNumber, pageSize, total, correlationId: "corr-list-1" };
}

function response(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

function renderQueue(path = "/knowledge/intake") {
  return render(<MemoryRouter initialEntries={[path]}><Routes><Route path="/knowledge/intake" element={<IngestionQueuePage />} /></Routes></MemoryRouter>);
}

function renderBrowserQueue() {
  return render(<BrowserRouter><IngestionQueuePage /></BrowserRouter>);
}

describe("IngestionQueuePage", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
    vi.useRealTimers();
    window.history.replaceState({}, "", "/");
  });

  it.each([
    [401, "Aanmelden vereist", "return"],
    [403, "Geen toegang tot dit voorstel", "return"],
    [404, "Voorstel niet gevonden", "return"],
    [409, "Voorstel is gewijzigd", "refresh"],
    [412, "Voorstel is gewijzigd", "refresh"],
    [422, "Voorstel kan niet worden verwerkt", "return"],
    [429, "Intake tijdelijk vertraagd", "retry"],
    [500, "Intake tijdelijk niet beschikbaar", "retry"],
  ] as const)("maps HTTP %i to a safe Dutch recovery message", (status, title, action) => {
    // Break caught: a server problem title/detail can expose a source URL, token, or body to a reviewer.
    expect(problemMessage({ status, title: "https://source.example/token", detail: "secret source body" })).toEqual({ title, action });
  });

  it("maps a stale proposal response to refresh without replaying the mutation", () => {
    expect(problemMessage({ type: "https://knowledge-hub/errors/stale-proposal", status: 412, title: "stale", detail: "rev-1", correlationId: "c-1" })).toEqual({ title: "Voorstel is gewijzigd", action: "refresh" });
  });

  it("restores bounded filters from the URL and sends them through the canonical queue client", async () => {
    // Break caught: a link to a filtered queue would silently lose a server-side constraint.
    const fetchMock = vi.fn().mockResolvedValue(response(page()));
    vi.stubGlobal("fetch", fetchMock);
    renderQueue("/knowledge/intake?status=ReadyForReview&projectId=project-1&submitterId=submitter-1&minAgeDays=30&risk=high&documentType=Runbook&page=2&pageSize=50");

    await screen.findByRole("link", { name: "Open voorstel Firewall-runbook" });
    expect(screen.getByLabelText("Project filteren")).toHaveValue("project-1");
    expect(screen.getByLabelText("Minimumleeftijd in dagen")).toHaveValue(30);
    const requested = String(fetchMock.mock.calls[0]?.[0]);
    expect(requested).toContain("status=ReadyForReview");
    expect(requested).toContain("limit=50");
    expect(requested).not.toContain("page=");
  });

  it("renders a keyboard-reachable semantic row with truthful queue fields", async () => {
    // Break caught: replacing the row link with a click-only element makes review unreachable by keyboard.
    const threeDaysOld = { ...proposal, createdAt: new Date(Date.now() - 3 * 86_400_000).toISOString() };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response(page([threeDaysOld]))));
    renderQueue();

    const link = await screen.findByRole("link", { name: "Open voorstel Firewall-runbook" });
    expect(link).toHaveAttribute("href", "/knowledge/intake/proposal-1");
    expect(screen.getByRole("table", { name: "Intakevoorstellen" })).toBeInTheDocument();
    expect(screen.getByText("2 bronnen")).toBeInTheDocument();
    expect(screen.getByText("Nieuwe pagina")).toBeInTheDocument();
    expect(screen.getAllByText("Firewall-runbook")).toHaveLength(2);
    expect(screen.getByRole("cell", { name: /Hoog/ })).toBeInTheDocument();
    expect(screen.getByText("Vertrouwen: Niet beschikbaar")).toBeInTheDocument();
    expect(screen.getByText("3 dagen oud")).toBeInTheDocument();
    expect(screen.getByText("submitter-1")).toBeInTheDocument();
  });

  it("keeps known rows visible while refreshing and safely displays a correlation ID on failure", async () => {
    // Break caught: clearing rows during a retry erases working context; hiding the correlation ID blocks support triage.
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(response(page()))
      .mockResolvedValueOnce(response({ title: "Intake tijdelijk onbereikbaar", detail: "Probeer opnieuw.", correlationId: "corr-safe-2" }, 503));
    vi.stubGlobal("fetch", fetchMock);
    renderQueue();
    await screen.findByRole("link", { name: "Open voorstel Firewall-runbook" });
    const user = userEvent.setup();
    await user.click(screen.getByRole("button", { name: "Vernieuwen" }));

    expect(screen.getByRole("link", { name: "Open voorstel Firewall-runbook" })).toBeInTheDocument();
    expect(await screen.findByRole("alert")).toHaveTextContent("Intake tijdelijk niet beschikbaar");
    expect(screen.getByText("Referentie: corr-safe-2")).toBeInTheDocument();
  });

  it("aborts a stale request and does not let its later response overwrite the active URL query", async () => {
    // Break caught: a late response for an old filter can replace the result set a reviewer is currently reading.
    let firstSignal: AbortSignal | undefined;
    let resolveFirst: ((value: ReturnType<typeof response>) => void) | undefined;
    const first = new Promise<ReturnType<typeof response>>((resolve) => { resolveFirst = resolve; });
    const fetchMock = vi.fn().mockImplementation((_input: string, init?: RequestInit) => {
      if (!firstSignal) { firstSignal = init?.signal ?? undefined; return first; }
      return response(page([{ ...proposal, id: "proposal-2", destination: { pageId: "destination-2", parentPageId: null, title: "Actief voorstel" } }]));
    });
    vi.stubGlobal("fetch", fetchMock);
    renderQueue();
    const user = userEvent.setup();
    await user.type(screen.getByLabelText("Project filteren"), "project-2");

    await waitFor(() => expect(firstSignal?.aborted).toBe(true));
    resolveFirst?.(response(page()));
    expect(await screen.findByRole("link", { name: "Open voorstel Actief voorstel" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Open voorstel Firewall-runbook" })).not.toBeInTheDocument();
  });

  it("shows loading, empty and processing states without inventing source failures", async () => {
    // Break caught: a queue that calls a slow or empty response a failure gives reviewers false operational information.
    let resolveQueue: ((value: ReturnType<typeof response>) => void) | undefined;
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => new Promise<ReturnType<typeof response>>((resolve) => { resolveQueue = resolve; })));
    renderQueue();
    expect(screen.getByRole("status")).toHaveTextContent("Intakewachtrij wordt geladen");
    resolveQueue?.(response(page([])));
    expect(await screen.findByText("Geen voorstellen in de wachtrij.")).toBeInTheDocument();
  });

  it("restores filters when browser history moves back and forward", async () => {
    // Break caught: browser history can leave the controls and API request out of sync with the shareable queue URL.
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      const requested = new URL(input, window.location.origin);
      const status = requested.searchParams.get("status") ?? "Received";
      return response(page([{ ...proposal, status: status as typeof proposal.status }], { total: 75 }));
    });
    vi.stubGlobal("fetch", fetchMock);
    window.history.replaceState({}, "", "/knowledge/intake?status=ReadyForReview");
    renderBrowserQueue();

    await screen.findByText("Klaar voor beoordeling");
    act(() => {
      window.history.pushState({}, "", "/knowledge/intake?status=Approved");
      window.dispatchEvent(new PopStateEvent("popstate"));
    });
    await screen.findByText("Goedgekeurd");
    expect(screen.getByLabelText("Status filteren")).toHaveValue("Approved");

    await act(async () => {
      const changed = new Promise<void>((resolve) => window.addEventListener("popstate", () => resolve(), { once: true }));
      window.history.back();
      await changed;
    });
    await waitFor(() => expect(screen.getByLabelText("Status filteren")).toHaveValue("ReadyForReview"));
    await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("status=ReadyForReview"));

    await act(async () => {
      const changed = new Promise<void>((resolve) => window.addEventListener("popstate", () => resolve(), { once: true }));
      window.history.forward();
      await changed;
    });
    await waitFor(() => expect(screen.getByLabelText("Status filteren")).toHaveValue("Approved"));
    await waitFor(() => expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("status=Approved"));
    expect(String(fetchMock.mock.calls.at(-1)?.[0])).toContain("status=Approved");
  });

  it("uses the last row cursor to load more without duplicating rows when new work arrives", async () => {
    // Break caught: offset navigation shifts when a new proposal arrives between queue requests.
    const olderProposal: IngestionProposalSummary = { ...proposal, id: "proposal-older", destination: { pageId: "destination-older", parentPageId: null, title: "Older runbook" } };
    const fetchMock = vi.fn()
      .mockResolvedValueOnce(response(page([proposal], { total: 3, nextCursor: proposal.id })))
      // A new proposal inserted at the front after the first response is not part of this cursor continuation.
      .mockResolvedValueOnce(response(page([olderProposal], { total: 3 })));
    vi.stubGlobal("fetch", fetchMock);
    renderQueue("/knowledge/intake?status=ReadyForReview");

    await screen.findByRole("link", { name: "Open voorstel Firewall-runbook" });
    expect(screen.getByText("1 van 3 voorstellen geladen")).toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole("button", { name: "Meer voorstellen laden" }));

    expect(await screen.findByRole("link", { name: "Open voorstel Older runbook" })).toBeInTheDocument();
    expect(screen.getByText("2 van 3 voorstellen geladen")).toBeInTheDocument();
    expect(screen.getAllByRole("row", { name: /Open voorstel/ })).toHaveLength(2);
    expect(screen.queryByRole("button", { name: "Meer voorstellen laden" })).not.toBeInTheDocument();
    const requested = new URL(String(fetchMock.mock.calls[1]?.[0]), window.location.origin);
    expect(requested.searchParams.get("status")).toBe("ReadyForReview");
    expect(requested.searchParams.get("cursor")).toBe(proposal.id);
    expect(requested.searchParams.has("page")).toBe(false);
  });

  it("renders untrusted queue fields as text and keeps fallback links internal", async () => {
    // Break caught: interpreting API fields as markup can execute untrusted content or produce a link outside the intake flow.
    const hostileId = 'proposal-"<script>window.queuePwned=1</script>';
    const hostileTitle = '<img src=x onerror="window.queuePwned=1">';
    const hostileSubmitter = '<strong>niet uitvoeren</strong>';
    const missingDestination = { ...proposal, id: "proposal-without-destination", destination: null, submitterId: "" };
    const hostileProposal: IngestionProposalSummary = { ...proposal, id: hostileId, destination: { pageId: "destination-hostile", parentPageId: null, title: hostileTitle }, submitterId: hostileSubmitter };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response(page([hostileProposal, missingDestination]))));
    const { container } = renderQueue();

    const hostileLink = await screen.findByRole("link", { name: `Open voorstel ${hostileTitle}` });
    expect(hostileLink).toHaveAttribute("href", `/knowledge/intake/${encodeURIComponent(hostileId)}`);
    expect(screen.getAllByText(hostileTitle)).toHaveLength(2);
    expect(screen.getByText(hostileSubmitter)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Open voorstel Voorstel proposal-without-destination" })).toHaveAttribute("href", "/knowledge/intake/proposal-without-destination");
    expect(screen.getAllByText("Niet beschikbaar").length).toBeGreaterThan(0);
    expect(container.querySelector("img, script, strong")).toBeNull();
  });

  it("uses deterministic fallbacks for empty destination titles", async () => {
    // Break caught: an API title that is present but blank leaves reviewers with an empty destination cell.
    const emptyTitle = { ...proposal, id: "proposal-empty-title", destination: { pageId: "destination-empty", parentPageId: null, title: "" } };
    const whitespaceTitle = { ...proposal, id: "proposal-whitespace-title", destination: { pageId: "destination-whitespace", parentPageId: null, title: "   " } };
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(response(page([emptyTitle, whitespaceTitle]))));
    renderQueue();

    for (const id of [emptyTitle.id, whitespaceTitle.id]) {
      const link = await screen.findByRole("link", { name: `Open voorstel Voorstel ${id}` });
      expect(link.closest("tr")?.children[4]).toHaveTextContent("Niet beschikbaar");
    }
  });
});
