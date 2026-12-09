import { render, screen, within } from "@testing-library/react";
import { MemoryRouter, Outlet, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { SessionResponse } from "../../api/types";
import { mockUseReducedMotion, motionMockProxy } from "../../test/motionTestUtils";
import DashboardPage from "./DashboardPage";

vi.mock("motion/react", () => ({ motion: motionMockProxy, useReducedMotion: mockUseReducedMotion }));
vi.mock("../../preferences/preferences-context", () => ({
  usePreferences: () => ({ dashboardWidgetOrder: ["server", "attention", "projects", "activity", "runbooks", "favorites", "quick-actions"], hiddenDashboardWidgets: [] }),
}));

describe("DashboardPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows only the short host name in the Server metric card, not the full 'Name — address' value", async () => {
    mockUseReducedMotion.mockReturnValue(false);
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.includes("/infrastructure/overview")) {
        return Promise.resolve({
          ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }),
          json: () => Promise.resolve({
            latestSnapshot: null,
            hosts: [{ id: "h1", sourceKey: "host:unraid", hostname: "Unraid — 192.0.2.10", operatingSystem: "Unraid", kernelVersion: "", architecture: "", logicalCpuCount: 0, totalMemoryBytes: 0, presence: "Present", lastSeenAt: "2026-08-01T00:00:00Z" }],
            serviceCount: 0, proposedServiceCount: 0, missingServiceCount: 0, unhealthyServiceCount: 0, unprotectedServiceCount: 0,
          }),
        });
      }
      if (input.includes("/infrastructure/services")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.includes("/projects/totals")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ totalCount: 126, activeCount: 42 }) });
      if (input.includes("/projects")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.includes("/runbooks")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.includes("/activity")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      throw new Error(`Onverwachte fetch: ${input}`);
    }));

    renderDashboard();

    // `.metric-card`, not `article`: a KPI with a reliable detail route renders as a
    // link now (OUX-4), so the element type depends on whether it is navigable.
    const serverCard = (await screen.findByText("Server")).closest(".metric-card");
    expect(serverCard).not.toBeNull();
    expect(serverCard!.textContent).toContain("Unraid");
    expect(serverCard!.textContent).not.toContain("192.0.2.10");
    // Not shown anywhere on the page as the full "Name — address" value — the
    // compact server-map node also only shows the short name (ServerMap.test.tsx
    // covers that component's own behavior directly).
    expect(screen.queryByText(/192\.168\.10\.150/)).not.toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Operationeel overzicht" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Naar runbooks" })).toHaveAttribute("href", "/runbooks");
    const projectMetric = screen.getByText("Actieve projecten").closest(".metric-card");
    expect(projectMetric).toHaveTextContent("42");
    expect(projectMetric).toHaveTextContent("126 totaal");
  });

  it("makes a KPI clickable only where a route answers the number it shows", async () => {
    mockUseReducedMotion.mockReturnValue(false);
    stubDashboardFetch();

    renderDashboard();

    // Scoped to the KPI strip: "Services" also appears as a widget heading and as a
    // header action elsewhere on the same page.
    const kpis = within(await screen.findByRole("region", { name: "Kernmetingen" }));
    expect(kpis.getByText("Server").closest("a")).toHaveAttribute("href", "/infrastructure");
    expect(kpis.getByText("Services").closest("a")).toHaveAttribute("href", "/infrastructure/services");
    expect(kpis.getByText("Actieve projecten").closest("a")).toHaveAttribute("href", "/projects");
    // No filter exists for "services without backup coverage", so this KPI stays a
    // plain card rather than navigating somewhere that does not answer it.
    expect(kpis.getByText("Back-updekking").closest("a")).toBeNull();
  });

  it("shows the catalog-wide signal count and a favorite beyond the first catalog page", async () => {
    const requests = stubDashboardFetch({}, {
      attention: { items: [{ id: "signal", name: "Opslag", health: "Degraded", presence: "Present" }], totalCount: 12 },
      favorites: { items: [{ id: "late", name: "Zoekdienst", health: "Healthy", isFavorite: true }], totalCount: 1 },
    });
    renderDashboard();

    const signals = (await screen.findByRole("heading", { name: "Operationele signalen" })).closest("section")!;
    expect(within(signals).getByText("12")).toBeInTheDocument();
    expect(within(signals).getByRole("link", { name: /Opslag/ })).toHaveAttribute("href", "/infrastructure/services/signal");
    expect(screen.getByRole("link", { name: /Zoekdienst/ })).toHaveAttribute("href", "/infrastructure/services/late");
    expect(requests.filter((url) => url.includes("/infrastructure/services"))).toHaveLength(2);
  });

  it("says the inventory is missing instead of reporting a reassuring zero", async () => {
    mockUseReducedMotion.mockReturnValue(false);
    stubDashboardFetch({ latestSnapshot: null, hosts: [] });

    renderDashboard();

    const kpis = within(await screen.findByRole("region", { name: "Kernmetingen" }));
    const services = kpis.getByText("Services").closest(".metric-card");
    expect(services).toHaveTextContent("Nog geen inventaris");
    expect(services).not.toHaveTextContent("0 vragen aandacht");
    expect(services).not.toHaveClass("positive");

    const server = kpis.getByText("Server").closest(".metric-card");
    expect(server).toHaveTextContent("Onbekend");
    // An unmeasured server must never be painted as a healthy one.
    expect(server).not.toHaveClass("positive");

    const signals = screen.getByRole("heading", { name: "Operationele signalen" }).closest("section");
    expect(signals).not.toBeNull();
    expect(within(signals!).getByText("Nog geen inventaris")).toBeInTheDocument();
    expect(signals).toHaveTextContent("Synchroniseer eerst een inventaris");
    expect(signals).not.toHaveTextContent("Geen kritieke signalen");
  });

  it("keeps intake out of Home without requesting its queue", async () => {
    mockUseReducedMotion.mockReturnValue(false);
    const requests = stubDashboardFetch();

    renderDashboard({ features: { ingestionProposals: true } });
    await screen.findByRole("heading", { name: "Operationeel overzicht" });

    expect(screen.queryByRole("region", { name: "Kennisintake" })).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "Open intake" })).not.toBeInTheDocument();
    expect(screen.queryByText("Intakewachtrij")).not.toBeInTheDocument();
    expect(requests.some((url) => url.includes("/ingestion-proposals"))).toBe(false);
  });

  it("keeps the new knowledge action behind the creation permission", async () => {
    mockUseReducedMotion.mockReturnValue(false);
    stubDashboardFetch();

    const { rerender } = renderDashboard({ role: "Reader" });
    await screen.findByRole("heading", { name: "Operationeel overzicht" });
    expect(screen.queryByRole("link", { name: "Nieuwe kennispagina" })).not.toBeInTheDocument();

    rerender(<DashboardWithSession session={{ ...session, role: "Editor" }} />);
    expect(await screen.findByRole("link", { name: "Nieuwe kennispagina" })).toHaveAttribute("href", "/knowledge/new");
  });

});

const session: SessionResponse = { authenticated: true, setupRequired: false, userId: "user-1", displayName: "Test user", email: "test@example.test", workspaceId: "workspace-1", role: "Editor", features: { ingestionProposals: false } };

function DashboardWithSession({ session: value }: { session: SessionResponse }) {
  return <MemoryRouter><Routes><Route element={<Outlet context={{ session: value }} />}><Route path="*" element={<DashboardPage />} /></Route></Routes></MemoryRouter>;
}

function renderDashboard(overrides: Partial<SessionResponse> = {}) {
  return render(<DashboardWithSession session={{ ...session, ...overrides }} />);
}

function stubDashboardFetch(overviewOverrides: Record<string, unknown> = {}, servicePages?: { attention: unknown; favorites: unknown }) {
  const overview = {
    latestSnapshot: { id: "snapshot-1", sourceKey: "unraid", sourceHash: "hash", capturedAt: "2026-08-20T08:00:00Z", importedAt: "2026-08-20T08:05:00Z", hostCount: 1, serviceCount: 80 },
    hosts: [{ id: "host-1", sourceKey: "host", hostname: "Unraid", operatingSystem: "", kernelVersion: "", architecture: "", logicalCpuCount: 8, totalMemoryBytes: 0, presence: "Present", lastSeenAt: "2026-08-20T08:00:00Z" }],
    serviceCount: 80,
    proposedServiceCount: 0,
    missingServiceCount: 0,
    unhealthyServiceCount: 0,
    unprotectedServiceCount: 3,
    ...overviewOverrides,
  };
  const empty = { items: [], nextCursor: null, totalCount: 0 };
  const json = (body: unknown) => Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body) });
  const requests: string[] = [];
  vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
    requests.push(input);
    if (input.includes("/infrastructure/overview")) return json(overview);
    if (servicePages && input.includes("/infrastructure/services?status=attention&limit=5")) return json(servicePages.attention);
    if (servicePages && input.includes("/infrastructure/services?favoritesOnly=true&limit=5")) return json(servicePages.favorites);
    if (input.includes("/projects/totals")) return json({ totalCount: 26, activeCount: 12 });
    if (input.includes("/infrastructure/services") || input.includes("/projects") || input.includes("/runbooks") || input.includes("/activity")) return json(empty);
    throw new Error(`Onverwachte fetch: ${input}`);
  }));
  return requests;
}
