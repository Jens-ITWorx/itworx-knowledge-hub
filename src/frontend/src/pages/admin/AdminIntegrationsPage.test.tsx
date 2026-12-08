import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { MemoryRouter } from "react-router";
import { QueryProvider } from "../../query/QueryProvider";
import { requestBodyObject, requestUrl } from "../../test-utils/request";
import type { DataSourceSummary } from "../../api/platformTypes";
import AdminIntegrationsPage from "./AdminIntegrationsPage";

describe("AdminIntegrationsPage", () => {
  afterEach(() => { resetCsrfCache(); vi.unstubAllGlobals(); });

  it("registers a source, updates it with its ETag, and records an honest operator observation", async () => {
    let source: DataSourceSummary | null = null;
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(input);
      if (url === "/api/v1/admin/data-sources?limit=50" && !init?.method) {
        return jsonResponse({ items: source ? [source] : [], nextCursor: null });
      }
      if (url === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF-Token", token: "csrf" });
      if (url === "/api/v1/admin/data-sources" && init?.method === "POST") {
        expect(requestBodyObject(init)).toEqual({
          sourceKey: "gitea-primary",
          displayName: "Gitea primair",
          kind: "Gitea",
          expectedIntervalHours: 24,
        });
        source = dataSource();
        return jsonResponse(source, 201);
      }
      if (url === "/api/v1/admin/data-sources/source-1" && init?.method === "PUT") {
        expect(new Headers(init.headers).get("If-Match")).toBe('"source-v1"');
        expect(requestBodyObject(init)).toEqual({ displayName: "Gitea productie", enabled: true, expectedIntervalHours: 12 });
        source = { ...source!, displayName: "Gitea productie", expectedIntervalHours: 12, eTag: "source-v2" };
        return jsonResponse(source);
      }
      if (url === "/api/v1/admin/data-sources/source-1/observations" && init?.method === "POST") {
        expect(new Headers(init.headers).get("If-Match")).toBe('"source-v2"');
        expect(requestBodyObject(init)).toEqual({ success: false, recordCount: 18, errorCode: "validation", correlationId: "sync-run-18" });
        source = { ...source!, state: "Failed", configurationState: "Reported", recordCount: 18, lastErrorCode: "validation", lastCorrelationId: "sync-run-18", eTag: "source-v3" };
        return jsonResponse(source);
      }
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<QueryProvider><MemoryRouter><AdminIntegrationsPage /></MemoryRouter></QueryProvider>);
    await user.click(await screen.findByRole("button", { name: "Bron toevoegen" }));
    await user.type(screen.getByLabelText("Unieke broncode"), "gitea-primary");
    await user.type(screen.getByLabelText("Weergavenaam"), "Gitea primair");
    await user.selectOptions(screen.getByLabelText("Brontype"), "Gitea");
    await user.click(screen.getByRole("button", { name: "Bron registreren" }));

    expect(await screen.findByText("Externe gegevensbron geregistreerd.")).toHaveAttribute("role", "status");
    const row = screen.getByText("Gitea primair").closest("article");
    expect(row).not.toBeNull();
    await user.click(within(row!).getByText("Configuratie aanpassen"));
    await user.clear(within(row!).getByLabelText("Weergavenaam"));
    await user.type(within(row!).getByLabelText("Weergavenaam"), "Gitea productie");
    await user.clear(within(row!).getByLabelText("Verwachte interval (uur)"));
    await user.type(within(row!).getByLabelText("Verwachte interval (uur)"), "12");
    await user.click(within(row!).getByRole("button", { name: "Configuratie opslaan" }));

    expect(await screen.findByText("Configuratie van Gitea primair opgeslagen.")).toHaveAttribute("role", "status");
    expect(await screen.findByText("Gitea productie")).toBeInTheDocument();
    await user.click(within(row!).getByText("Operatorwaarneming registreren"));
    await user.click(within(row!).getByRole("checkbox", { name: "Externe run is geslaagd" }));
    await user.selectOptions(within(row!).getByLabelText("Foutcategorie"), "validation");
    await user.type(within(row!).getByLabelText("Waargenomen recordaantal"), "18");
    await user.type(within(row!).getByLabelText("Correlatie-ID (optioneel)"), "sync-run-18");
    await user.click(within(row!).getByRole("button", { name: "Waarneming opslaan" }));

    expect(await screen.findByText("Operatorwaarneming voor Gitea productie geregistreerd.")).toHaveAttribute("role", "status");
    expect(await screen.findByText(/Gerapporteerde status: fout gemeld/)).toBeInTheDocument();
    expect(screen.getByText(/geen automatische controle of verbindingsproef/)).toBeInTheDocument();
  });
});

function dataSource(): DataSourceSummary {
  return {
    id: "source-1",
    sourceKey: "gitea-primary",
    displayName: "Gitea primair",
    kind: "Gitea",
    enabled: true,
    state: "Unknown",
    configurationState: "Unknown",
    syncAuthority: "External",
    expectedIntervalHours: 24,
    lastAttemptAt: null,
    lastSuccessAt: null,
    lastFailureAt: null,
    dataObservedAt: null,
    recordCount: null,
    lastErrorCode: null,
    lastCorrelationId: null,
    eTag: "source-v1",
    actions: ["Configure", "ReportObservation"],
  };
}

function jsonResponse(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
}
