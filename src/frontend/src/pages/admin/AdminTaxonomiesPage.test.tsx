import { render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryProvider } from "../../query/QueryProvider";
import { MemoryRouter } from "react-router";
import AdminTaxonomiesPage from "./AdminTaxonomiesPage";
import { requestUrl } from "../../test-utils/request";

describe("AdminTaxonomiesPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("renders classifications from the existing service and override catalogs", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/infrastructure/services?limit=100") return jsonResponse({ items: [service("Compute"), service("Compute"), service("Storage")], nextCursor: "next-page", totalCount: 103 });
      if (url.startsWith("/api/v1/infrastructure/overrides/catalog?targetKind=")) {
        const target = new URL(url, "http://localhost").searchParams.get("targetKind");
        return jsonResponse({ targetKind: target, fields: target === "Service" ? [{ fieldName: "health", displayLabel: "Healthstatus", valueKind: "Enum", maxStringLength: 0, allowedEnumValues: ["Unknown", "Healthy"] }] : [] });
      }
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<QueryProvider><MemoryRouter><AdminTaxonomiesPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByText("Compute")).toBeInTheDocument();
    expect(screen.getByText("2 van 3 geladen services")).toBeInTheDocument();
    expect(screen.getByText("Healthstatus")).toBeInTheDocument();
    expect(screen.getByText("Service · Unknown, Healthy")).toBeInTheDocument();
    expect(screen.getByText(/aantallen hierboven zijn alleen voor de geladen pagina/)).toBeInTheDocument();
  });
});

function service(category: string) {
  return { id: `service-${category}`, sourceKey: "test", name: "test", detectedName: "test", category, summary: "", runtimeKind: "container", runtimeStatus: "running", health: "Healthy", presence: "Present", confidence: "High", imageReference: "", projectId: null, backupStatus: "Unknown", isFavorite: false, isHidden: false, componentCount: 0, endpointCount: 0, volumeCount: 0, databaseCount: 0, lastSeenAt: "2026-10-02T10:00:00Z" };
}
function jsonResponse(body: unknown) { return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } }); }
