import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { RunbookDetailView } from "./RunbookDetailView";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

const runbookId = "44444444-4444-4444-4444-444444444444";

const staleRunbook = {
  id: runbookId,
  pageId: "55555555-5555-5555-5555-555555555555",
  owner: "22222222-2222-2222-2222-222222222222",
  riskLevel: "High",
  status: "Active",
  requiresMaintenanceWindow: true,
  estimatedDurationMinutes: 45,
  reviewDueAt: null,
  lastValidatedAt: null,
  validatedBy: null,
  isStale: true,
  title: "Databaseherstel",
  markdown: "## Doel\n\nHerstel de dienst.",
  renderedHtml: "<h2>Doel</h2><p>Herstel de dienst.</p>",
  currentRevisionNumber: 2,
  createdAt: "2026-01-01T00:00:00Z",
  updatedAt: "2026-01-01T00:00:00Z",
  eTag: "1"
};

describe("RunbookDetailView", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("renders the runbook's structure and shows an explicit staleness warning, never executing anything", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => jsonResponse(staleRunbook)));

    render(<RunbookDetailView runbookId={runbookId} canEdit={false} onBack={vi.fn()} onNavigateToPage={vi.fn()} />);

    expect(await screen.findByRole("heading", { name: "Databaseherstel" })).toBeInTheDocument();
    expect(
      screen.getByText(/gewijzigd sinds de laatste validatie en moet opnieuw worden gevalideerd/)
    ).toBeInTheDocument();
    expect(screen.getByText("Doel")).toBeInTheDocument();
    // No terminal bridge, no command execution affordance of any kind
    // (docs/16-runbooks-and-adrs.md: "The platform never runs its commands.").
    expect(screen.queryByRole("button", { name: /uitvoeren/i })).not.toBeInTheDocument();
  });

  it("an editor can validate the runbook against its current revision, clearing the staleness warning", async () => {
    const validatedRunbook = { ...staleRunbook, isStale: false, lastValidatedAt: "2026-01-02T00:00:00Z", eTag: "2" };
    let validated = false;

    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.includes("/auth/csrf")) {
        return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      }
      if (init?.method === "POST" && input.includes("/validate")) {
        validated = true;
        return jsonResponse(validatedRunbook);
      }
      // The component re-fetches (GET) after a successful validate to refresh its
      // state — reflect the now-validated runbook from that point on.
      return jsonResponse(validated ? validatedRunbook : staleRunbook);
    });
    vi.stubGlobal("fetch", fetchMock);

    const user = userEvent.setup();
    render(<RunbookDetailView runbookId={runbookId} canEdit={true} onBack={vi.fn()} onNavigateToPage={vi.fn()} />);

    await screen.findByRole("heading", { name: "Databaseherstel" });
    await user.click(screen.getByRole("button", { name: "Valideren tegen huidige revisie" }));

    expect(await screen.findByText(/Laatst gevalideerd op/)).toBeInTheDocument();
    expect(screen.queryByText(/gewijzigd sinds de laatste validatie/)).not.toBeInTheDocument();
  });
});
