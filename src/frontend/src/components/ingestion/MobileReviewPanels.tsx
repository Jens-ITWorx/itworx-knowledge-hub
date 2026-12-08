import type { JSX } from "react";
import type { IngestionProposalDetail } from "../../api/intakeTypes";
import { IngestionProgress } from "./IngestionProgress";

type ReviewStep = "sources" | "evidence" | "decision";
const steps: Array<{ id: ReviewStep; label: string }> = [
  { id: "sources", label: "Bronnen" },
  { id: "evidence", label: "Onderbouwing" },
  { id: "decision", label: "Beslissing" },
];

export function MobileReviewPanels({ detail, step, onStepChange }: { detail: IngestionProposalDetail; step: ReviewStep; onStepChange: (step: ReviewStep) => void }): JSX.Element {
  const index = steps.findIndex((item) => item.id === step);
  const current = steps[index] ?? { id: "sources" as const, label: "Bronnen" };
  const previous = steps[index - 1];
  const next = steps[index + 1];

  return <nav className="mobile-review-navigator" aria-label="Stappen voor voorstelbeoordeling">
    <IngestionProgress step={index + 1} total={steps.length} label={current.label} />
    <p className="mobile-review-summary">Voorstelrevisie {detail.revisionNumber} · {detail.sources.length} bron{detail.sources.length === 1 ? "" : "nen"}</p>
    <div className="mobile-review-controls">
      <button className="button secondary" type="button" disabled={!previous} onClick={() => previous && onStepChange(previous.id)}>Vorige stap</button>
      <button className="button primary" type="button" disabled={!next} onClick={() => next && onStepChange(next.id)}>Volgende stap</button>
    </div>
  </nav>;
}
