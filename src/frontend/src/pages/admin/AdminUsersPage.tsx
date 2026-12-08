import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { apiPatch, apiPost } from "../../api/client";
import type { IssueRecoveryTokenResponse } from "../../api/adminTypes";
import { adminQueryKeys, useAdminUsers } from "../../api/adminQueries";
import { copyText } from "../../lib/clipboard";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "../v2/RouteStates";

type RecoveryToken = { userEmail: string; token: string; expiresAt: string };

export default function AdminUsersPage() {
  useDocumentTitle("Gebruikersbeheer");
  const client = useQueryClient();
  const users = useAdminUsers();
  const [createOpen, setCreateOpen] = useState(false);
  const [recoveryToken, setRecoveryToken] = useState<RecoveryToken | null>(null);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  const invalidate = () => client.invalidateQueries({ queryKey: adminQueryKeys.users });
  const createMutation = useMutation({
    mutationFn: (body: { displayName: string; email: string; password: string; role: string }) => apiPost("/api/v1/admin/users", body),
    onSuccess: async () => { setCreateOpen(false); setMessage("Gebruiker is aangemaakt."); setError(null); await invalidate(); },
    onError: () => { setError("Gebruiker aanmaken is mislukt."); setMessage(null); }
  });
  const updateMutation = useMutation({
    mutationFn: ({ id, patch }: { id: string; email: string; patch: { role?: string; enabled?: boolean } }) => apiPatch(`/api/v1/admin/users/${id}`, patch),
    onSuccess: async () => { setMessage("Gebruiker bijgewerkt."); setError(null); await invalidate(); },
    onError: () => { setError("Gebruiker bijwerken is mislukt."); setMessage(null); }
  });
  const recoveryMutation = useMutation({
    mutationFn: ({ userId, userEmail }: { userId: string; userEmail: string }) => apiPost<IssueRecoveryTokenResponse>(`/api/v1/admin/users/${userId}/recovery-tokens`).then((response) => ({ ...response, userEmail })),
    onSuccess: (token) => { setRecoveryToken(token); setMessage(`Herstelcode voor ${token.userEmail} is aangemaakt. Deel hem veilig; hij wordt niet opnieuw getoond.`); setError(null); },
    onError: () => { setError("Herstelcode aanmaken is mislukt."); setMessage(null); }
  });

  if (users.isPending && !users.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState label="Gebruikers laden…" /></main>;
  if (users.isError && !users.data) return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState title="Gebruikers konden niet worden geladen." onRetry={() => void users.refetch()} /></main>;

  function submitCreate(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const data = new FormData(event.currentTarget);
      createMutation.mutate({ displayName: formString(data, "displayName").trim(), email: formString(data, "email").trim(), password: formString(data, "password"), role: formString(data, "role") || "Reader" });
  }

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-users-page">
    <PageHeader eyebrow="Beheer · Gebruikers" title="Gebruikers" description="Beheer lokale accounts, rollen en eenmalige herstelcodes." actions={<button type="button" className="button primary" onClick={() => setCreateOpen((open) => !open)}>{createOpen ? "Toevoegen sluiten" : "Gebruiker toevoegen"}</button>} />
    {message && <p role="status" className="form-success">{message}</p>}
    {error && <p role="alert" className="form-error-summary">{error}</p>}
    {createOpen && <form className="admin-form" onSubmit={submitCreate}>
      <h2>Gebruiker toevoegen</h2>
      <div className="field"><label htmlFor="admin-user-name">Naam</label><input id="admin-user-name" name="displayName" required maxLength={120} /></div>
      <div className="field"><label htmlFor="admin-user-email">E-mailadres</label><input id="admin-user-email" name="email" type="email" required maxLength={254} /></div>
      <div className="field"><label htmlFor="admin-user-password">Tijdelijk wachtwoord</label><input id="admin-user-password" name="password" type="password" minLength={12} required autoComplete="new-password" /></div>
      <div className="field"><label htmlFor="admin-user-role">Rol</label><select id="admin-user-role" name="role" defaultValue="Reader"><option value="Reader">Lezer</option><option value="Editor">Redacteur</option><option value="Administrator">Beheerder</option></select></div>
      <button type="submit" className="primary-action" disabled={createMutation.isPending}>{createMutation.isPending ? "Aanmaken…" : "Gebruiker aanmaken"}</button>
    </form>}
    {(users.data?.length ?? 0) === 0 ? <section className="surface-panel large-empty"><h2>Geen gebruikers gevonden</h2><p>Voeg een account toe om iemand toegang te geven.</p></section> : <div className="admin-list" aria-label="Gebruikerslijst">
      {users.data?.map((user) => <article className="admin-row" key={user.id}>
        <div><strong>{user.displayName}</strong><span>{user.email}</span><small>Laatst aangemeld: {formatDate(user.lastLoginAt)}</small></div>
        <label>Rol<select aria-label={`Rol voor ${user.email}`} value={user.role} disabled={updateMutation.isPending} onChange={(event) => updateMutation.mutate({ id: user.id, email: user.email, patch: { role: event.target.value } })}><option value="Reader">Lezer</option><option value="Editor">Redacteur</option><option value="Administrator">Beheerder</option></select></label>
        <label className="checkbox-field"><span>Actief</span><input aria-label={`Actieve status voor ${user.email}`} type="checkbox" checked={user.enabled} disabled={updateMutation.isPending} onChange={(event) => updateMutation.mutate({ id: user.id, email: user.email, patch: { enabled: event.target.checked } })} /></label>
        <button type="button" className="secondary-action" disabled={recoveryMutation.isPending} onClick={() => { setRecoveryToken(null); recoveryMutation.mutate({ userId: user.id, userEmail: user.email }); }}>{recoveryMutation.isPending ? "Aanmaken…" : "Herstelcode aanmaken"}</button>
      </article>)}
    </div>}
    {recoveryToken && <section className="admin-token-panel" aria-labelledby="recovery-token-title">
      <h2 id="recovery-token-title">Eenmalige herstelcode voor {recoveryToken.userEmail}</h2>
      <p>Deel deze code veilig. Geldig tot {formatDate(recoveryToken.expiresAt)}. De code wordt na het sluiten niet opnieuw getoond.</p>
      <code data-testid="recovery-token">{recoveryToken.token}</code>
      <div className="admin-token-actions"><button type="button" className="primary-action" onClick={() => void copyRecoveryToken(recoveryToken, setMessage, setError)}>Code kopiëren</button><button type="button" className="secondary-action" onClick={() => setRecoveryToken(null)}>Sluiten</button></div>
    </section>}
  </main>;
}

function formString(form: FormData, name: string) {
  const value = form.get(name);
  return typeof value === "string" ? value : "";
}

function formatDate(value: string | null) {
  return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Nog niet";
}

async function copyRecoveryToken(token: RecoveryToken, setMessage: (value: string | null) => void, setError: (value: string | null) => void) {
  if (await copyText(token.token)) setMessage("Herstelcode naar het klembord gekopieerd.");
  else setError("Kopiëren is mislukt. Selecteer en kopieer de herstelcode voordat je dit scherm verlaat.");
}
