import type { IngestionReviewerHistory } from "../../api/intakeTypes";

export function ProposalReviewHistory({ revisions }: { revisions: IngestionReviewerHistory[] }) {
  return <section className="surface-panel ingestion-panel" aria-labelledby="proposal-history-heading"><h2 id="proposal-history-heading">Beoordelingsgeschiedenis</h2>
    {revisions.length === 0 ? <p className="empty-inline">Nog geen beoordelingsgeschiedenis.</p> : <ol className="proposal-history">{revisions.map((revision) => <li key={`${revision.revisionNumber}-${revision.operation}`}><strong>Revisie {revision.revisionNumber}</strong><span>{revision.operation}</span><span>{revision.status} · {new Date(revision.occurredAt).toLocaleString("nl-BE")}</span>{revision.comment && <span>Opmerking: {revision.comment}</span>}</li>)}</ol>}
  </section>;
}
