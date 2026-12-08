import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PreferencesProvider } from "../../preferences/PreferencesContext";
import { QueryProvider } from "../../query/QueryProvider";
import { createQueryClient } from "../../query/queryClient";
import ServicesCatalogPage from "./ServicesCatalogPage";

type ServicesPayload = {
  items?: unknown[];
  nextCursor?: string | null;
  totalCount?: number;
};

function jsonResponse(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
  });
}

function stubFetch({
  overviewServiceCount = 0,
  overviewProposedCount = 0,
  services = {},
  projects = [] as { id: string; name: string }[],
}: {
  overviewServiceCount?: number;
  overviewProposedCount?: number;
  services?: ServicesPayload;
  projects?: { id: string; name: string }[];
} = {}) {
  const fetchMock = vi.fn().mockImplementation((input: string) => {
    if (input.includes("/infrastructure/services")) {
      return jsonResponse({
        items: services.items ?? [],
        nextCursor: services.nextCursor ?? null,
        totalCount: services.totalCount ?? (services.items?.length ?? 0),
      });
    }
    if (input.includes("/infrastructure/overview")) {
      return jsonResponse({
        latestSnapshot: null,
        hosts: [],
        serviceCount: overviewServiceCount,
        proposedServiceCount: overviewProposedCount,
        missingServiceCount: 0,
        unhealthyServiceCount: 0,
        unprotectedServiceCount: 0,
      });
    }
    if (input.includes("/api/v1/projects")) {
      return jsonResponse({ items: projects, nextCursor: null });
    }
    throw new Error(`Onverwachte fetch: ${input}`);
  });
  vi.stubGlobal("fetch", fetchMock);
  return fetchMock;
}

function service(name: string, id: string = crypto.randomUUID()) {
  return {
    id,
    name,
    summary: "",
    category: null,
    runtimeKind: "container",
    health: "Healthy",
    presence: "Present",
    componentCount: 1,
    endpointCount: 1,
    volumeCount: 0,
    databaseCount: 0,
    imageReference: "itworx/demo:1",
    lastSeenAt: "2026-08-20T10:00:00Z",
    projectName: null,
    primaryEndpointUrl: null,
    backupStatus: null,
  };
}

function renderCatalog(initialEntry = "/infrastructure/services") {
  const queryClient = createQueryClient();
  queryClient.setDefaultOptions({ queries: { retry: false } });
  return render(
    <QueryProvider client={queryClient}><MemoryRouter initialEntries={[initialEntry]}>
      <PreferencesProvider storageScope="test-operator">
        <ServicesCatalogPage />
      </PreferencesProvider>
    </MemoryRouter></QueryProvider>,
  );
}

describe("ServicesCatalogPage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.localStorage.clear();
  });

  it("tells the operator services are synced but awaiting review, instead of implying nothing was synced", async () => {
    stubFetch({ overviewServiceCount: 80, overviewProposedCount: 80 });

    renderCatalog();

    expect(await screen.findByText(/80 services wachten nog op beoordeling/)).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Beoordelen in Beheer" })).toHaveAttribute("href", "/admin/inventory");
    expect(
      screen.queryByText("Synchroniseer een gesanitiseerde inventaris om serviceworkspaces voor te stellen."),
    ).not.toBeInTheDocument();
  });

  it("keeps the original empty-state hint when there is truly nothing synced yet", async () => {
    stubFetch();

    renderCatalog();

    expect(
      await screen.findByText("Synchroniseer een gesanitiseerde inventaris om serviceworkspaces voor te stellen."),
    ).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Beoordelen in Beheer" })).not.toBeInTheDocument();
  });

  it("sends the status filter to the server instead of filtering only the loaded page", async () => {
    const fetchMock = stubFetch();

    renderCatalog("/infrastructure/services?status=attention");

    await screen.findByText("Pas je zoekopdracht of filters aan.");
    expect(screen.getByRole("button", { name: "Filters wissen" })).toBeInTheDocument();
    expect(
      screen.queryByText("Synchroniseer een gesanitiseerde inventaris om serviceworkspaces voor te stellen."),
    ).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(expect.stringContaining("status=attention"), expect.anything());
  });

  it("reports the server's filtered total rather than the number of rows it happens to have loaded", async () => {
    stubFetch({
      overviewServiceCount: 80,
      services: { items: [service("alpha"), service("beta")], nextCursor: "cursor-2", totalCount: 24 },
    });

    renderCatalog();

    // 24 match the (unfiltered) query, 2 are on screen. Both facts matter and neither
    // may be inferred from the page length.
    expect(await screen.findByText(/24 services/)).toBeInTheDocument();
    expect(screen.getByText(/2 geladen/)).toBeInTheDocument();
  });

  it("shows how much a filter excluded, and lets it be cleared where it is shown", async () => {
    const user = userEvent.setup();
    stubFetch({
      overviewServiceCount: 80,
      services: { items: [service("alpha")], totalCount: 1 },
    });

    renderCatalog("/infrastructure/services?status=attention");

    expect(await screen.findByText("1 van 80 services")).toBeInTheDocument();
    const chips = screen.getByRole("list");
    await user.click(within(chips).getByRole("button", { name: /Status: Vraagt aandacht/ }));

    await waitFor(() => expect(screen.queryByText("1 van 80 services")).not.toBeInTheDocument());
  });

  it("filters by project on the server, using the project's real identifier", async () => {
    const user = userEvent.setup();
    const projectId = "8a1c3f2e-0000-4000-8000-000000000001";
    const fetchMock = stubFetch({
      overviewServiceCount: 80,
      services: { items: [service("alpha")], totalCount: 1 },
      projects: [{ id: projectId, name: "RAGcore" }],
    });

    renderCatalog();

    await screen.findByText(/1 service/);
    await waitFor(() =>
      expect(screen.getByLabelText("Projectfilter")).toContainElement(screen.getByRole("option", { name: "RAGcore" })),
    );
    await user.selectOptions(screen.getByLabelText("Projectfilter"), projectId);

    await waitFor(() =>
      expect(fetchMock).toHaveBeenCalledWith(
        expect.stringContaining(`projectId=${projectId}`),
        expect.anything(),
      ),
    );
  });

  it("remembers the operator's view choice for the next visit", async () => {
    const user = userEvent.setup();
    stubFetch({ overviewServiceCount: 80, services: { items: [service("alpha")], totalCount: 1 } });

    const first = renderCatalog();
    await screen.findByText(/1 service/);
    await user.click(screen.getByRole("button", { name: "Rasterweergave" }));
    await waitFor(() => expect(screen.getByRole("button", { name: "Rasterweergave" })).toHaveAttribute("aria-pressed", "true"));
    first.unmount();

    // A fresh visit with no `view` in the URL must honour the stored choice rather
    // than silently reverting to the list default.
    renderCatalog();
    await screen.findByText(/1 service/);
    expect(screen.getByRole("button", { name: "Rasterweergave" })).toHaveAttribute("aria-pressed", "true");
  });

  it("preserves loaded services when the next cursor fails and retries in place", async () => {
    let cursorAttempts = 0;
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input.includes("/infrastructure/services")) {
          if (input.includes("cursor=cursor-2")) {
            cursorAttempts += 1;
            return cursorAttempts === 1
              ? Promise.reject(new Error("tijdelijke storing"))
              : jsonResponse({ items: [service("beta", "beta")], nextCursor: null, totalCount: 2 });
          }
          return jsonResponse({ items: [service("alpha", "alpha")], nextCursor: "cursor-2", totalCount: 2 });
        }
        if (input.includes("/infrastructure/overview")) {
          return jsonResponse({
            latestSnapshot: null,
            hosts: [],
            serviceCount: 2,
            proposedServiceCount: 0,
            missingServiceCount: 0,
            unhealthyServiceCount: 0,
            unprotectedServiceCount: 0,
          });
        }
        if (input.includes("/api/v1/projects")) return jsonResponse({ items: [], nextCursor: null });
        throw new Error(`Onverwachte fetch: ${input}`);
      }),
    );
    const user = userEvent.setup();

    renderCatalog();
    await screen.findByRole("link", { name: /alpha/ });
    await user.click(screen.getByRole("button", { name: "Meer laden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("reeds geladen services blijven zichtbaar");
    expect(screen.getByRole("link", { name: /alpha/ })).toBeInTheDocument();
    expect(screen.queryByText("Services konden niet worden geladen.")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByRole("link", { name: /beta/ })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: /alpha/ })).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
