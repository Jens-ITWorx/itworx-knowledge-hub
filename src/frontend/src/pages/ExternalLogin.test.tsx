import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { externalLinkMessage, externalLoginHref, externalSignInMessage } from "../api/externalLogin";
import { SessionProvider } from "../auth/SessionContext";
import { LoginPage } from "./LoginPage";
import { ExternalLoginSection } from "./v2/ExternalLoginSection";

type Route = (init?: RequestInit) => { status: number; body?: unknown };

function json(status: number, body?: unknown) {
  const text = body === undefined ? "" : JSON.stringify(body);
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(text)
  });
}

function stubFetch(routes: Record<string, Route>) {
  const fetchMock = vi.fn().mockImplementation((input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
    const key = Object.keys(routes).find((path) => url.endsWith(path));
    if (!key) return json(404, { title: "Niet gevonden", status: 404 });
    const { status, body } = routes[key]!(init);
    return json(status, body);
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const anonymousSession = { authenticated: false, setupRequired: false, userId: null, displayName: null, email: null, workspaceId: null, role: null };
const authentik = { id: "oidc", displayName: "Authentik", loginUrl: "/api/v1/auth/external/oidc/login" };

describe("external sign-in helpers", () => {
  it("returns the person to the page they were on, without the error code", () => {
    expect(externalLoginHref(authentik, { pathname: "/knowledge/abc", search: "?extern=mislukt&tab=1", hash: "#kop" }))
      .toBe("/api/v1/auth/external/oidc/login?returnUrl=%2Fknowledge%2Fabc%3Ftab%3D1%23kop");
  });

  it("explains every server code in Dutch and falls back for unknown codes", () => {
    expect(externalSignInMessage("?extern=niet-gekoppeld")).toContain("nog niet gekoppeld");
    expect(externalSignInMessage("?extern=onzin")).toContain("mislukt");
    expect(externalSignInMessage("")).toBeNull();
    expect(externalLinkMessage("?koppeling=gelukt")?.tone).toBe("success");
    expect(externalLinkMessage("?koppeling=elders-gekoppeld")?.tone).toBe("error");
  });
});

describe("LoginPage with an external provider", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.history.replaceState(null, "", "/");
  });

  it("offers the provider next to the password form", async () => {
    stubFetch({
      "/api/v1/auth/session": () => ({ status: 200, body: anonymousSession }),
      "/api/v1/auth/external/providers": () => ({ status: 200, body: { providers: [authentik] } })
    });
    render(<SessionProvider><LoginPage /></SessionProvider>);

    const link = await screen.findByRole("link", { name: "Aanmelden met Authentik" });
    expect(link).toHaveAttribute("href", "/api/v1/auth/external/oidc/login?returnUrl=%2F");
    expect(screen.getByLabelText("E-mailadres")).toBeInTheDocument();
  });

  it("shows why a provider sign-in failed and removes the code from the address", async () => {
    window.history.replaceState(null, "", "/?extern=niet-gekoppeld");
    stubFetch({
      "/api/v1/auth/session": () => ({ status: 200, body: anonymousSession }),
      "/api/v1/auth/external/providers": () => ({ status: 200, body: { providers: [authentik] } })
    });
    render(<SessionProvider><LoginPage /></SessionProvider>);

    expect(await screen.findByRole("alert")).toHaveTextContent("Dit Authentik-account is nog niet gekoppeld");
    await waitFor(() => expect(window.location.search).toBe(""));
  });

  it("still renders the sign-in form when the provider response is not what it expects", async () => {
    // Regression: the session object returned for every URL (as App.test's mock did)
    // used to crash the screen on providers.length once the request resolved.
    stubFetch({
      "/api/v1/auth/session": () => ({ status: 200, body: anonymousSession }),
      "/api/v1/auth/external/providers": () => ({ status: 200, body: anonymousSession })
    });
    const fetchMock = vi.mocked(fetch);
    render(<SessionProvider><LoginPage /></SessionProvider>);

    await waitFor(() => expect(fetchMock.mock.calls.some(([url]) => (url as string).endsWith("/api/v1/auth/external/providers"))).toBe(true));
    await new Promise((resolve) => setTimeout(resolve, 50));
    expect(screen.getByRole("heading", { name: "Aanmelden" })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Aanmelden met/ })).toBeNull();
  });

  it("shows only the password form when no provider is configured", async () => {
    stubFetch({
      "/api/v1/auth/session": () => ({ status: 200, body: anonymousSession }),
      "/api/v1/auth/external/providers": () => ({ status: 200, body: { providers: [] } })
    });
    render(<SessionProvider><LoginPage /></SessionProvider>);

    expect(await screen.findByLabelText("E-mailadres")).toBeInTheDocument();
    await waitFor(() => expect(screen.queryByRole("link", { name: /Aanmelden met/ })).toBeNull());
  });
});

describe("ExternalLoginSection", () => {
  beforeEach(() => resetCsrfCache());
  afterEach(() => {
    vi.unstubAllGlobals();
    window.history.replaceState(null, "", "/");
  });

  it("renders nothing when no provider is configured", async () => {
    const fetchMock = stubFetch({ "/api/v1/me/external-logins": () => ({ status: 200, body: { items: [] } }) });
    const { container } = render(<ExternalLoginSection />);

    await waitFor(() => expect(fetchMock).toHaveBeenCalled());
    expect(container).toBeEmptyDOMElement();
  });

  it("starts linking through the CSRF-protected intent and then navigates", async () => {
    const assign = vi.fn();
    vi.stubGlobal("location", { ...window.location, assign, href: window.location.href, search: "" });
    const fetchMock = stubFetch({
      "/api/v1/me/external-logins": () => ({ status: 200, body: { items: [{ provider: "oidc", displayName: "Authentik", linked: false }] } }),
      "/api/v1/auth/csrf": () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } }),
      "/api/v1/me/external-logins/oidc/link-intent": () => ({ status: 200, body: { startUrl: "/api/v1/auth/external/oidc/link" } })
    });
    render(<ExternalLoginSection />);

    expect(await screen.findByText("Niet gekoppeld")).toBeInTheDocument();
    await userEvent.setup().click(screen.getByRole("button", { name: "Koppelen met Authentik" }));

    await waitFor(() => expect(assign).toHaveBeenCalledWith("/api/v1/auth/external/oidc/link"));
    const intentCall = fetchMock.mock.calls.find(([url]) => String(url).endsWith("/link-intent"));
    expect((intentCall?.[1] as RequestInit).headers).toMatchObject({ "X-CSRF-Token": "t" });
  });

  it("asks for confirmation before unlinking and reports the result", async () => {
    window.history.replaceState(null, "", "/settings?koppeling=gelukt");
    const fetchMock = stubFetch({
      "/api/v1/me/external-logins": (init) => init?.method === "DELETE"
        ? { status: 204 }
        : { status: 200, body: { items: [{ provider: "oidc", displayName: "Authentik", linked: true }] } },
      "/api/v1/auth/csrf": () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } }),
      "/api/v1/me/external-logins/oidc": () => ({ status: 204 })
    });
    render(<ExternalLoginSection />);
    const user = userEvent.setup();

    expect(await screen.findByText(/De koppeling is ingesteld/)).toBeInTheDocument();
    expect(window.location.search).toBe("");

    await user.click(screen.getByRole("button", { name: "Ontkoppelen" }));
    expect(fetchMock.mock.calls.some(([, init]) => (init as RequestInit | undefined)?.method === "DELETE")).toBe(false);
    await user.click(screen.getByRole("button", { name: "Ja, ontkoppelen" }));

    expect(await screen.findByText(/De koppeling met Authentik is verwijderd/)).toBeInTheDocument();
    expect(screen.getByText("Niet gekoppeld")).toBeInTheDocument();
  });
});
