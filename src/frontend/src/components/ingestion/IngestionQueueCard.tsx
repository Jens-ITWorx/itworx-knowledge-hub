import { ArrowRight } from "lucide-react";
import type { JSX } from "react";
import { Link } from "react-router";
import type { IngestionProposalSummary, ProblemDetails } from "../../api/intakeTypes";
import { EmptyState } from "./EmptyState";
import { ErrorState } from "./ErrorState";
import { LoadingState } from "./LoadingState";
import { StatusBadge } from "./StatusBadge";

export function IngestionQueueCard({ enabled, items, loading, error, onRetry }: { enabled: boolean; items: IngestionProposalSummary[]; loading: boolean; error?: ProblemDetails; onRetry?: () => void }): JSX.Element {
  if (!enabled) return <></>;

  const count = items.length;
  const queueSummary = count === 0 ? "Geen voorstellen in de wachtrij" : `${count} ${count === 1 ? "voorstel" : "voorstellen"} in de wachtrij`;

  return <section className="surface-panel ingestion-queue-card" aria-label="Kennisintake">
    <div className="section-heading">
      <div><p className="eyebrow">Veilige verwerking</p><h2>Kennisintake</h2></div>
      <Link className="ingestion-queue-card__link" to="/knowledge/intake">Open intake<ArrowRight aria-hidden="true" size={15} /></Link>
    </div>
    {loading ? <LoadingState /> : error ? onRetry ? <ErrorState error={error} onRetry={onRetry} /> : <ErrorState error={error} /> : count === 0 ? <EmptyState message={queueSummary} /> : <><p className="ingestion-queue-card__summary" aria-live="polite" aria-atomic="true">{queueSummary}</p><ul className="ingestion-queue-card__list">{items.slice(0, 3).map((item) => <li key={item.id}><div><strong>{item.destination?.title ?? "Naamloos voorstel"}</strong><small>{item.sourceCount} {item.sourceCount === 1 ? "bron" : "bronnen"}</small></div><StatusBadge status={item.status} /></li>)}</ul></>}
  </section>;
}
