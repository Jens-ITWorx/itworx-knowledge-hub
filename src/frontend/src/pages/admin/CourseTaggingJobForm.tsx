import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Link, useNavigate } from "react-router";
import { apiPost } from "../../api/client";
import { adminQueryKeys } from "../../api/adminQueries";
import type { AdminJob } from "../../api/platformTypes";

const pageIdPattern = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;

export function CourseTaggingJobForm() {
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [rootPageId, setRootPageId] = useState("");
  const [tag, setTag] = useState("");
  const [confirmed, setConfirmed] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const createJob = useMutation({
    mutationFn: () => apiPost<AdminJob>("/api/v1/jobs/course-tagging", { rootPageId: rootPageId.trim(), tag: tag.trim().toLowerCase() }, { "Idempotency-Key": createIdempotencyKey() }),
    onSuccess: async (job) => {
      setError(null);
      await queryClient.invalidateQueries({ queryKey: adminQueryKeys.jobs });
      await navigate(`/admin/jobs?jobId=${encodeURIComponent(job.id)}`);
    },
    onError: () => setError("De cursustagtaak kon niet worden ingepland. Controleer het pagina-ID en probeer opnieuw.")
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    if (!pageIdPattern.test(rootPageId.trim())) {
      setError("Voer een geldig pagina-ID in.");
      return;
    }
    const normalizedTag = tag.trim().toLowerCase();
    if (normalizedTag.length < 1 || normalizedTag.length > 64 || Array.from(normalizedTag).some((character) => {
      const code = character.charCodeAt(0);
      return code <= 0x1f || code === 0x7f;
    })) {
      setError("Een cursustag moet 1 tot 64 tekens bevatten en mag geen controletekens bevatten.");
      return;
    }
    if (!confirmed) {
      setError("Bevestig dat de tag aan de volledige paginastructuur mag worden toegevoegd.");
      return;
    }
    createJob.mutate();
  }

  return <section className="surface-panel admin-section" aria-labelledby="course-tagging-title">
    <div className="section-heading"><div><p className="eyebrow">Achtergrondtaak</p><h2 id="course-tagging-title">Cursustag aan paginastructuur toevoegen</h2><p>De server neemt bij het inplannen een momentopname van de hoofdpagina en alle niet-verwijderde onderliggende pagina's. Bestaande tags blijven behouden; reeds aanwezige tags en pagina's met de taglimiet worden overgeslagen.</p></div></div>
    {error && <p role="alert" className="form-error-summary">{error}</p>}
    <form className="admin-form admin-course-tagging-form" onSubmit={submit}>
      <div className="field"><label htmlFor="course-root-page-id">ID van de hoofdpagina</label><input id="course-root-page-id" value={rootPageId} onChange={(event) => setRootPageId(event.target.value)} autoCapitalize="none" spellCheck={false} required maxLength={36} placeholder="00000000-0000-0000-0000-000000000000" /></div>
      <div className="field"><label htmlFor="course-tag-value">Cursustag</label><input id="course-tag-value" value={tag} onChange={(event) => setTag(event.target.value)} autoCapitalize="none" spellCheck={false} required maxLength={64} /><small>De server verwijdert witruimte aan de randen en zet de tag om naar kleine letters.</small></div>
      <label className="checkbox-field"><input type="checkbox" checked={confirmed} onChange={(event) => setConfirmed(event.target.checked)} /><span>Ik bevestig dat deze tag aan de volledige paginastructuur wordt toegevoegd.</span></label>
      <button type="submit" className="primary-action" disabled={createJob.isPending || !confirmed}>{createJob.isPending ? "Taak inplannen…" : "Cursustagtaak inplannen"}</button>
    </form>
    <p className="secondary-text">Volg voortgang en annulering in <Link to="/admin/jobs">Achtergrondtaken</Link>.</p>
  </section>;
}

function createIdempotencyKey() {
  return globalThis.crypto?.randomUUID?.() ?? `job-${Date.now()}-${Math.random().toString(16).slice(2)}`;
}
