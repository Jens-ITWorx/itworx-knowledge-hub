import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router";
import { resetCsrfCache } from "../../api/client";
import { PageOriginBanner } from "../../components/PageOriginBanner";
import { QueryProvider } from "../../query/QueryProvider";
import { GitSourcesSection } from "./GitSourcesSection";

type Handler = (init?: RequestInit) => { status: number; body?: unknown };

function json(status: number, body?: unknown) {
  const text = body === undefined ? "" : JSON.stringify(body);
  return Promise.resolve({ ok: status < 400, status, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body), text: () => Promise.resolve(text) });
}

function stubFetch(routes: [string, Handler][]) {
  const fetchMock = vi.fn().mockImplementation((input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
    const match = routes.find(([path]) => url.includes(path));
    if (!match) return json(404, { title: "Niet gevonden", status: 404 });
    const { status, body } = match[1](init);
    return json(status, body);
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

const csrf: [string, Handler] = ["/api/v1/auth/csrf", () => ({ status: 200, body: { token: "t", headerName: "X-CSRF-Token" } })];
const source = {
  id: "s1", repository: "Jens/handleidingen", branch: null, includePaths: ["README.md", "docs/**/*.md"], enabled: true, rootPageId: "root",
  lastStatus: "Partial", lastErrorCode: null, lastSyncedAt: "2026-10-27T08:00:00Z", lastCommitSha: "0123456789abcdef0123456789abcdef01234567",
  lastBranch: "main", lastCounts: { created: 2, updated: 1, unchanged: 5, conflicts: 1, removed: 0, skipped: 0 }, openIssues: 1, eTag: "3"
};

function renderSection() {
  return render(<QueryProvider><MemoryRouter><GitSourcesSection /></MemoryRouter></QueryProvider>);
}

describe("GitSourcesSection", () => {
  beforeEach(() => resetCsrfCache());
  afterEach(() => vi.unstubAllGlobals());

  it("explains what is missing when Gitea is not configured", async () => {
    stubFetch([["/api/v1/admin/git-sources", () => ({ status: 200, body: { configured: false, intervalHours: 6, items: [] } })]]);
    renderSection();

    expect(await screen.findByText(/Gitea is nog niet geconfigureerd/)).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Repository koppelen" })).toBeNull();
  });

  it("shows status, counts and lets an administrator resolve a conflict", async () => {
    const fetchMock = stubFetch([
      csrf,
      ["/api/v1/admin/git-sources/s1/issues", () => ({ status: 200, body: { items: [{ pageId: "p1", title: "Back-up", path: "docs/back-up.md", state: "Conflict", updatedAt: "2026-10-27T08:00:00Z" }] } })],
      ["/api/v1/admin/git-sources/s1/documents/p1/resolve", () => ({ status: 204 })],
      ["/api/v1/admin/git-sources", () => ({ status: 200, body: { configured: true, intervalHours: 6, items: [source] } })]
    ]);
    renderSection();
    const user = userEvent.setup();

    expect(await screen.findByText("Jens/handleidingen")).toBeInTheDocument();
    expect(screen.getByText("Gedeeltelijk")).toBeInTheDocument();
    expect(screen.getByText(/2 nieuw · 1 bijgewerkt · 5 ongewijzigd/)).toBeInTheDocument();
    expect(screen.getByText(/Automatisch elke 6 uur/)).toBeInTheDocument();

    const toggle = screen.getByRole("button", { name: "1 conflict" });
    await user.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    expect(await screen.findByRole("link", { name: "Back-up" })).toHaveAttribute("href", "/knowledge/p1");
    await user.click(screen.getByRole("button", { name: "Gitea-versie overnemen" }));

    expect(await screen.findByText("De Gitea-versie wordt bij de volgende synchronisatie overgenomen.")).toBeInTheDocument();
    const call = fetchMock.mock.calls.find(([url]) => (url as string).endsWith("/resolve"));
    expect(JSON.parse((call![1] as RequestInit).body as string)).toEqual({ resolution: "take-source" });
  });

  it("lists which files the last sync skipped and why", async () => {
    const skipping = {
      ...source, openIssues: 0,
      lastCounts: { ...source.lastCounts, conflicts: 0, skipped: 3 },
      lastSkippedFiles: [
        { path: "docs/markdown.md", reason: "ambiguous_markers" },
        { path: "docs/binary.md", reason: "invalid_response" }
      ]
    };
    stubFetch([["/api/v1/admin/git-sources", () => ({ status: 200, body: { configured: true, intervalHours: 6, items: [skipping, { ...source, id: "s2", repository: "Jens/ouder", openIssues: 0, lastCounts: { ...source.lastCounts, skipped: 1 } }] } })]]);
    renderSection();
    const user = userEvent.setup();

    await user.click(await screen.findByText("Overgeslagen bestanden bekijken"));
    expect(screen.getByText("docs/markdown.md").closest("li")).toHaveTextContent(/losse beheerregel/);
    expect(screen.getByText("docs/binary.md").closest("li")).toHaveTextContent(/geen geldige UTF-8/);
    expect(screen.getByText("En nog 1 andere.")).toBeInTheDocument();
    // A result recorded before paths were kept: no empty list, a hint instead.
    expect(screen.getByText(/Synchroniseer opnieuw om te zien welke bestanden/)).toBeInTheDocument();
  });

  it("adds a repository with the entered paths and reports the server's reason when it fails", async () => {
    let attempt = 0;
    const fetchMock = stubFetch([
      csrf,
      ["/api/v1/admin/git-sources", (init) => {
        if (init?.method !== "POST") return { status: 200, body: { configured: true, intervalHours: 0, items: [] } };
        attempt++;
        return attempt === 1
          ? { status: 422, body: { title: "Repository niet bereikbaar.", detail: "Repository of branch niet gevonden met het ingestelde token.", status: 422 } }
          : { status: 200, body: { ...source, openIssues: 0 } };
      }]
    ]);
    renderSection();
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Repository koppelen" }));
    await user.type(screen.getByLabelText("Repository (eigenaar/naam)"), "Jens/handleidingen");
    await user.type(screen.getByLabelText("Paden (één patroon per regel)"), "README.md{enter}handleidingen/**/*.md");
    await user.click(screen.getAllByRole("button", { name: "Repository koppelen" }).at(-1)!);

    expect(await screen.findByText("Repository of branch niet gevonden met het ingestelde token.")).toBeInTheDocument();
    await user.click(screen.getAllByRole("button", { name: "Repository koppelen" }).at(-1)!);
    expect(await screen.findByText(/Jens\/handleidingen gekoppeld/)).toBeInTheDocument();

    const post = fetchMock.mock.calls.find(([url, init]) => (url as string).endsWith("/api/v1/admin/git-sources") && (init as RequestInit | undefined)?.method === "POST");
    expect(JSON.parse((post![1] as RequestInit).body as string)).toEqual({ repository: "Jens/handleidingen", branch: null, includePaths: ["README.md", "handleidingen/**/*.md"] });
  });

  it("starts a manual sync", async () => {
    stubFetch([
      csrf,
      ["/api/v1/admin/git-sources/s1/sync", () => ({ status: 202, body: { jobId: "j1", alreadyQueued: false } })],
      ["/api/v1/admin/git-sources", () => ({ status: 200, body: { configured: true, intervalHours: 6, items: [source] } })]
    ]);
    renderSection();

    await userEvent.setup().click(await screen.findByRole("button", { name: "Nu synchroniseren" }));
    await waitFor(() => expect(screen.getByText(/Synchronisatie van Jens\/handleidingen gestart/)).toBeInTheDocument());
  });
});

describe("PageOriginBanner", () => {
  const origin = { kind: "gitea" as const, repository: "Jens/handleidingen", path: "docs/back-up.md", commitSha: "0123456789abcdef0123456789abcdef01234567", state: "Synced" as const, webUrl: "https://gitea.test/Jens/handleidingen/src/commit/0123456/docs/back-up.md" };

  it("names the source, links to it and explains what can be edited", () => {
    render(<PageOriginBanner origin={origin} editing />);

    expect(screen.getByRole("complementary", { name: "Herkomst van deze pagina" })).toHaveTextContent("docs/back-up.md");
    expect(screen.getByRole("link", { name: "Bekijk in Gitea" })).toHaveAttribute("rel", "noreferrer noopener");
    expect(screen.getByText(/alleen de eigen notities, labels, type en status/)).toBeInTheDocument();
  });

  it("warns when the page is in conflict", () => {
    render(<PageOriginBanner origin={{ ...origin, state: "Conflict", webUrl: null }} />);

    expect(screen.getByText(/wordt niet meer bijgewerkt tot een beheerder/)).toBeInTheDocument();
    expect(screen.queryByRole("link")).toBeNull();
  });
});
