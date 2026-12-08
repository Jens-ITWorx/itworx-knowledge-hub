import { preferencesApiFixture } from "../../query/testPreferencesApi";
import { createQueryClient } from "../../query/queryClient";
import { QueryProvider } from "../../query/QueryProvider";
import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Outlet, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PreferencesProvider } from "../../preferences/PreferencesContext";
import ProjectsOverviewPage from "./ProjectsOverviewPage";

const session = { userId: "user-1", role: "Administrator" };

function renderPage(initialEntry = "/projects") {
  const queryClient = createQueryClient();
  queryClient.setDefaultOptions({ queries: { retry: false } });
  return render(
    <QueryProvider client={queryClient}><MemoryRouter initialEntries={[initialEntry]}>
      <PreferencesProvider storageScope="test-operator">
        <Routes>
          <Route element={<Outlet context={{ session }} />}>
            <Route path="/projects" element={<ProjectsOverviewPage />} />
          </Route>
        </Routes>
      </PreferencesProvider>
    </MemoryRouter></QueryProvider>,
  );
}

function stubFetch({
  items,
  totalCount,
  catalogTotal = 26,
}: {
  items?: unknown[];
  totalCount?: number;
  catalogTotal?: number;
} = {}) {
  const catalogItems = items ?? [
    { id: "active", name: "Actief project", slug: "blockpilot-autonomous", iconAttachmentId: null, summary: "Loopt", priority: "High", status: "Active", ownerId: "user-1", repositoryUrl: "https://example.test/repo", liveUrl: null, updatedAt: "2026-08-10T00:00:00Z" },
    { id: "planned", name: "Gepland project", slug: "unbranded-project", iconAttachmentId: null, summary: "Wacht", priority: "Low", status: "Planned", ownerId: "user-1", repositoryUrl: null, liveUrl: null, updatedAt: "2026-08-09T00:00:00Z" },
  ];
  const preferences = preferencesApiFixture();
  const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
    const preferenceResponse = preferences(input, init);
    if (preferenceResponse) return Promise.resolve(preferenceResponse);
    const body = input.includes("/workspace/members")
      ? { items: [{ id: "user-1", displayName: "Jens" }] }
      : input.includes("/projects/totals")
        ? { totalCount: catalogTotal, activeCount: catalogTotal }
        : { items: catalogItems, nextCursor: null, totalCount: totalCount ?? catalogItems.length };
    return Promise.resolve({
      ok: true,
      status: 200,
      headers: new Headers({ "content-type": "application/json" }),
      json: () => Promise.resolve(body),
    });
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

describe("ProjectsOverviewPage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.localStorage.clear();
  });

  it("uses the compact list as default and restores URL-backed filters", async () => {
    const fetchMock = stubFetch();
    renderPage("/projects?status=Active&q=Actief");

    expect(await screen.findByRole("link", { name: /Actief project/ })).toBeInTheDocument();
    expect(
      fetchMock.mock.calls
        .map(([url]) => String(url))
        .some((url) => url.includes("status=Active") && url.includes("search=Actief")),
    ).toBe(true);
    expect(screen.getByRole("button", { name: "Lijst" })).toHaveClass("active");
    expect(screen.getByRole("button", { name: "Alle filters wissen" })).toBeInTheDocument();
  });

  it("uses verified project logo assets where available and makes no logo claim otherwise", async () => {
    const projects = [
      { id: "project-active", name: "Actief project", slug: "blockpilot-autonomous", iconAttachmentId: null, summary: "Loopt", priority: "High", status: "Active", ownerId: "user-1", repositoryUrl: "https://example.test/repo", liveUrl: null, updatedAt: "2026-08-10T00:00:00Z" },
      { id: "project-planned", name: "Gepland project", slug: "unbranded-project", iconAttachmentId: null, summary: "Wacht", priority: "Low", status: "Planned", ownerId: "user-1", repositoryUrl: null, liveUrl: null, updatedAt: "2026-08-09T00:00:00Z" },
    ];
    stubFetch({ items: projects });
    const { container } = renderPage();
    expect(await screen.findByRole("link", { name: /Actief project/ })).toBeInTheDocument();
    const logos = container.querySelectorAll<HTMLImageElement>("img.project-logo");
    expect(logos).toHaveLength(1);
    expect(logos[0]?.getAttribute("src")).toBe("/project-icons/blockpilot-autonomous.png");
    const marks = container.querySelectorAll<SVGSVGElement>('.project-art[data-project-art-id]');
    expect(marks).toHaveLength(1);
    expect(marks[0]?.dataset.projectArtId).toBe("unbranded-project");
    expect(container.querySelector(".project-monogram")).toBeNull();
    expect(marks[0]?.querySelector("polygon")).toBeInTheDocument();
  });

  it("writes view choice to the route without hiding the list default", async () => {
    stubFetch();
    const user = userEvent.setup();
    renderPage();

    await screen.findByRole("link", { name: /Actief project/ });
    await user.click(screen.getByRole("button", { name: "Raster" }));

    expect(screen.getByRole("button", { name: "Raster" })).toHaveClass("active");
  });

  it("remembers the operator's view choice for the next visit", async () => {
    const requests = stubFetch();
    const user = userEvent.setup();
    const first = renderPage();

    await screen.findByRole("link", { name: /Actief project/ });
    await user.click(screen.getByRole("button", { name: "Raster" }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Raster" })).toHaveAttribute("aria-pressed", "true"));
    await waitFor(() => expect(requests.mock.calls.some(([url, init]) =>
      String(url).includes("/me/preferences") && (init as RequestInit | undefined)?.method === "PUT")).toBe(true));
    first.unmount();

    renderPage();
    await screen.findByRole("link", { name: /Actief project/ });
    expect(screen.getByRole("button", { name: "Raster" })).toHaveAttribute("aria-pressed", "true");
  });

  it("reports the filtered total against the authoritative portfolio size", async () => {
    stubFetch({ totalCount: 2, catalogTotal: 26 });
    renderPage("/projects?status=Active");

    expect(await screen.findByText("2 van 26 projecten")).toBeInTheDocument();
  });

  it("clears an individual filter from the chip that describes it", async () => {
    const user = userEvent.setup();
    stubFetch({ totalCount: 2, catalogTotal: 26 });
    renderPage("/projects?status=Active&priority=High");

    const chips = await screen.findByRole("list");
    expect(within(chips).getByRole("button", { name: /Prioriteit: Hoog/ })).toBeInTheDocument();
    await user.click(within(chips).getByRole("button", { name: /Status: Actief/ }));

    await waitFor(() => expect(screen.queryByRole("button", { name: /Status: Actief/ })).not.toBeInTheDocument());
    expect(screen.getByRole("button", { name: /Prioriteit: Hoog/ })).toBeInTheDocument();
  });

  it("serializes search, priority, owner, freshness and sort as server-side catalog filters", async () => {
    const fetchMock = stubFetch({ items: [], totalCount: 0 });
    renderPage("/projects?q=Hub&priority=High&ownerId=owner-1&freshness=30&sort=updatedAt");

    await screen.findByText("Geen projecten gevonden");
    expect(screen.getByRole("button", { name: "Filters wissen" })).toBeInTheDocument();
    expect(screen.queryByText("Nog geen projecten")).not.toBeInTheDocument();
    const projectRequest = fetchMock.mock.calls
      .map(([url]) => String(url))
      .find((url) => url.startsWith("/api/v1/projects?"));
    expect(projectRequest).toContain("search=Hub");
    expect(projectRequest).toContain("priority=High");
    expect(projectRequest).toContain("ownerId=owner-1");
    expect(projectRequest).toContain("sort=updatedAt");
    expect(projectRequest).toContain("updatedAfter=");
  });

  it("preserves loaded projects when the next cursor fails and retries in place", async () => {
    const alpha = {
      id: "alpha",
      slug: "alpha",
      iconAttachmentId: null,
      name: "Alpha project",
      summary: "Eerste pagina",
      priority: "High",
      status: "Active",
      ownerId: "user-1",
      repositoryUrl: null,
      liveUrl: null,
      updatedAt: "2026-08-10T00:00:00Z",
    };
    const beta = { ...alpha, id: "beta", name: "Beta project", summary: "Tweede pagina" };
    let cursorAttempts = 0;
    const preferences = preferencesApiFixture();
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string, init?: RequestInit) => {
        const preferenceResponse = preferences(input, init);
        if (preferenceResponse) return Promise.resolve(preferenceResponse);
        const body = input.includes("/workspace/members")
          ? { items: [{ id: "user-1", displayName: "Jens" }] }
          : input.includes("/projects/totals")
            ? { totalCount: 2, activeCount: 2 }
            : input.includes("cursor=cursor-2")
              ? null
              : { items: [alpha], nextCursor: "cursor-2", totalCount: 2 };
        if (input.includes("cursor=cursor-2")) {
          cursorAttempts += 1;
          if (cursorAttempts === 1) return Promise.reject(new Error("tijdelijke storing"));
          return Promise.resolve({
            ok: true,
            status: 200,
            headers: new Headers({ "content-type": "application/json" }),
            json: () => Promise.resolve({ items: [beta], nextCursor: null, totalCount: 2 }),
          });
        }
        return Promise.resolve({
          ok: true,
          status: 200,
          headers: new Headers({ "content-type": "application/json" }),
          json: () => Promise.resolve(body),
        });
      }),
    );
    const user = userEvent.setup();

    renderPage();
    await screen.findByRole("link", { name: /Alpha project/ });
    await user.click(screen.getByRole("button", { name: "Meer projecten laden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("reeds geladen projecten blijven zichtbaar");
    expect(screen.getByRole("link", { name: /Alpha project/ })).toBeInTheDocument();
    expect(screen.queryByText("Projecten konden niet worden geladen.")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByRole("link", { name: /Beta project/ })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /Alpha project/ })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
