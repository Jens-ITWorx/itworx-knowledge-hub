import { useEffect, useId, useState } from "react";
import type { FormEvent, KeyboardEvent as ReactKeyboardEvent } from "react";
import { apiPost, ApiError } from "../api/client";
import { externalLoginHref, externalSignInMessage, getExternalLoginProviders, type ExternalLoginProvider } from "../api/externalLogin";
import type { SessionResponse } from "../api/types";
import { useSession } from "../auth/session-context";
import { AuthShell } from "../components/AuthShell";

/** Matches the server-side minimum in RecoveryRedeemRequest (docs/api/openapi.yaml). */
const MINIMUM_PASSWORD_LENGTH = 12;

/**
 * Detects Caps Lock from the event that is already being handled, rather than tracking
 * a global key state: it stays correct when the window regains focus with Caps Lock
 * already on, which a keydown/keyup tally does not.
 */
function capsLockFrom(event: ReactKeyboardEvent<HTMLInputElement>): boolean {
  return typeof event.getModifierState === "function" && event.getModifierState("CapsLock");
}

export function LoginPage() {
  const { refresh } = useSession();
  const headingId = useId();
  const emailId = useId();
  const passwordId = useId();
  const tokenId = useId();
  const newPasswordId = useId();
  const confirmPasswordId = useId();

  const [mode, setMode] = useState<"signin" | "recovery">("signin");
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [showPassword, setShowPassword] = useState(false);
  const [capsLock, setCapsLock] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const [providers, setProviders] = useState<ExternalLoginProvider[]>([]);
  // Captured once: the server appends ?extern=<code> after a failed provider sign-in.
  const [externalCode] = useState(() => new URLSearchParams(window.location.search).get("extern"));

  useEffect(() => {
    if (externalCode) {
      const url = new URL(window.location.href);
      url.searchParams.delete("extern");
      window.history.replaceState(window.history.state, "", `${url.pathname}${url.search}${url.hash}`);
    }
  }, [externalCode]);

  useEffect(() => {
    const controller = new AbortController();
    getExternalLoginProviders(controller.signal)
      .then(setProviders)
      .catch(() => setProviders([]));
    return () => controller.abort();
  }, []);

  const externalError = externalCode && mode === "signin" && !error
    ? externalSignInMessage(`?extern=${encodeURIComponent(externalCode)}`, providers[0]?.displayName)
    : null;

  const [recoveryToken, setRecoveryToken] = useState("");
  const [newPassword, setNewPassword] = useState("");
  const [confirmPassword, setConfirmPassword] = useState("");

  function switchMode(next: "signin" | "recovery") {
    setMode(next);
    setError(null);
    setNotice(null);
    setCapsLock(false);
    setPassword("");
    setRecoveryToken("");
    setNewPassword("");
    setConfirmPassword("");
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setNotice(null);
    setSubmitting(true);

    try {
      await apiPost<SessionResponse>("/api/v1/auth/login", { email, password });
      await refresh();
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 429) {
        setError("Te veel mislukte aanmeldpogingen. Probeer het later opnieuw.");
      } else {
        setError("E-mailadres of wachtwoord is onjuist.");
      }
    } finally {
      setSubmitting(false);
    }
  }

  async function handleRecovery(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setError(null);
    setNotice(null);

    if (newPassword !== confirmPassword) {
      setError("De twee wachtwoorden zijn niet gelijk.");
      return;
    }
    if (newPassword.length < MINIMUM_PASSWORD_LENGTH) {
      setError(`Kies een wachtwoord van minstens ${MINIMUM_PASSWORD_LENGTH} tekens.`);
      return;
    }

    setSubmitting(true);
    try {
      await apiPost("/api/v1/auth/recovery/redeem", {
        token: recoveryToken.trim(),
        newPassword,
      });
      switchMode("signin");
      setNotice("Het wachtwoord is ingesteld. Meld u aan met het nieuwe wachtwoord.");
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 429) {
        setError("Te veel pogingen. Probeer het later opnieuw.");
      } else if (caught instanceof ApiError && caught.status === 422) {
        setError("Dit wachtwoord is geweigerd. Kies een langer of minder voorspelbaar wachtwoord.");
      } else {
        setError("De herstelcode is ongeldig of verlopen. Vraag een beheerder om een nieuwe.");
      }
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <main id="main-content" tabIndex={-1}>
      <AuthShell>
        <div className="auth-card">
          <p className="eyebrow">ItWorx Knowledge Hub</p>
          <h1 id={headingId}>{mode === "signin" ? "Aanmelden" : "Herstelcode gebruiken"}</h1>

          {(error ?? externalError) && (
            <div className="form-error-summary" role="alert">
              {error ?? externalError}
            </div>
          )}
          {notice && (
            <div className="form-success" role="status">
              {notice}
            </div>
          )}

          {mode === "signin" ? (
            <>
              {providers.length > 0 && (
                <div className="external-login">
                  {providers.map((provider) => (
                    <a key={provider.id} className="secondary-action external-login-button" href={externalLoginHref(provider, window.location)}>
                      Aanmelden met {provider.displayName}
                    </a>
                  ))}
                  <p className="external-login-divider">of met uw e-mailadres</p>
                </div>
              )}
              <form onSubmit={(event) => { void handleSubmit(event); }} aria-labelledby={headingId} noValidate>
                <div className="field">
                  <label htmlFor={emailId}>E-mailadres</label>
                  <input
                    id={emailId}
                    name="email"
                    type="email"
                    autoComplete="username"
                    required
                    value={email}
                    onChange={(event) => setEmail(event.target.value)}
                  />
                </div>

                <div className="field">
                  <label htmlFor={passwordId}>Wachtwoord</label>
                  <span className="password-input-wrap">
                    <input
                      id={passwordId}
                      name="password"
                      type={showPassword ? "text" : "password"}
                      autoComplete="current-password"
                      required
                      value={password}
                      onChange={(event) => setPassword(event.target.value)}
                      onKeyUp={(event) => setCapsLock(capsLockFrom(event))}
                      onKeyDown={(event) => setCapsLock(capsLockFrom(event))}
                      onBlur={() => setCapsLock(false)}
                    />
                    <button
                      type="button"
                      className="password-visibility-toggle"
                      aria-label={showPassword ? "Wachtwoord verbergen" : "Wachtwoord tonen"}
                      aria-pressed={showPassword}
                      onClick={() => setShowPassword((visible) => !visible)}
                    >
                      {showPassword ? "Verberg" : "Toon"}
                    </button>
                  </span>
                  {capsLock && (
                    <p className="field-hint caps-lock-hint" role="status">
                      Caps Lock staat aan.
                    </p>
                  )}
                </div>

                <button type="submit" className="primary-action" disabled={submitting}>
                  {submitting ? "Bezig met aanmelden…" : "Aanmelden"}
                </button>
              </form>

              {/* An administrator can already issue a single-use recovery code from
                  Beheer, but until now the only way to redeem one was a raw API call.
                  This is that screen. */}
              <p className="field-hint auth-recovery-hint">
                Geen toegang meer?{" "}
                <button type="button" className="link-button" onClick={() => switchMode("recovery")}>
                  Gebruik een herstelcode
                </button>{" "}
                die een beheerder voor u heeft aangemaakt.
              </p>
            </>
          ) : (
            <>
              <form onSubmit={(event) => { void handleRecovery(event); }} aria-labelledby={headingId} noValidate>
                <div className="field">
                  <label htmlFor={tokenId}>Herstelcode</label>
                  <input
                    id={tokenId}
                    name="recoveryToken"
                    type="text"
                    autoComplete="one-time-code"
                    spellCheck={false}
                    required
                    value={recoveryToken}
                    onChange={(event) => setRecoveryToken(event.target.value)}
                  />
                  <p className="field-hint">
                    Eenmalig te gebruiken en één uur geldig, aangemaakt door een beheerder in Beheer.
                  </p>
                </div>

                <div className="field">
                  <label htmlFor={newPasswordId}>Nieuw wachtwoord</label>
                  <span className="password-input-wrap">
                    <input
                      id={newPasswordId}
                      name="newPassword"
                      type={showPassword ? "text" : "password"}
                      autoComplete="new-password"
                      required
                      minLength={MINIMUM_PASSWORD_LENGTH}
                      value={newPassword}
                      onChange={(event) => setNewPassword(event.target.value)}
                      onKeyUp={(event) => setCapsLock(capsLockFrom(event))}
                      onKeyDown={(event) => setCapsLock(capsLockFrom(event))}
                      onBlur={() => setCapsLock(false)}
                    />
                    <button
                      type="button"
                      className="password-visibility-toggle"
                      aria-label={showPassword ? "Wachtwoord verbergen" : "Wachtwoord tonen"}
                      aria-pressed={showPassword}
                      onClick={() => setShowPassword((visible) => !visible)}
                    >
                      {showPassword ? "Verberg" : "Toon"}
                    </button>
                  </span>
                  <p className="field-hint">Minstens {MINIMUM_PASSWORD_LENGTH} tekens.</p>
                  {capsLock && (
                    <p className="field-hint caps-lock-hint" role="status">
                      Caps Lock staat aan.
                    </p>
                  )}
                </div>

                <div className="field">
                  <label htmlFor={confirmPasswordId}>Nieuw wachtwoord herhalen</label>
                  <input
                    id={confirmPasswordId}
                    name="confirmPassword"
                    type={showPassword ? "text" : "password"}
                    autoComplete="new-password"
                    required
                    value={confirmPassword}
                    onChange={(event) => setConfirmPassword(event.target.value)}
                  />
                </div>

                <button type="submit" className="primary-action" disabled={submitting}>
                  {submitting ? "Bezig met instellen…" : "Wachtwoord instellen"}
                </button>
              </form>

              <p className="field-hint auth-recovery-hint">
                <button type="button" className="link-button" onClick={() => switchMode("signin")}>
                  Terug naar aanmelden
                </button>
              </p>
            </>
          )}
        </div>
      </AuthShell>
    </main>
  );
}
