import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import InfrastructureOverviewPage from "./InfrastructureOverviewPage";
import { QueryProvider } from "../../query/QueryProvider";

describe("InfrastructureOverviewPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("labels absent capacity facts as unknown instead of inventing zero values", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      headers: new Headers({ "content-type": "application/json" }),
      json: () => Promise.resolve({
        hosts: [{
          id: "host-1",
          hostname: "unraid",
          operatingSystem: "Unraid",
          kernelVersion: "",
          architecture: "",
          logicalCpuCount: 0,
          totalMemoryBytes: 0,
          presence: "Present",
          lastSeenAt: "2026-08-02T00:00:00Z",
        }],
        serviceCount: 78,
        unhealthyServiceCount: 0,
        containerCount: 101,
        networkCount: 83,
        volumeCount: 275,
      }),
    }));

    render(<QueryProvider><MemoryRouter><InfrastructureOverviewPage /></MemoryRouter></QueryProvider>);

    expect((await screen.findAllByText("Onbekend")).length).toBeGreaterThanOrEqual(2);
    expect(screen.getAllByText("Niet geïnventariseerd")).toHaveLength(2);
    expect(screen.queryByText("0 GB")).not.toBeInTheDocument();
  });

  it("does not label a missing host as healthy and translates its presence status", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      headers: new Headers({ "content-type": "application/json" }),
      json: () => Promise.resolve({
        latestSnapshot: { id: "snapshot-1", capturedAt: "2026-08-22T20:03:19Z" },
        hosts: [{
          id: "host-1",
          hostname: "E2E-Fidelity-Host",
          operatingSystem: "Linux",
          kernelVersion: "",
          architecture: "x86_64",
          logicalCpuCount: 8,
          totalMemoryBytes: 16_000_000_000,
          presence: "Missing",
          lastSeenAt: "2026-08-22T20:03:19Z",
        }],
        serviceCount: 58,
        proposedServiceCount: 0,
        missingServiceCount: 43,
        unhealthyServiceCount: 0,
        unprotectedServiceCount: 44,
      }),
    }));

    render(<QueryProvider><MemoryRouter><InfrastructureOverviewPage /></MemoryRouter></QueryProvider>);

    const statusCard = (await screen.findByText("Status")).closest(".metric-card");
    expect(statusCard).toHaveTextContent("Niet aangetroffen");
    expect(statusCard).not.toHaveTextContent("Missing");
    const topology = screen.getByRole("heading", { name: "Systeemkaart" }).closest("section");
    expect(topology).not.toBeNull();
    expect(within(topology!).getByText("Niet aangetroffen")).toBeInTheDocument();
    expect(within(topology!).queryByText("Gezond")).not.toBeInTheDocument();
    const runtimeSecurity = screen.getByText("Runtime security").closest(".metric-card");
    expect(runtimeSecurity).toHaveTextContent("Onbekend");
    expect(runtimeSecurity).toHaveTextContent("Host niet aangetroffen");
  });
});
