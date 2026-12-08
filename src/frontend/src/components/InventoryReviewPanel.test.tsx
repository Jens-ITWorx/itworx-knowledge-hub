import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { InventoryReviewPanel } from "./InventoryReviewPanel";

describe("InventoryReviewPanel", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("shows secret-free changed fields with snapshot provenance", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        const body = input.includes("/services?")
          ? { items: [], nextCursor: null }
          : [{ id: "change-1", snapshotId: "snapshot-12345678", targetKind: "Service", targetId: "service-1", sourceKey: "docker:knowledge-hub", changeKind: "Updated", changedFields: ["runtimeStatus", "imageReference"], recordedAt: "2026-08-02T00:00:00Z" }];
        return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body) });
      }),
    );

    render(<InventoryReviewPanel />);

    expect(await screen.findByText("docker:knowledge-hub")).toBeInTheDocument();
    expect(screen.getByText("runtimeStatus, imageReference")).toBeInTheDocument();
    expect(screen.getByText("Service · snapshot snapshot")).toBeInTheDocument();
  });

  it("lets an administrator accept a proposed service", async () => {
    let accepted = false;
    const proposedService = {
      id: "service-1",
      sourceKey: "docker:new-service",
      name: "Nieuwe service",
      detectedName: "new-service",
      runtimeKind: "container",
      imageReference: "example/new-service:1",
      presence: "Proposed",
    };
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") {
        return Promise.resolve({
          ok: true,
          status: 200,
          json: () => Promise.resolve({ token: "csrf", headerName: "X-CSRF-TOKEN" }),
        });
      }
      if (input.endsWith("/review") && init?.method === "POST") {
        accepted = true;
        return Promise.resolve({
          ok: true,
          status: 200,
          text: () => Promise.resolve('{"serviceId":"service-1","presence":"Present"}'),
        });
      }
      const body = input.includes("/services?")
        ? { items: accepted ? [] : [proposedService], nextCursor: null }
        : [];
      return Promise.resolve({
        ok: true,
        status: 200,
        headers: new Headers({ "content-type": "application/json" }),
        json: () => Promise.resolve(body),
      });
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<InventoryReviewPanel />);

    expect(await screen.findByText("Nieuwe service")).toBeInTheDocument();
    await userEvent.click(screen.getByRole("button", { name: "Bevestigen" }));
    expect(await screen.findByText("Geen openstaande wijzigingen")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/infrastructure/services/service-1/review",
      expect.objectContaining({ method: "POST" }),
    );
  });
});
