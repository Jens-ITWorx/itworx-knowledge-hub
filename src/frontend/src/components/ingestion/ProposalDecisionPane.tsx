import { useState, type RefObject } from "react";
import type { IngestionProposalDetail } from "../../api/intakeTypes";

export type ProposalAction = "requestChanges" | "approve" | "reject" | "publish" | "retry";
export function ProposalDecisionPane({ detail, canMutate, pending, onAction, publishTriggerRef }: { detail: IngestionProposalDetail; canMutate: (action: ProposalAction) => boolean; pending: boolean; onAction: (action: ProposalAction, comment?: string) => Promise<void>; publishTriggerRef?: RefObject<HTMLButtonElement | null> }) {
  const [comment, setComment] = useState("");
  const sourceFailure = detail.sources.some((source) => /fail|error|reject|malware|blocked/i.test(source.scanResult));
  const blockedPublish = !canMutate("publish");
  return <section className="surface-panel ingestion-panel proposal-decision-pane" aria-labelledby="proposal-decision-heading"><h2 id="proposal-decision-heading">Beslissing</h2>
    {sourceFailure && <p className="ingestion-guard-message" role="alert">Bron vereist voor publicatie: minstens één bron heeft geen veilig scanresultaat.</p>}
    {!detail.etag?.trim() && <p className="ingestion-guard-message" role="alert">Een actuele voorstelversie is vereist.</p>}
    <label>Opmerking voor de beoordeling<textarea value={comment} onChange={(event) => setComment(event.target.value)} disabled={pending} /></label>
    <div className="proposal-actions"><button className="button secondary" type="button" disabled={!canMutate("requestChanges") || pending} onClick={() => { void onAction("requestChanges", comment); }}>Wijzigingen vragen</button><button className="button secondary" type="button" disabled={!canMutate("approve") || pending} onClick={() => { void onAction("approve", comment); }}>Goedkeuren</button><button className="button secondary" type="button" disabled={!canMutate("reject") || pending} onClick={() => { void onAction("reject", comment); }}>Afwijzen</button><button ref={publishTriggerRef} className="button primary" type="button" disabled={blockedPublish || pending} onClick={() => { void onAction("publish"); }}>Publiceren</button><button className="button secondary" type="button" disabled={!canMutate("retry") || pending} onClick={() => { void onAction("retry"); }}>Opnieuw analyseren</button></div>
  </section>;
}
