import { apiDelete, apiGet, apiPost } from "./client";

/** Sign-in through an operator-configured provider such as Authentik (ADR-043). */
export type ExternalLoginProvider = { id: string; displayName: string; loginUrl: string };
export type ExternalLoginLink = { provider: string; displayName: string; linked: boolean };

/** Never throws on an unexpected body (an older server, or a proxy error page): the
 * sign-in screen must always render, with or without the provider button. */
export async function getExternalLoginProviders(signal?: AbortSignal): Promise<ExternalLoginProvider[]> {
  const response = await apiGet<{ providers?: unknown }>("/api/v1/auth/external/providers", signal);
  return Array.isArray(response?.providers) ? (response.providers as ExternalLoginProvider[]) : [];
}

export async function getExternalLoginLinks(signal?: AbortSignal): Promise<ExternalLoginLink[]> {
  const response = await apiGet<{ items?: unknown }>("/api/v1/me/external-logins", signal);
  return Array.isArray(response?.items) ? (response.items as ExternalLoginLink[]) : [];
}

/** Starts linking: the server sets a short-lived, CSRF-protected intent and the
 * browser then navigates to the provider. */
export async function startExternalLoginLink(provider: string): Promise<void> {
  const { startUrl } = await apiPost<{ startUrl: string }>(`/api/v1/me/external-logins/${encodeURIComponent(provider)}/link-intent`);
  window.location.assign(startUrl);
}

export function unlinkExternalLogin(provider: string): Promise<void> {
  return apiDelete<void>(`/api/v1/me/external-logins/${encodeURIComponent(provider)}`);
}

/** Builds the provider sign-in URL that brings the person back to where they were. */
export function externalLoginHref(provider: ExternalLoginProvider, location: Pick<Location, "pathname" | "search" | "hash">): string {
  const params = new URLSearchParams(location.search);
  params.delete("extern");
  const query = params.toString();
  const returnUrl = `${location.pathname}${query ? `?${query}` : ""}${location.hash}`;
  return `${provider.loginUrl}?returnUrl=${encodeURIComponent(returnUrl)}`;
}

function signInMessage(code: string, name: string): string {
  switch (code) {
    case "niet-gekoppeld":
      return `Dit ${name}-account is nog niet gekoppeld. Meld u één keer aan met uw e-mailadres en koppel het via Instellingen.`;
    case "geweigerd":
      return "Aanmelden is geweigerd. Het account is uitgeschakeld of tijdelijk vergrendeld.";
    default:
      return `Aanmelden via ${name} is mislukt. Probeer het opnieuw of gebruik uw e-mailadres.`;
  }
}

/** Message for the `?extern=` code the server adds after a failed provider sign-in. */
export function externalSignInMessage(search: string, name = "Authentik"): string | null {
  const code = new URLSearchParams(search).get("extern");
  return code ? signInMessage(code, name) : null;
}

export type LinkMessage = { tone: "success" | "error"; text: string };

function linkMessage(code: string, name: string): LinkMessage {
  switch (code) {
    case "gelukt":
      return { tone: "success", text: `De koppeling is ingesteld. U kunt zich voortaan via ${name} aanmelden.` };
    case "elders-gekoppeld":
      return { tone: "error", text: `Dit ${name}-account is al aan een ander account gekoppeld.` };
    case "al-gekoppeld":
      return { tone: "error", text: `Er is al een ander ${name}-account gekoppeld. Ontkoppel dat eerst.` };
    case "verlopen":
      return { tone: "error", text: "De koppelaanvraag is verlopen. Probeer het opnieuw." };
    default:
      return { tone: "error", text: "Koppelen is mislukt. Probeer het opnieuw." };
  }
}

/** Message for the `?koppeling=` code the server adds after a link attempt. */
export function externalLinkMessage(search: string, name = "Authentik"): LinkMessage | null {
  const code = new URLSearchParams(search).get("koppeling");
  return code ? linkMessage(code, name) : null;
}
