import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { mockUseReducedMotion, motionMockProxy } from "../test/motionTestUtils";
import { projectArtPolygonPoints } from "./projectArtworkGeometry";
import { projectLogoSource } from "./projectLogoSource";
import { ProjectSignature } from "./ProjectSignature";

vi.mock("motion/react", () => ({ motion: motionMockProxy, useReducedMotion: mockUseReducedMotion }));

const project = { id: "project-facturatie", name: "Facturatieplatform", technologies: ["React", "PostgreSQL", ".NET"], status: "Active" };

describe("ProjectSignature", () => {
  it("exposes an accessible name reflecting the real project name and status, not a decorative-only image", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<ProjectSignature project={project} />);
    expect(
      screen.getByRole("img", { name: "Projectillustratie voor Facturatieplatform, status Active." })
    ).toBeInTheDocument();
  });

  it("renders a label for every listed technology, up to the six shown", () => {
    mockUseReducedMotion.mockReturnValue(false);
    render(<ProjectSignature project={project} />);
    expect(screen.getByText("React")).toBeInTheDocument();
    expect(screen.getByText("PostgreSQL")).toBeInTheDocument();
    expect(screen.getByText(".NET")).toBeInTheDocument();
  });

  it("uses a deterministic project-specific mark without turning the project name into a fake logo", () => {
    const first = projectArtPolygonPoints(project.id, 180, 90, 30);
    expect(projectArtPolygonPoints(project.id, 180, 90, 30)).toBe(first);
    expect(projectArtPolygonPoints("project-another", 180, 90, 30)).not.toBe(first);

    const { container } = render(<ProjectSignature project={project} />);
    expect(container.querySelector(".project-core")).toHaveAttribute("points", first);
    expect(container.querySelector(".project-core-label")).toBeNull();
  });

  it("shows a verified bundled logo in the project signature when project identity has a real asset", () => {
    render(<ProjectSignature project={{ ...project, slug: "devrunbook" }} />);
    expect(screen.getByRole("img", { name: "Logo en projectillustratie voor Facturatieplatform, status Active." })).toBeInTheDocument();
    expect(document.querySelector(".project-signature-logo")).toHaveAttribute("src", "/project-icons/devrunbook.png");
  });

  it.each([
    ["blockpilot-autonomous", "/project-icons/blockpilot-autonomous.png"],
    ["chimera", "/project-icons/chimera.png"],
    ["devrunbook", "/project-icons/devrunbook.png"],
    ["dockdeck", "/project-icons/dockdeck.png"],
    ["evidencevault", "/project-icons/evidencevault.png"],
    ["geointel", "/project-icons/geointel.png"],
    ["gifted", "/project-icons/gifted.png"],
    ["infrabinder", "/project-icons/infrabinder.png"],
    ["itworx-knowledge-hub", "/project-icons/knowledge-hub.svg"],
    ["itworx-mcp-hub", "/project-icons/itworx-mcp-hub.png"],
    ["ludarium", "/project-icons/ludarium.png"],
    ["lumaops", "/project-icons/lumaops.svg"],
    ["mcop", "/project-icons/mcop.png"],
    ["microsoft-cloud-operations-platform-mcop", "/project-icons/mcop.png"],
    ["mobilityops", "/project-icons/mobilityops.svg"],
    ["mobilityops-fleet-ops", "/project-icons/mobilityops.svg"],
    ["pokemon-legacy", "/project-icons/pokemon-legacy-rom-builder.png"],
    ["pokemon-legacy-rom-builder", "/project-icons/pokemon-legacy-rom-builder.png"],
    ["launchpad", "/project-icons/project-launchpad.png"],
    ["project-launchpad", "/project-icons/project-launchpad.png"],
    ["projectbrain", "/project-icons/projectbrain.png"],
    ["psforge", "/project-icons/psforge.png"],
    ["psforge-studio", "/project-icons/psforge.png"],
    ["portfolio-itworx-tech", "/project-icons/portfolio-itworx-tech.png"],
    ["ragcore", "/project-icons/ragcore.svg"],
    ["quizmonitor", "/project-icons/quizmonitor.png"],
    ["spoortracker", "/project-icons/spoortracker.png"],
    ["unraid-appops-gateway", "/project-icons/unraid-appops-gateway.png"],
    ["vacatureradar", "/project-icons/vacatureradar.svg"],
    ["widefrog", "/project-icons/widefrog.png"],
  ])("resolves the verified bundled brand asset for %s", (identity, source) => {
    expect(projectLogoSource(identity)).toBe(source);
  });

  it("keeps the temporary verification project on the honest generated-art fallback", () => {
    expect(projectLogoSource("deploy-verification-probe")).toBeNull();
  });

  // docs/design/v2/motion-specification.md: decorative animation is removed under
  // prefers-reduced-motion. See ServerMap.test.tsx / src/test/motionTestUtils.tsx for
  // why this is asserted via the `initial` prop actually passed to each motion
  // element, not rendered style.
  it("skips the animate-in transition on every ring and the core marker under prefers-reduced-motion", () => {
    mockUseReducedMotion.mockReturnValue(true);
    const { container } = render(<ProjectSignature project={project} />);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).toBe("false");
    }
  });

  it("does animate in from a hidden state on every ring and the core marker when motion is not reduced", () => {
    mockUseReducedMotion.mockReturnValue(false);
    const { container } = render(<ProjectSignature project={project} />);
    const animated = container.querySelectorAll("[data-motion-initial]");
    expect(animated.length).toBeGreaterThan(0);
    for (const element of animated) {
      expect(element.getAttribute("data-motion-initial")).not.toBe("false");
    }
  });
});
