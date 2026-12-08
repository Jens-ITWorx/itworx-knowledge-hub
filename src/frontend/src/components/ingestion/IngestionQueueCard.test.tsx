import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { IngestionProposalSummary } from "../../api/intakeTypes";
import { IngestionQueueCard } from "./IngestionQueueCard";

const proposal = (id: string): IngestionProposalSummary => ({
  id,
  correlationId: `correlation-${id}`,
  status: "ReadyForReview",
  revisionNumber: 1,
  sourceCount: 1,
  submitterId: "reviewer-1",
  createdAt: "2026-09-20T10:00:00Z",
  destination: { pageId: null, parentPageId: null, title: `Voorstel ${id}` },
  metadata: { documentType: "runbook", documentStatus: null, projectId: null, risk: "low" },
  mutationKind: "CreatePage",
});

function renderCard(props: Partial<React.ComponentProps<typeof IngestionQueueCard>> = {}) {
  return render(<MemoryRouter><IngestionQueueCard enabled items={[]} loading={false} {...props} /></MemoryRouter>);
}

describe("IngestionQueueCard", () => {
  it("does not render when the server session feature is disabled", () => {
    renderCard({ enabled: false });

    expect(screen.queryByRole("region", { name: "Kennisintake" })).not.toBeInTheDocument();
  });

  it.each([
    [[], "Geen voorstellen in de wachtrij"],
    [[proposal("one")], "1 voorstel in de wachtrij"],
    [[proposal("one"), proposal("two")], "2 voorstellen in de wachtrij"],
  ] as const)("reports the queue count", (items, summary) => {
    renderCard({ items: [...items] });

    expect(screen.getByRole("region", { name: "Kennisintake" })).toHaveTextContent(summary);
  });

  it("uses a polite live announcement while the queue is loading", () => {
    renderCard({ loading: true });

    expect(screen.getByRole("status")).toHaveAttribute("aria-live", "polite");
    expect(screen.getByRole("status")).toHaveTextContent("Intakewachtrij wordt geladen");
  });

  it("uses associated error text and a named retry action", async () => {
    const user = userEvent.setup();
    const onRetry = vi.fn();
    renderCard({ error: { title: "Dienst niet bereikbaar", detail: "Probeer het later opnieuw." }, onRetry });

    const alert = screen.getByRole("alert");
    expect(alert).toHaveAttribute("aria-describedby");
    expect(alert).toHaveTextContent("Probeer het later opnieuw.");
    await user.click(screen.getByRole("button", { name: "Intakewachtrij opnieuw laden" }));
    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("links to the canonical intake route and can receive keyboard focus", () => {
    renderCard({ items: [proposal("one")] });

    const link = screen.getByRole("link", { name: "Open intake" });
    expect(link).toHaveAttribute("href", "/knowledge/intake");
    link.focus();
    expect(link).toHaveFocus();
  });
});
