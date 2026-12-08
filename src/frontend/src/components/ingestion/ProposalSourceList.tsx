import type { IngestionSourceResult } from "../../api/intakeTypes";

export function ProposalSourceList({ sources }: { sources: IngestionSourceResult[] }) {
  return <section className="surface-panel ingestion-panel" aria-labelledby="proposal-sources-heading">
    <h2 id="proposal-sources-heading">Bronnen en herkomst</h2>
    {sources.length === 0 ? <p className="empty-inline">Geen bronbeschrijvingen beschikbaar.</p> : <ul className="proposal-source-list">{sources.map((source) => <li key={source.id}>
      <strong>{source.fileName}</strong><span>{source.mimeType} · {source.byteSize.toLocaleString("nl-BE")} bytes</span>
      <span>Scanresultaat: {source.scanResult}</span><code>SHA-256: {source.digestSha256}</code>
    </li>)}</ul>}
  </section>;
}
