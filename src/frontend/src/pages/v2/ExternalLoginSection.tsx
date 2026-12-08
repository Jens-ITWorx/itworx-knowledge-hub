import { KeyRound } from "lucide-react";
import { useEffect, useState } from "react";
import { ApiError } from "../../api/client";
import {
  externalLinkMessage,
  getExternalLoginLinks,
  startExternalLoginLink,
  unlinkExternalLogin,
  type ExternalLoginLink,
  type LinkMessage
} from "../../api/externalLogin";

/**
 * Lets the signed-in person link or unlink their account at the external sign-in
 * provider (ADR-043). Hidden entirely when the operator configured no provider and
 * nothing is linked.
 */
export function ExternalLoginSection() {
  const [links, setLinks] = useState<ExternalLoginLink[] | null>(null);
  const [loadFailed, setLoadFailed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [confirmingUnlink, setConfirmingUnlink] = useState(false);
  // Captured once: the server appends ?koppeling=<code> after a link round trip.
  const [linkCode] = useState(() => new URLSearchParams(window.location.search).get("koppeling"));
  const [message, setMessage] = useState<LinkMessage | null>(null);

  useEffect(() => {
    if (linkCode) {
      const url = new URL(window.location.href);
      url.searchParams.delete("koppeling");
      window.history.replaceState(window.history.state, "", `${url.pathname}${url.search}${url.hash}`);
    }
  }, [linkCode]);

  useEffect(() => {
    const controller = new AbortController();
    getExternalLoginLinks(controller.signal)
      .then((items) => {
        setLinks(items);
        if (linkCode) setMessage(externalLinkMessage(`?koppeling=${encodeURIComponent(linkCode)}`, items[0]?.displayName));
      })
      .catch((caught: unknown) => {
        if (caught instanceof DOMException && caught.name === "AbortError") return;
        setLoadFailed(true);
      });
    return () => controller.abort();
  }, [linkCode]);

  if (loadFailed) {
    return <section className="settings-section" aria-labelledby="external-login-heading">
      <div className="settings-copy"><KeyRound size={19} /><div><h2 id="external-login-heading">Externe aanmelding</h2></div></div>
      <p className="form-error-summary" role="alert">De koppelingen konden niet worden geladen. Vernieuw de pagina om het opnieuw te proberen.</p>
    </section>;
  }

  if (!links || links.length === 0) return null;

  async function link(provider: string) {
    setBusy(true);
    setMessage(null);
    try {
      await startExternalLoginLink(provider);
    } catch {
      setBusy(false);
      setMessage({ tone: "error", text: "Koppelen kon niet worden gestart. Probeer het opnieuw." });
    }
  }

  async function unlink(item: ExternalLoginLink) {
    setBusy(true);
    setMessage(null);
    try {
      await unlinkExternalLogin(item.provider);
      setLinks((current) => current?.map((entry) => entry.provider === item.provider ? { ...entry, linked: false } : entry) ?? null);
      setMessage({ tone: "success", text: `De koppeling met ${item.displayName} is verwijderd. Aanmelden met uw e-mailadres blijft werken.` });
    } catch (caught) {
      const offline = caught instanceof ApiError && caught.status === 0;
      setMessage({ tone: "error", text: offline ? "Geen verbinding met de server. Probeer het opnieuw." : "Ontkoppelen is mislukt. Probeer het opnieuw." });
    } finally {
      setBusy(false);
      setConfirmingUnlink(false);
    }
  }

  return <section className="settings-section" aria-labelledby="external-login-heading">
    <div className="settings-copy"><KeyRound size={19} /><div>
      <h2 id="external-login-heading">Externe aanmelding</h2>
      <p>Koppel uw account één keer, daarna meldt u zich aan zonder apart wachtwoord. Uw wachtwoord blijft werken als terugvaloptie.</p>
    </div></div>
    <div className="preference-stack">
      <div role="status" aria-live="polite">
        {message && <p className={message.tone === "success" ? "form-success" : "form-error-summary"}>{message.text}</p>}
      </div>
      {links.map((item) => <div key={item.provider} className="external-login-link">
        <p><strong>{item.displayName}</strong>{" "}<span>{item.linked ? "Gekoppeld" : "Niet gekoppeld"}</span></p>
        {item.linked
          ? confirmingUnlink
            ? <div className="external-login-actions">
              <button type="button" className="secondary-action" disabled={busy} onClick={() => { void unlink(item); }}>Ja, ontkoppelen</button>
              <button type="button" className="secondary-action" disabled={busy} onClick={() => setConfirmingUnlink(false)}>Annuleren</button>
            </div>
            : <button type="button" className="secondary-action" disabled={busy} onClick={() => setConfirmingUnlink(true)}>Ontkoppelen</button>
          : <button type="button" className="secondary-action" disabled={busy} onClick={() => { void link(item.provider); }}>{busy ? "Doorsturen…" : `Koppelen met ${item.displayName}`}</button>}
      </div>)}
    </div>
  </section>;
}
