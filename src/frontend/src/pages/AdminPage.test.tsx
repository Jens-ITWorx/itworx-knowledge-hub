import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { AdminPage } from "./AdminPage";

describe("AdminPage", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("loads users and backups without exposing filesystem details", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.endsWith("/admin/users")) {
        return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([{ id: "u1", displayName: "Jens", email: "jens@example.test", role: "Administrator", enabled: true, createdAt: "2026-01-01T00:00:00Z", lastLoginAt: null }]) });
      }
      if (input.endsWith("/service-accounts")) {
        return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      }
      return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [{ backupId: "backup-1", createdAt: "2026-01-02T00:00:00Z", totalSizeBytes: 1024, tableCount: 6, totalRowCount: 1, attachmentCount: 0, schemaVersion: "v1", productVersion: "1.0.1" }] }) });
    }));

    render(<AdminPage />);

    expect(await screen.findByText("jens@example.test")).toBeInTheDocument();
    expect(screen.getByText("backup-1")).toBeInTheDocument();
    expect(screen.getByRole("heading", { name: "Serviceaccounts" })).toBeInTheDocument();
    expect(screen.queryByText(/mnt\\|var\\|postgres/i)).toBeNull();
  });

  it("creates a least-privilege import token and shows it once", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts") && init?.method === "POST") {
        if (typeof init.body !== "string") throw new Error("JSON-body verwacht");
        const body: unknown = JSON.parse(init.body);
        expect(body).toMatchObject({ scopes: ["pages:read", "pages:write", "attachments:read", "attachments:write"] });
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ serviceAccountId: "sa1", tokenId: "t1", rawToken: "ikh_secret_once" })) });
      }
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<AdminPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Importserviceaccount aanmaken (pagina's en bijlagen)" }));

    expect(await screen.findByTestId("service-account-token")).toHaveTextContent("ikh_secret_once");
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/service-accounts", expect.objectContaining({ method: "POST" }));
  });

  it("creates a review-only document intake token", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts") && init?.method === "POST") {
        if (typeof init.body !== "string") throw new Error("JSON-body verwacht");
        expect(JSON.parse(init.body)).toMatchObject({ scopes: ["knowledge:search", "pages:read", "projects:read", "ingestion:write"] });
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ serviceAccountId: "sa4", tokenId: "t4", rawToken: "ikh_intake_once" })) });
      }
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    render(<AdminPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Kennisintegratie serviceaccount aanmaken" }));
    expect(await screen.findByTestId("service-account-token")).toHaveTextContent("ikh_intake_once");
  });

  it("creates a least-privilege automation token scoped for infrastructure/projects/runbooks", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts") && init?.method === "POST") {
        if (typeof init.body !== "string") throw new Error("JSON-body verwacht");
        const body: unknown = JSON.parse(init.body);
        expect(body).toMatchObject({
          scopes: [
            "infrastructure:read", "infrastructure:write",
            "projects:read", "projects:write", "project-updates:append",
            "runbooks:read", "runbooks:write"
          ]
        });
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ serviceAccountId: "sa2", tokenId: "t2", rawToken: "ikh_automation_once" })) });
      }
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<AdminPage />);
    fireEvent.click(await screen.findByRole(
      "button",
      { name: "Automatiseringsserviceaccount aanmaken (infrastructuur, projecten, runbooks)" }
    ));

    expect(await screen.findByTestId("service-account-token")).toHaveTextContent("ikh_automation_once");
  });

  it("creates a least-privilege migration token scoped only for imports, distinct from the automation preset", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts") && init?.method === "POST") {
        if (typeof init.body !== "string") throw new Error("JSON-body verwacht");
        const body: unknown = JSON.parse(init.body);
        expect(body).toMatchObject({ scopes: ["imports:read", "imports:execute"] });
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ serviceAccountId: "sa3", tokenId: "t3", rawToken: "ikh_migration_once" })) });
      }
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<AdminPage />);
    fireEvent.click(await screen.findByRole(
      "button",
      { name: "Migratieserviceaccount aanmaken (LeafWiki-import)" }
    ));

    expect(await screen.findByTestId("service-account-token")).toHaveTextContent("ikh_migration_once");
  });

  it("imports a curated inventory package through the guarded API route", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.includes("/infrastructure/changes")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve([]) });
      if (input.includes("/infrastructure/services?")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.endsWith("/inventory/curated-package") && init?.method === "POST") {
        expect(init.headers).toMatchObject({ "Idempotency-Key": "curated-inventory-hash-123" });
        return Promise.resolve({
          ok: true,
          status: 200,
          text: () => Promise.resolve(JSON.stringify({
            inventory: { snapshotId: "snapshot-1", alreadyImported: false, addedServices: 1, updatedServices: 0, missingServices: 0, preservedEditorialProfiles: 0, preservedOverrides: 0 },
            createdEditorialProfiles: 1,
            confirmedServices: 1,
            archivedServices: 0,
          })),
        });
      }
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const file = new File(
      [JSON.stringify({ inventory: { sourceHash: "hash-123", services: [] }, services: [] })],
      "structured-inventory-package.json",
      { type: "application/json" },
    );

    render(<AdminPage />);

    const input = await screen.findByLabelText("JSON-pakket");
    await userEvent.upload(input, file);
    await userEvent.click(screen.getByRole("button", { name: "Pakket controleren en importeren" }));

    // The inventory panel can still show its own loading status at this moment, so
    // select the result message itself rather than "the" status region.
    expect(await screen.findByText(/1 nieuwe services, 1 profielen en 1 bevestigingen/)).toHaveAttribute("role", "status");
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/infrastructure/inventory/curated-package",
      expect.objectContaining({ method: "POST" }),
    );
    // The inventory panel reloads after a successful import; that request starts in a
    // later render than the success message, so wait for it instead of sampling once.
    await waitFor(() =>
      expect(fetchMock.mock.calls.filter(([input]) => String(input).includes("/infrastructure/services?")).length).toBe(2));
  });

  // V2-M7: closes the recovery-token admin UI gap (CURRENT_STATE.md "What is not yet
  // complete") — proves the one-time token is requested per user and displayed
  // exactly once, matching the same "shown once" contract already established for
  // service-account tokens above.
  it("issues a one-time recovery token for a specific user", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([{ id: "u1", displayName: "Vergeetachtig", email: "vergeetachtig@example.test", role: "Editor", enabled: true, createdAt: "2026-01-01T00:00:00Z", lastLoginAt: null }]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.includes("/infrastructure/changes")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve([]) });
      if (input.includes("/infrastructure/services?")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.endsWith("/admin/users/u1/recovery-tokens") && init?.method === "POST") {
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ token: "ikhrec_once_secret", expiresAt: "2026-01-02T00:00:00Z" })) });
      }
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<AdminPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Herstelcode aanmaken" }));

    expect(await screen.findByTestId("recovery-token")).toHaveTextContent("ikhrec_once_secret");
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/admin/users/u1/recovery-tokens", expect.objectContaining({ method: "POST" }));
  });

  // V2-M7: closes the trash-purge admin UI gap. Confirms the honest "nothing
  // eligible" case as well as the button being wired to the real endpoint — the
  // retention-window behavior itself is already covered at the integration level
  // (Knowledge/TrashPurgeTests.cs).
  it("triggers a trash purge and reports the real purged count, including zero", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-Token" }) });
      if (input.endsWith("/admin/users")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve([]) });
      if (input.endsWith("/admin/backups")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.endsWith("/service-accounts")) return Promise.resolve({ ok: true, status: 200, json: () => Promise.resolve({ items: [] }) });
      if (input.includes("/infrastructure/changes")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve([]) });
      if (input.includes("/infrastructure/services?")) return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve({ items: [], nextCursor: null }) });
      if (input.endsWith("/admin/trash/purge") && init?.method === "POST") {
        return Promise.resolve({ ok: true, status: 200, text: () => Promise.resolve(JSON.stringify({ purgedCount: 0 })) });
      }
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<AdminPage />);
    fireEvent.click(await screen.findByRole("button", { name: "Prullenbak legen" }));

    // Two status regions can be present at once (the inventory panel may still be
    // loading); select the purge result itself instead of "the" status region.
    expect(await screen.findByText(/Geen pagina's kwamen in aanmerking voor definitieve verwijdering/)).toHaveAttribute("role", "status");
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/admin/trash/purge", expect.objectContaining({ method: "POST" }));
  });
});
