import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { InfrastructureServiceDetail } from "../api/infrastructureTypes";
import { mockUseReducedMotion, motionMockProxy } from "../test/motionTestUtils";
import { ServiceTopology } from "./ServiceTopology";

vi.mock("motion/react", () => ({ motion: motionMockProxy, useReducedMotion: mockUseReducedMotion }));

const provenance = { sourceKey: "docker", confidence: "High", lastSnapshotId: "snap-1", observedAt: "2026-08-01T00:00:00Z" };

const baseDetail = {
  service: {
    id: "service-1",
    sourceKey: "docker:api",
    name: "facturatie-api",
    detectedName: "facturatie-api",
    category: "container",
    summary: "",
    runtimeKind: "container",
    runtimeStatus: "running",
    health: "Healthy",
    presence: "Present",
    confidence: "High",
    imageReference: "itworx/facturatie-api:1.0",
    projectId: null,
    isFavorite: false,
    isHidden: false,
    componentCount: 0,
    endpointCount: 0,
    volumeCount: 0,
    databaseCount: 0,
    lastSeenAt: "2026-08-01T00:00:00Z"
  },
  editorialProfile: null,
  editorialETag: "etag-1",
  overrides: [],
  components: [],
  endpoints: [],
  networks: [],
  volumes: [],
  databases: [],
  dependencies: [],
  healthObservations: [],
  deployments: [],
  backups: []
} satisfies InfrastructureServiceDetail;

describe("ServiceTopology", () => {
  it("shows an honest empty state rather than a misleading diagram when there are no component relations yet", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<ServiceTopology detail={baseDetail} />);
    expect(screen.getByText("Nog geen componentrelaties")).toBeInTheDocument();
  });

  it("exposes an accessible name and renders every real component/database/endpoint node once relations exist", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const detail: InfrastructureServiceDetail = {
      ...baseDetail,
      components: [{ id: "c1", provenance, name: "worker", kind: "container", runtimeId: "r1", status: "running", imageReference: "img:1" }],
      databases: [{ id: "d1", provenance, name: "facturatie-db", engine: "postgres", version: "18", host: "db", port: 5432, hostPortPublished: false }],
      endpoints: [{ id: "e1", provenance, scheme: "https", host: "api.internal", publishedPort: 443, targetPort: 443, url: "https://api.internal", isPublic: false }]
    };
    render(<ServiceTopology detail={detail} />);
    expect(screen.getByRole("img", { name: "Topologie van facturatie-api" })).toBeInTheDocument();
    expect(screen.getByText("facturatie-api")).toBeInTheDocument();
    expect(screen.getByText("worker")).toBeInTheDocument();
    expect(screen.getByText("facturatie-db")).toBeInTheDocument();
    expect(screen.getByText(":443")).toBeInTheDocument();
  });

  // docs/design/v2/motion-specification.md: topology diagrams must render their
  // final state under prefers-reduced-motion. See ServerMap.test.tsx /
  // src/test/motionTestUtils.tsx for why this is asserted via the `initial` prop
  // actually passed to each motion element, not rendered style.
  it("skips the animate-in transition on every node and edge under prefers-reduced-motion", () => {
    mockUseReducedMotion.mockReturnValue(true);
    const detail: InfrastructureServiceDetail = {
      ...baseDetail,
      components: [{ id: "c1", provenance, name: "worker", kind: "container", runtimeId: "r1", status: "running", imageReference: "img:1" }]
    };
    const { container } = render(<ServiceTopology detail={detail} />);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).toBe("false");
    }
  });

  it("does animate in from a hidden state on every node and edge when motion is not reduced", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const detail: InfrastructureServiceDetail = {
      ...baseDetail,
      components: [{ id: "c1", provenance, name: "worker", kind: "container", runtimeId: "r1", status: "running", imageReference: "img:1" }]
    };
    const { container } = render(<ServiceTopology detail={detail} />);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).not.toBe("false");
    }
  });

  it("marks truncated labels with an ellipsis, preserves the full name and positions the network key", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const longName = "zeer-lange-componentnaam-voor-productie";
    const detail: InfrastructureServiceDetail = {
      ...baseDetail,
      components: [{ id: "c1", provenance, name: longName, kind: "container", runtimeId: "r1", status: "running", imageReference: "img:1" }],
      networks: [{ id: "n1", provenance, name: "frontend", driver: "bridge", scope: "local", internal: false }],
    };

    const { container } = render(<ServiceTopology detail={detail} />);
    const componentNode = container.querySelector('[data-topology-node="c1"]');
    expect(componentNode?.querySelector("text")).toHaveTextContent(/…$/);
    expect(componentNode?.querySelector("title")).toHaveTextContent(longName);
    expect(container.querySelector(".topology-network-key")).toHaveAttribute("transform", "translate(12 238)");
    expect(screen.getByText("1 netwerk")).toBeInTheDocument();
  });
});
