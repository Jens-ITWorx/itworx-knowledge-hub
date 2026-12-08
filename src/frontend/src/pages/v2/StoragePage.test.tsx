import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import type { InfrastructureStorageRow } from "../../api/infrastructureTypes";
import StoragePage from "./StoragePage";

function jsonResponse(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
  });
}

function storageRow(id: string, name: string): InfrastructureStorageRow {
  return {
    id,
    name,
    serviceId: `service-${id}`,
    serviceName: `Service ${id}`,
    mountPath: `/data/${id}`,
    storageClass: "appdata",
    readOnly: false,
    sizeBytes: 1024,
    provenance: {
      sourceKey: `docker:${id}`,
      confidence: "High",
      lastSnapshotId: "snapshot-1",
      observedAt: "2026-08-20T10:00:00Z",
    },
  };
}

describe("StoragePage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    window.localStorage.clear();
  });

  it("preserves loaded rows when the next cursor fails and retries in place", async () => {
    let cursorAttempts = 0;
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input.includes("cursor=cursor-2")) {
          cursorAttempts += 1;
          return cursorAttempts === 1
            ? Promise.reject(new Error("tijdelijke storing"))
            : jsonResponse({ items: [storageRow("beta", "Volume beta")], nextCursor: null });
        }
        return jsonResponse({ items: [storageRow("alpha", "Volume alpha")], nextCursor: "cursor-2" });
      }),
    );
    const user = userEvent.setup();

    render(
      <MemoryRouter>
        <StoragePage />
      </MemoryRouter>,
    );
    await screen.findByText("Volume alpha");
    await user.click(screen.getByRole("button", { name: "Meer laden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("reeds geladen rijen blijven zichtbaar");
    expect(screen.getByText("Volume alpha")).toBeInTheDocument();
    expect(screen.queryByText("Opslagfacts konden niet worden geladen.")).not.toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));

    expect(await screen.findByText("Volume beta")).toBeInTheDocument();
    expect(screen.getByText("Volume alpha")).toBeInTheDocument();
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });
});
