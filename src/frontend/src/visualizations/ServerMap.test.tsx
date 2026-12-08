import { render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router";
import { describe, expect, it, vi } from "vitest";
import type { InfrastructureOverview } from "../api/infrastructureTypes";
import { mockUseReducedMotion, motionMockProxy } from "../test/motionTestUtils";
import { ServerMap } from "./ServerMap";
import { shortHostLabel } from "./hostLabel";

vi.mock("motion/react", () => ({ motion: motionMockProxy, useReducedMotion: mockUseReducedMotion }));

const overview: InfrastructureOverview = {
  latestSnapshot: null,
  hosts: [
    {
      id: "host-1",
      sourceKey: "host:unraid",
      hostname: "unraid-01",
      operatingSystem: "Unraid 7.0",
      kernelVersion: "6.1",
      architecture: "x86_64",
      logicalCpuCount: 16,
      totalMemoryBytes: 64_000_000_000,
      presence: "Present",
      lastSeenAt: "2026-08-01T00:00:00Z"
    }
  ],
  serviceCount: 12,
  proposedServiceCount: 1,
  missingServiceCount: 0,
  unhealthyServiceCount: 2,
  unprotectedServiceCount: 3
};

describe("ServerMap", () => {
  it("exposes an accessible name summarizing the real service/health counts, not a decorative-only image", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<MemoryRouter><ServerMap overview={overview} /></MemoryRouter>);
    const figure = screen.getByRole("group", {
      name: "Serverkaart: host unraid-01 is aanwezig, 12 services geregistreerd, 0 niet aangetroffen en 2 ongezond."
    });
    expect(figure).toBeInTheDocument();
  });

  it("renders every node's real label and value text, not placeholder content", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<MemoryRouter><ServerMap overview={overview} /></MemoryRouter>);
    expect(screen.getByText("unraid-01")).toBeInTheDocument();
    expect(screen.getByText("12 geregistreerd")).toBeInTheDocument();
    expect(screen.getByText("3 open")).toBeInTheDocument();
    expect(screen.getByText("2 aandacht")).toBeInTheDocument();
  });

  it("makes every system-map card a keyboard-accessible route to its matching section", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<MemoryRouter><ServerMap overview={overview} /></MemoryRouter>);
    const map = within(screen.getByRole("group", { name: /Serverkaart/ }));

    expect(map.getByRole("link", { name: "unraid-01: Unraid 7.0 openen" })).toHaveAttribute("href", "/infrastructure");
    expect(map.getByRole("link", { name: "Services: 12 geregistreerd openen" })).toHaveAttribute("href", "/infrastructure/services");
    expect(map.getByRole("link", { name: "Opslag: Capaciteit openen" })).toHaveAttribute("href", "/infrastructure/storage");
    expect(map.getByRole("link", { name: "Back-ups: 3 open openen" })).toHaveAttribute("href", "/runbooks");
    expect(map.getByRole("link", { name: "Health: 2 aandacht openen" })).toHaveAttribute("href", "/infrastructure/services?status=attention");
  });

  it("shows only the short name portion of a real 'Name — address' hostname in the compact node, not the full value", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const longHostOverview: InfrastructureOverview = {
      ...overview,
      hosts: [{ ...overview.hosts[0]!, hostname: "Unraid — 192.0.2.10" }],
    };
    const { container } = render(<MemoryRouter><ServerMap overview={longHostOverview} /></MemoryRouter>);

    const hostLabel = container.querySelector(".map-node.host")?.parentElement?.querySelector(".map-label");
    expect(hostLabel?.textContent).toBe("Unraid");
    expect(hostLabel?.textContent).not.toContain("192.0.2.10");
    // Short enough now that no truncation title is needed.
    const hostTitle = container.querySelector(".map-node.host")?.parentElement?.querySelector("title");
    expect(hostTitle).toBeNull();
  });

  it("still truncates a real name portion that is itself long, once the address suffix is stripped", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const longNameOverview: InfrastructureOverview = {
      ...overview,
      hosts: [{ ...overview.hosts[0]!, hostname: "Een erg lange hostnaam zonder adressuffix hier" }],
    };
    const { container } = render(<MemoryRouter><ServerMap overview={longNameOverview} /></MemoryRouter>);

    const hostLabel = container.querySelector(".map-node.host")?.parentElement?.querySelector(".map-label");
    expect(hostLabel?.textContent?.length).toBeLessThanOrEqual(16);
    expect(hostLabel?.textContent?.endsWith("…")).toBe(true);
  });

  it("marks a missing host and operational gaps as attention instead of painting every node green", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const missingOverview: InfrastructureOverview = {
      ...overview,
      latestSnapshot: {
        id: "snapshot-1",
        sourceKey: "unraid",
        sourceHash: "hash",
        capturedAt: "2026-08-20T08:00:00Z",
        importedAt: "2026-08-20T08:05:00Z",
        hostCount: 1,
        serviceCount: 12,
      },
      hosts: [{ ...overview.hosts[0]!, presence: "Missing" }],
      unhealthyServiceCount: 0,
      missingServiceCount: 4,
    };
    const { container } = render(<MemoryRouter><ServerMap overview={missingOverview} /></MemoryRouter>);

    expect(screen.getByRole("group", { name: /host unraid-01 is niet aangetroffen/ })).toBeInTheDocument();
    expect(container.querySelector(".map-node.host")).toHaveClass("attention");
    expect(container.querySelector(".map-node.service")?.parentElement?.querySelector(".map-status")).toHaveClass("attention");
    expect(container.querySelector(".map-node.storage")?.parentElement?.querySelector(".map-status")).toHaveClass("neutral");
  });

  describe("shortHostLabel", () => {
    it("keeps only the name before a ' — ' address separator", () => {
      expect(shortHostLabel("Unraid — 192.0.2.10")).toBe("Unraid");
    });

    it("also handles a plain hyphen separator", () => {
      expect(shortHostLabel("Unraid - 192.0.2.10")).toBe("Unraid");
    });

    it("returns the value unchanged when there is no separator to split on", () => {
      expect(shortHostLabel("unraid-01")).toBe("unraid-01");
    });
  });

  // docs/design/v2/motion-specification.md: "Under prefers-reduced-motion: reduce...
  // decorative animation is removed." ServerMap implements this via
  // `initial={reducedMotion ? false : {...}}` on every animated node/edge — passing
  // `initial={false}` to a motion element renders it directly at its animate target
  // on first paint instead of animating in from a hidden state. See
  // src/test/motionTestUtils.tsx for why this is asserted via the prop actually
  // passed, rather than rendered style (not observable synchronously in jsdom).
  it("skips the animate-in transition (initial=false) on every node and edge under prefers-reduced-motion", () => {
    mockUseReducedMotion.mockReturnValue(true);
    const { container } = render(<MemoryRouter><ServerMap overview={overview} /></MemoryRouter>);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).toBe("false");
    }
  });

  it("does animate in from a hidden state on every node and edge when motion is not reduced", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const { container } = render(<MemoryRouter><ServerMap overview={overview} /></MemoryRouter>);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).not.toBe("false");
    }
  });
});
