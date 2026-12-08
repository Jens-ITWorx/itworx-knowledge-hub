import { LoaderCircle } from "lucide-react";
import type { JSX } from "react";

export function LoadingState({ label = "Intakewachtrij wordt geladen…" }: { label?: string }): JSX.Element {
  return <div className="ingestion-state" role="status" aria-live="polite" aria-atomic="true"><LoaderCircle className="spin" aria-hidden="true" size={20} /><span>{label}</span></div>;
}
