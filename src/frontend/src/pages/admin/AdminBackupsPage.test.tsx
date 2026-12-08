import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { QueryProvider } from "../../query/QueryProvider";
import { requestBodyObject, requestUrl } from "../../test-utils/request";
import { MemoryRouter } from "react-router";
import AdminBackupsPage from "./AdminBackupsPage";

describe("AdminBackupsPage", () => {
  afterEach(() => { resetCsrfCache(); vi.unstubAllGlobals(); });

  it("shows persisted backup evidence and protects a backup with its current ETag", async () => {
    let protectedValue = false;
    let protectionETag = "backup-v4";
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(input);
      if (url === "/api/v1/admin/backups") return jsonResponse({ items: [backup({ protected: protectedValue, protectionETag })] });
      if (url === "/api/v1/admin/backups/status") return jsonResponse(backupStatus);
      if (url === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF-Token", token: "csrf" });
      if (url === "/api/v1/admin/backups/backup-42/protection" && init?.method === "PUT") {
        expect(requestBodyObject(init)).toEqual({ protected: true });
        expect(new Headers(init.headers).get("If-Match")).toBe('"backup-v4"');
        protectedValue = true;
        protectionETag = "backup-v5";
        return jsonResponse({ backupId: "backup-42", protected: true, protectionETag });
      }
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<QueryProvider><MemoryRouter><AdminBackupsPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByText("dagelijks om 02:00 UTC")).toBeInTheDocument();
    expect(screen.getByText("Geen hubplanning actief")).toBeInTheDocument();
    expect(screen.getByText("Verwacht uiterlijk").parentElement).toHaveTextContent(/3.*2026/);
    expect(screen.getByText(/laatst volledig hersteld en geverifieerd/)).toBeInTheDocument();
    expect(screen.getByText(/Integriteit: 2.*2026/)).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Back-up beschermen" }));
    await waitFor(() => expect(fetchMock).toHaveBeenCalledWith("/api/v1/admin/backups/backup-42/protection", expect.objectContaining({ method: "PUT" })));
    expect(await screen.findByText("Back-upbescherming bijgewerkt.")).toHaveAttribute("role", "status");
    expect(await screen.findByText("Beschermd")).toBeInTheDocument();
  });

  function renderWithStatus(status: Record<string, unknown>) {
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/admin/backups") return jsonResponse({ items: [backup()] });
      if (url === "/api/v1/admin/backups/status") return jsonResponse({ ...backupStatus, ...status });
      throw new Error(`Unexpected request: ${url}`);
    }));
    render(<QueryProvider><MemoryRouter><AdminBackupsPage /></MemoryRouter></QueryProvider>);
  }

  it("shows the internal planner as authority with its next run and the current interval's job", async () => {
    renderWithStatus({
      scheduleAuthority: "Application", schedulerState: "Active", scheduleDescription: "Elke 24 uur wordt een back-up ingepland.",
      nextScheduledRun: "2026-10-03T00:00:00Z", currentIntervalJobStatus: "Succeeded",
    });

    expect(await screen.findByText("Interne planning van de hub")).toBeInTheDocument();
    expect(screen.getByText("Elke 24 uur wordt een back-up ingepland.")).toBeInTheDocument();
    expect(screen.getByText("Taak voor dit interval").parentElement).toHaveTextContent("Geslaagd");
    expect(screen.getByText("Volgende door de hub geplande run").parentElement).toHaveTextContent(/3.*2026/);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("does not hide a failed newer attempt behind older green evidence", async () => {
    renderWithStatus({ state: "Failing", lastFailedBackupAt: "2026-10-03T02:05:00Z" });

    expect(await screen.findByRole("alert")).toHaveTextContent("De laatste back-uppoging is mislukt");
    expect(screen.getByText(/Status: Laatste poging mislukt/)).toBeInTheDocument();
  });

  it("explains why an enabled planner cannot run", async () => {
    renderWithStatus({ schedulerState: "ActorNotAdministrator", schedulerMessage: "Het ingestelde account is geen actieve beheerder meer; de planning is gestopt." });

    expect(await screen.findByRole("alert")).toHaveTextContent("geen actieve beheerder meer");
    expect(screen.getByText("Geen hubplanning actief")).toBeInTheDocument();
  });
});

function backup(overrides: { protected?: boolean; protectionETag?: string } = {}) {
  return {
    backupId: "backup-42", createdAt: "2026-10-02T10:00:00Z", totalSizeBytes: 2048, tableCount: 18,
    totalRowCount: 240, attachmentCount: 3, schemaVersion: "17", productVersion: "1.2.3",
    protected: overrides.protected ?? false, protectionETag: overrides.protectionETag ?? "backup-v4",
    integrityVerifiedAt: "2026-10-02T11:00:00Z", restoreVerifiedAt: "2026-10-02T12:00:00Z", lastRestoreSucceeded: true
  };
}

const backupStatus = {
  state: "Current", scheduleAuthority: "External", scheduleDescription: "dagelijks om 02:00 UTC",
  nextScheduledRun: null, nextExpectedBy: "2026-10-03T02:00:00Z", lastSuccessfulBackupAt: "2026-10-02T10:00:00Z",
  lastIntegrityVerifiedAt: "2026-10-02T11:00:00Z", lastVerifiedRestoreAt: "2026-10-02T12:00:00Z", restoreConfidence: "Verified",
  storedBackupBytes: 2048, protectedCount: 0, expectedIntervalHours: 24, applicationRetentionCount: 1,
  dailyRetentionExpectation: 7, weeklyRetentionExpectation: 4, monthlyRetentionExpectation: 12, restoreVerificationMaxAgeDays: 30
};
function jsonResponse(body: unknown) { return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } }); }
