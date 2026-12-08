import { Link } from "react-router";
import type { IngestionProposalDetail } from "../../api/intakeTypes";
import { StatusBadge } from "./StatusBadge";

export function ProposalQueuePane({ detail }: { detail: IngestionProposalDetail }) {
  return <aside className="surface-panel ingestion-panel proposal-queue-pane" aria-label="Voorsteloverzicht"><p className="eyebrow">Kennisintake</p><h1>Voorstel beoordelen</h1><StatusBadge status={detail.status} /><dl className="fact-list"><div><dt>Voorstelrevisie</dt><dd>{detail.revisionNumber}</dd></div><div><dt>Bronnen</dt><dd>{detail.sources.length}</dd></div><div><dt>Referentie</dt><dd>{detail.correlationId}</dd></div></dl><Link className="button secondary" to="/knowledge/intake">Terug naar wachtrij</Link></aside>;
}
