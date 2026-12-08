import { RefreshCw, TriangleAlert } from "lucide-react";
import type { JSX } from "react";
import { useId } from "react";
import type { ProblemDetails } from "../../api/intakeTypes";

export function ErrorState({ error, onRetry }: { error: ProblemDetails; onRetry?: () => void }): JSX.Element {
  const descriptionId = useId();
  const message = error.detail ?? error.title ?? "De intakewachtrij is niet bereikbaar.";

  return <div className="ingestion-state error" role="alert" aria-live="assertive" aria-atomic="true" aria-describedby={descriptionId}><TriangleAlert aria-hidden="true" size={20} /><span id={descriptionId}>{message}</span>{onRetry && <button type="button" className="button secondary" onClick={onRetry}><RefreshCw aria-hidden="true" size={15} />Intakewachtrij opnieuw laden</button>}</div>;
}
