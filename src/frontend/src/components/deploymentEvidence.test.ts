import { describe, expect, it } from "vitest";
import { deploymentEvidence } from "./deployment-evidence";

describe("deployment evidence", () => {
  it("never turns the pipeline green merely because a deployment row exists", () => {
    const states = deploymentEvidence({ deployments: [{ repositoryUrl: "", commit: "", imageReference: "image:latest", imageDigest: "", deployedAt: null }], healthObservations: [], backups: [] });
    expect(states.find((step) => step.label === "Build")?.state).toBe("Unknown");
    expect(states.find((step) => step.label === "Deployment")?.state).toBe("Unknown");
    expect(states.find((step) => step.label === "Health")?.state).toBe("Unknown");
  });
  it("separates immutable image identity from tag and respects unhealthy and stale checks", () => {
    const now = new Date("2026-10-02T00:00:00Z").getTime();
    const states = deploymentEvidence({ deployments: [{ repositoryUrl: "https://example.test/repo", commit: "a".repeat(40), imageReference: "image:v1", imageDigest: `sha256:${"b".repeat(64)}`, deployedAt: "2026-10-01T22:00:00Z" }], healthObservations: [{ state: "Unhealthy", provenance: { observedAt: "2026-10-01T23:00:00Z" } }], backups: [] }, now);
    expect(states.find((step) => step.label === "Image")?.state).toBe("Current");
    expect(states.find((step) => step.label === "Health")?.state).toBe("Failed");
    const stale = deploymentEvidence({ deployments: [], healthObservations: [{ state: "Healthy", provenance: { observedAt: "2026-09-01T23:00:00Z" } }], backups: [] }, now);
    expect(stale.find((step) => step.label === "Health")?.state).toBe("Stale");
  });
});
