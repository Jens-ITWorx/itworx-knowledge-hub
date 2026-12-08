import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import type { IngestionProposalStatus } from "../../api/intakeTypes";
import { StatusBadge } from "./StatusBadge";

const statuses: Array<[IngestionProposalStatus, string]> = [
  ["Received", "Ontvangen"],
  ["Analyzing", "Wordt geanalyseerd"],
  ["ReadyForReview", "Klaar voor beoordeling"],
  ["ChangesRequested", "Wijzigingen gevraagd"],
  ["Approved", "Goedgekeurd"],
  ["Publishing", "Wordt gepubliceerd"],
  ["Published", "Gepubliceerd"],
  ["Rejected", "Afgewezen"],
  ["Failed", "Mislukt"],
];

describe("StatusBadge", () => {
  it.each(statuses)("renders the Dutch text and icon cue for %s", (status, label) => {
    render(<StatusBadge status={status} />);

    expect(screen.getByRole("status")).toHaveTextContent(label);
    expect(screen.getByRole("img", { hidden: true })).toBeInTheDocument();
  });

  it("uses an explicit label without dropping the non-colour icon cue", () => {
    render(<StatusBadge status="Received" label="Nieuw binnengekomen" />);

    expect(screen.getByRole("status")).toHaveTextContent("Nieuw binnengekomen");
    expect(screen.getByRole("img", { hidden: true })).toBeInTheDocument();
  });

  it("falls back safely for an additive status", () => {
    render(<StatusBadge status={"QueuedByFutureVersion" as IngestionProposalStatus} />);

    expect(screen.getByRole("status")).toHaveTextContent("Onbekende status");
    expect(screen.getByRole("img", { hidden: true })).toBeInTheDocument();
  });
});
