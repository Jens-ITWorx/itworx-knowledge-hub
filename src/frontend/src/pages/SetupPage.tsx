import { useId, useState } from "react";
import type { FormEvent } from "react";
import { apiPost, ApiError } from "../api/client";
import type { CompleteSetupResponse } from "../api/setupTypes";
import { useSession } from "../auth/session-context";
import { AuthShell } from "../components/AuthShell";

export function SetupPage() {
  const { refresh } = useSession();
  const headingId = useId();
  const workspaceId = useId();
  const nameId = useId();
  const emailId = useId();
  const passwordId = useId();
  const confirmId = useId();
  const errorId = useId();

  const [workspaceName, setWorkspaceName] = useState("ItWorx Kennisbank");
  const [displayName, setDisplayName] = useState("");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);

    if (password !== confirmPassword) {
      setError("De wachtwoorden komen niet overeen.");
      return;
    }

    setSubmitting(true);
    try {
      await apiPost<CompleteSetupResponse>("/api/v1/setup/complete", {
        workspaceName,
        displayName,
        email,
        password
      });
      await refresh();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Installatie is mislukt. Probeer het opnieuw.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main id="main-content" tabIndex={-1}>
      <AuthShell>
        <div className="auth-card">
          <p className="eyebrow">Eerste installatie</p>
          <h1 id={headingId}>ItWorx Knowledge Hub instellen</h1>
          <p className="auth-intro">
            Deze installatie heeft nog geen eigenaar. Vul de gegevens van de eerste
            beheerder in om de installatie te voltooien.
          </p>

          {error && (
            <div className="form-error-summary" role="alert" id={errorId}>
              {error}
            </div>
          )}

          <form onSubmit={(event) => { void handleSubmit(event); }} aria-labelledby={headingId} noValidate>

          <div className="field">
            <label htmlFor={workspaceId}>Naam van de werkruimte</label>
            <input
              id={workspaceId}
              name="workspaceName"
              type="text"
              required
              value={workspaceName}
              onChange={(event) => setWorkspaceName(event.target.value)}
            />
          </div>

          <div className="field">
            <label htmlFor={nameId}>Naam van de eigenaar</label>
            <input
              id={nameId}
              name="displayName"
              type="text"
              autoComplete="name"
              required
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>

          <div className="field">
            <label htmlFor={emailId}>E-mailadres</label>
            <input
              id={emailId}
              name="email"
              type="email"
              autoComplete="email"
              required
              value={email}
              onChange={(event) => setEmail(event.target.value)}
            />
          </div>

          <div className="field">
            <label htmlFor={passwordId}>Wachtwoord</label>
            <input
              id={passwordId}
              name="password"
              type="password"
              autoComplete="new-password"
              minLength={12}
              required
              value={password}
              onChange={(event) => setPassword(event.target.value)}
            />
            <p className="field-hint">Minimaal 12 tekens. Een wachtwoordzin mag gerust langer zijn.</p>
          </div>

          <div className="field">
            <label htmlFor={confirmId}>Bevestig wachtwoord</label>
            <input
              id={confirmId}
              name="confirmPassword"
              type="password"
              autoComplete="new-password"
              minLength={12}
              required
              value={confirmPassword}
              onChange={(event) => setConfirmPassword(event.target.value)}
            />
          </div>

          <button type="submit" className="primary-action" disabled={submitting}>
            {submitting ? "Bezig met installeren…" : "Installatie voltooien"}
          </button>
          </form>
        </div>
      </AuthShell>
    </main>
  );
}
