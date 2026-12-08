import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { LeafWikiImportPanel } from "./LeafWikiImportPanel";

function response(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

describe("LeafWikiImportPanel", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("blocks importing when preflight reports blockers, and offers no import button", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/admin/imports/preflight") {
        return response({
          status: "NoApplicableAdapter",
          jobId: null,
          adapterName: null,
          discoveredCount: 0,
          plannedCount: 0,
          items: [],
          warnings: [],
          blockers: ["Geen adapter kan deze bron interpreteren."]
        });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<LeafWikiImportPanel />);
    await user.type(screen.getByLabelText("Relatief pad onder de importmap"), "leeg-pad");
    await user.click(screen.getByRole("button", { name: "Preflight uitvoeren" }));

    expect(await screen.findByText("Geen adapter kan deze bron interpreteren.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Importeren" })).not.toBeInTheDocument();
  });

  it("runs preflight, execute and rollback end to end when there are no blockers", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/admin/imports/preflight") {
        return response({
          status: "Ready",
          jobId: "job-1",
          adapterName: "filesystem-markdown",
          discoveredCount: 1,
          plannedCount: 1,
          items: [{ sourceIdentity: "welkom.md", kind: "Markdown", proposedTitle: "Welkom", proposedParentSourceIdentity: null, conflict: "None", conflictDetail: null }],
          warnings: [],
          blockers: []
        });
      }
      if (typeof input === "string" && input.startsWith("/api/v1/admin/imports/job-1/execute")) {
        expect(init?.method).toBe("POST");
        return response({ status: "Success", imported: 1, skipped: 0, failed: 0, sourceUnchangedAfterExecution: true, diagnostics: [] });
      }
      if (input === "/api/v1/admin/imports/job-1/rollback") {
        return response({ status: "Success", removedPages: 1, preservedPages: 0, removedAttachments: 0 });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<LeafWikiImportPanel />);
    await user.type(screen.getByLabelText("Relatief pad onder de importmap"), "leafwiki-export");
    await user.click(screen.getByRole("button", { name: "Preflight uitvoeren" }));

    expect(await screen.findByText(/1 item\(s\) gevonden/)).toBeInTheDocument();
    expect(screen.getByRole("cell", { name: "Welkom" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Importeren" }));
    expect(await screen.findByText(/1 geïmporteerd/)).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Importtaak ongedaan maken" }));
    expect(await screen.findByText(/1 pagina's verwijderd/)).toBeInTheDocument();
  });
});
