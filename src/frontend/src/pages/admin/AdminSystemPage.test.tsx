import { render, screen, within } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { MemoryRouter } from "react-router";
import { QueryProvider } from "../../query/QueryProvider";
import { requestUrl } from "../../test-utils/request";
import type { SystemInfoResponse } from "../../api/platformTypes";
import AdminSystemPage from "./AdminSystemPage";

describe("AdminSystemPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("shows the reported release identity and labels missing evidence as unknown", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/system/info") return jsonResponse(systemInfo);
      if (url === "/api/v1/admin/staging-cleanup/status") return jsonResponse(cleanupStatus);
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<QueryProvider><MemoryRouter><AdminSystemPage /></MemoryRouter></QueryProvider>);

    const identity = await screen.findByRole("region", { name: "Runtime-identiteit" });
    expect(within(identity).getByText("Broncommit (SHA)").parentElement).toHaveTextContent("source-commit-123");
    expect(within(identity).getByText("Image repository").parentElement).toHaveTextContent("ghcr.io/itworx/knowledge-hub");
    expect(within(identity).getByText("Image tag").parentElement).toHaveTextContent("1.2.3");
    expect(within(identity).getByText("Image ID").parentElement).toHaveTextContent("sha256:container-id");
    expect(within(identity).getByText("Image digest").parentElement).toHaveTextContent("sha256:image-digest");
    expect(within(identity).getByText("Buildtijd").parentElement).toHaveTextContent(/1 okt 2026/);
    expect(within(identity).getByText("OpenAPI-hash").parentElement).toHaveTextContent("openapi-hash-123");
    expect(within(identity).getByText("Frontend-buildhash").parentElement).toHaveTextContent("Onbekend");
    expect(within(identity).getByText("Deploytijd").parentElement).toHaveTextContent("Onbekend");
    expect(within(identity).getByText("Inventarissnapshot-ID").parentElement).toHaveTextContent("Onbekend");
    expect(within(identity).getByText("Back-up-ID").parentElement).toHaveTextContent("backup-42");
    expect(within(identity).getByText("Repositoryvergelijking").parentElement).toHaveTextContent("Onbekend");
    expect(within(identity).queryByText(/ahead|behind/i)).not.toBeInTheDocument();
  });
});

const systemInfo: SystemInfoResponse = {
  product: "ItWorx Knowledge Hub",
  version: "1.2.3",
  commit: "runtime-commit-456",
  schemaVersion: "20261002",
  environment: "Production",
  primaryLocale: "nl-BE",
  timeZone: "Europe/Brussels",
  uptimeSeconds: 60,
  release: {
    semanticVersion: "1.2.3",
    releaseTag: "v1.2.3",
    sourceCommit: "source-commit-123",
    imageRepository: "ghcr.io/itworx/knowledge-hub",
    imageTag: "1.2.3",
    imageId: "sha256:container-id",
    imageDigest: "sha256:image-digest",
    buildTimestamp: "2026-10-01T10:00:00Z",
    deploymentTimestamp: null,
    openApiVersion: "1.2.3",
    openApiHash: "openapi-hash-123",
    frontendBuildHash: null,
    databaseMigrationRange: "Initial..PlatformFoundations",
    inventorySnapshotId: null,
    backupId: "backup-42",
  },
};

const cleanupStatus = {
  activeSessionCount: 0,
  expiredPendingCleanupCount: 0,
  runInProgress: false,
  lastRunStartedAt: null,
  lastRunCompletedAt: null,
  lastRunTrigger: null,
  lastResult: null,
};

function jsonResponse(body: unknown) {
  return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } });
}
