import type { JSX } from "react";

export function IngestionProgress({ step, total, label }: { step: number; total: number; label: string }): JSX.Element {
  return <p className="ingestion-progress" data-testid="ingestion-progress" role="status" aria-live="polite">Stap {step} van {total}: {label}</p>;
}
