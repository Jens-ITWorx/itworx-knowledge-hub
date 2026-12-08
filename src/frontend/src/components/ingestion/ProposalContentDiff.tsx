import type { IngestionDiff, IngestionMutationKind } from "../../api/intakeTypes";

export function ProposalContentDiff({ diff, mutationKind }: { diff: IngestionDiff | null; mutationKind: IngestionMutationKind | null }) {
  return <section className="surface-panel ingestion-panel" aria-labelledby="proposal-diff-heading"><h2 id="proposal-diff-heading">Voorgestelde inhoud</h2>
    <p>{mutationKind === "UpdatePage" ? "Bestaande pagina bijwerken" : mutationKind === "CreatePage" ? "Nieuwe pagina maken" : "Effect niet beschikbaar"}</p>
    {diff?.summary && <p>{diff.summary}</p>}
    {diff ? <div className="proposal-diff"><article><h3>Huidige inhoud</h3><pre>{diff.before || (mutationKind === "CreatePage" ? "Nieuwe pagina heeft nog geen bestaande inhoud." : "Huidige pagina-inhoud is niet beschikbaar.")}</pre></article><article><h3>Nieuwe inhoud</h3><pre>{diff.after || "Geen voorgestelde inhoud"}</pre></article></div> : <p className="empty-inline">Geen inhoudsverschil beschikbaar.</p>}
  </section>;
}
