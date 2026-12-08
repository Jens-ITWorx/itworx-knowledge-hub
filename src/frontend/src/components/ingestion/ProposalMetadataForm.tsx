import { useRef, useState } from "react";
import type { IngestionProposalDetail } from "../../api/intakeTypes";

type ProposalMetadataFormProps = { detail: IngestionProposalDetail; disabled: boolean; onSave: (patch: { manifest?: string; rationale?: string }) => Promise<void> };

export function ProposalMetadataForm({ detail, disabled, onSave }: ProposalMetadataFormProps) {
  return <ProposalMetadataFormFields key={detail.etag} detail={detail} disabled={disabled} onSave={onSave} />;
}

function ProposalMetadataFormFields({ detail, disabled, onSave }: ProposalMetadataFormProps) {
  const [manifest, setManifest] = useState(detail.manifest); const [rationale, setRationale] = useState(detail.reviewerComment ?? ""); const [saving, setSaving] = useState(false); const [manifestError, setManifestError] = useState(false); const manifestRef = useRef<HTMLTextAreaElement>(null);
  const dirty = manifest !== detail.manifest || rationale !== (detail.reviewerComment ?? "");
  const submit = (event: React.FormEvent<HTMLFormElement>) => { event.preventDefault(); if (!manifest.trim()) { setManifestError(true); manifestRef.current?.focus(); return; } if (!dirty || disabled || saving) return; setSaving(true); void onSave({ ...(manifest !== detail.manifest ? { manifest } : {}), ...(rationale !== (detail.reviewerComment ?? "") ? { rationale } : {}) }).finally(() => setSaving(false)); };
  return <section className="surface-panel ingestion-panel" aria-labelledby="proposal-metadata-heading"><h2 id="proposal-metadata-heading">Bestemming en beoordeling</h2>
    <dl className="fact-list"><div><dt>Bestemming</dt><dd>{detail.destination?.title || "Niet beschikbaar"}</dd></div><div><dt>Documenttype</dt><dd>{detail.metadata.documentType || "Niet beschikbaar"}</dd></div><div><dt>Documentstatus</dt><dd>{detail.metadata.documentStatus || "Niet beschikbaar"}</dd></div><div><dt>Verwachte paginaversie</dt><dd>Verwachte paginaversie: {detail.expectedTargetETag || "Niet van toepassing"}</dd></div></dl>
    <form className="proposal-edit-form" onSubmit={submit}><label>Voorstel (beoordelaar)<textarea ref={manifestRef} value={manifest} disabled={disabled} aria-invalid={manifestError || undefined} aria-describedby={manifestError ? "proposal-manifest-error" : undefined} onChange={(event) => { setManifest(event.target.value); if (manifestError && event.target.value.trim()) setManifestError(false); }} /></label>{manifestError && <p id="proposal-manifest-error" role="alert">Een voorstel mag niet leeg zijn.</p>}<label>Onderbouwing (beoordelaar)<textarea value={rationale} disabled={disabled} onChange={(event) => setRationale(event.target.value)} /></label><button className="button secondary" type="submit" disabled={disabled || !dirty || saving}>{saving ? "Opslaan…" : "Wijzigingen opslaan"}</button>{dirty && <p role="status">Niet-opgeslagen beoordelaarswijzigingen.</p>}</form>
  </section>;
}
