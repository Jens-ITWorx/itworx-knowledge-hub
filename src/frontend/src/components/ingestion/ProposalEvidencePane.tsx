import { MarkdownContent } from "../MarkdownContent";
import type { IngestionProposalDetail } from "../../api/intakeTypes";

export function ProposalEvidencePane({ detail }: { detail: IngestionProposalDetail }) {
  return <section className="ingestion-evidence-pane" aria-label="Bewijs en analyse">
    <section className="surface-panel ingestion-panel"><h2>Analyse en onderbouwing</h2><p className="field-hint">Machineanalyse (alleen-lezen)</p><MarkdownContent markdown={detail.analysis ?? ""} emptyMessage="Geen machineanalyse beschikbaar." /><p className="field-hint">Beoordelaarsnotitie</p><p>{detail.reviewerComment || "Nog geen beoordelaarsnotitie."}</p></section>
    <section className="surface-panel ingestion-panel"><h2>Citaties</h2>{detail.citations.length ? <ul className="proposal-citations">{detail.citations.map((citation) => <li key={`${citation.label}-${citation.pageId ?? "none"}`}><strong>{citation.label}</strong>{citation.excerpt && <span>{citation.excerpt}</span>}{citation.confidence != null && <span>Vertrouwen: {Math.round(citation.confidence * 100)}%</span>}</li>)}</ul> : <p className="empty-inline">Geen citaties beschikbaar.</p>}</section>
    <section className="surface-panel ingestion-panel"><h2>Waarschuwingen en conflicten</h2>{detail.warnings.length || detail.duplicateCandidates.length || detail.conflictCandidates.length ? <ul className="proposal-warnings">{detail.warnings.map((warning) => <li key={`${warning.code}-${warning.message}`}>{warning.message}</li>)}{detail.duplicateCandidates.map((candidate) => <li key={`duplicate-${candidate.pageId ?? candidate.title}`}>Mogelijk duplicaat: {candidate.title || "Niet beschikbaar"}</li>)}{detail.conflictCandidates.map((candidate) => <li key={`conflict-${candidate.pageId ?? candidate.title}`}>Tegenstrijdige pagina: {candidate.title || "Niet beschikbaar"}</li>)}</ul> : <p className="empty-inline">Geen waarschuwingen of conflicten.</p>}</section>
  </section>;
}
