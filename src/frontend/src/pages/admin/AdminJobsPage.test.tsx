import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { QueryProvider } from "../../query/QueryProvider";
import { requestBodyObject, requestUrl } from "../../test-utils/request";
import { MemoryRouter, Route, Routes } from "react-router";
import AdminJobsPage from "./AdminJobsPage";
import { CourseTaggingJobForm } from "./CourseTaggingJobForm";

describe("admin background jobs", () => {
  afterEach(() => { resetCsrfCache(); vi.unstubAllGlobals(); });

  it("submits course tagging as one idempotent server job and navigates to its status", async () => {
    const created = job({ id: "job-course-1", type: "course-tagging" });
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(input);
      if (url === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF-Token", token: "csrf" });
      if (url === "/api/v1/jobs/course-tagging" && init?.method === "POST") {
        expect(requestBodyObject(init)).toEqual({ rootPageId: "b0c201a1-f077-49aa-a7ef-19a5d052193c", tag: "netwerk" });
        expect(new Headers(init.headers).get("Idempotency-Key")).toBeTruthy();
        return jsonResponse(created, 202);
      }
      if (url === "/api/v1/jobs?limit=50") return jsonResponse({ items: [created] });
      if (url === "/api/v1/jobs/job-course-1") return jsonResponse(created);
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<QueryProvider><MemoryRouter initialEntries={["/admin/knowledge"]}><Routes>
      <Route path="/admin/knowledge" element={<CourseTaggingJobForm />} />
      <Route path="/admin/jobs" element={<AdminJobsPage />} />
    </Routes></MemoryRouter></QueryProvider>);

    await user.type(screen.getByLabelText("ID van de hoofdpagina"), "b0c201a1-f077-49aa-a7ef-19a5d052193c");
    await user.type(screen.getByLabelText("Cursustag"), " Netwerk ");
    await user.click(screen.getByRole("checkbox", { name: /volledige paginastructuur/ }));
    await user.click(screen.getByRole("button", { name: "Cursustagtaak inplannen" }));

    expect(await screen.findByRole("heading", { name: "Cursustag · In wachtrij" })).toBeInTheDocument();
    expect(screen.getByText("0 / 4")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/jobs/course-tagging", expect.objectContaining({ method: "POST" }));
  });

  it("loads a server job and sends a cancel request without claiming completion", async () => {
    const queued = job({ id: "job-queued" });
    const cancelRequested = job({ id: "job-queued", cancelRequested: true });
    const fetchMock = vi.fn((input: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(input);
      if (url === "/api/v1/jobs?limit=50") return jsonResponse({ items: [queued] });
      if (url === "/api/v1/jobs/job-queued") return jsonResponse(queued);
      if (url === "/api/v1/auth/csrf") return jsonResponse({ headerName: "X-CSRF-Token", token: "csrf" });
      if (url === "/api/v1/jobs/job-queued/cancel" && init?.method === "POST") return jsonResponse(cancelRequested);
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<QueryProvider><MemoryRouter initialEntries={["/admin/jobs?jobId=job-queued"]}><AdminJobsPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByRole("heading", { name: "Back-up · In wachtrij" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Taak annuleren" }));
    expect(await screen.findByText("Annulering aangevraagd; de taak stopt zodra dit veilig kan.")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/jobs/job-queued/cancel", expect.objectContaining({ method: "POST" }));
    expect(screen.getByRole("heading", { name: "Back-up · In wachtrij" })).toBeInTheDocument();
  });

  it("applies valid SSE progress and terminal snapshots to the visible job", async () => {
    const queued = job({ id: "job-stream" });
    const running = { ...queued, status: "running" as const, progress: 50, processed: 2, succeeded: 2, startedAt: "2026-10-02T10:01:00Z" };
    const succeeded = { ...running, status: "succeeded" as const, progress: 100, processed: 4, succeeded: 4, completedAt: "2026-10-02T10:02:00Z" };
    const eventSources = createEventSourceStub();
    vi.stubGlobal("EventSource", eventSources.MockEventSource);
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/jobs?limit=50") return jsonResponse({ items: [queued] });
      if (url === "/api/v1/jobs/job-stream") return jsonResponse(queued);
      throw new Error(`Unexpected request: ${url}`);
    }));

    render(<QueryProvider><MemoryRouter initialEntries={["/admin/jobs?jobId=job-stream"]}><AdminJobsPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByRole("heading", { name: "Back-up · In wachtrij" })).toBeInTheDocument();
    await waitFor(() => expect(eventSources.instances).toHaveLength(1));
    const source = eventSources.instances[0]!;
    expect(source.url).toBe("/api/v1/jobs/job-stream/events");
    source.open();
    expect(await screen.findByText("Realtime taakupdates ontvangen.")).toBeInTheDocument();

    source.dispatch("progress", running);
    expect(await screen.findByRole("heading", { name: "Back-up · Bezig" })).toBeInTheDocument();
    expect(screen.getAllByText("50%").length).toBeGreaterThan(0);
    expect(eventSources.instances).toHaveLength(1);

    source.dispatch("terminal", succeeded);
    expect(await screen.findByRole("heading", { name: "Back-up · Geslaagd" })).toBeInTheDocument();
    await waitFor(() => expect(source.close).toHaveBeenCalled());
  });

  it("falls back after an SSE error and continues polling the persisted job", async () => {
    const queued = job({ id: "job-fallback" });
    const running = { ...queued, status: "running" as const, progress: 25, processed: 1, succeeded: 1, startedAt: "2026-10-02T10:01:00Z" };
    const eventSources = createEventSourceStub();
    let detailReads = 0;
    vi.stubGlobal("EventSource", eventSources.MockEventSource);
    vi.stubGlobal("fetch", vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/jobs?limit=50") return jsonResponse({ items: [queued] });
      if (url === "/api/v1/jobs/job-fallback") {
        detailReads += 1;
        return jsonResponse(detailReads > 1 ? running : queued);
      }
      throw new Error(`Unexpected request: ${url}`);
    }));

    render(<QueryProvider><MemoryRouter initialEntries={["/admin/jobs?jobId=job-fallback"]}><AdminJobsPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByRole("heading", { name: "Back-up · In wachtrij" })).toBeInTheDocument();
    await waitFor(() => expect(eventSources.instances.length).toBeGreaterThan(0));
    eventSources.instances[0]!.fail();
    expect(await screen.findByText("Realtime taakupdates niet beschikbaar; status wordt periodiek opgehaald.")).toBeInTheDocument();

    await waitFor(() => expect(detailReads).toBeGreaterThan(1), { timeout: 5_000, interval: 100 });
    expect(await screen.findByRole("heading", { name: "Back-up · Bezig" })).toBeInTheDocument();
    expect(screen.getAllByText("25%").length).toBeGreaterThan(0);
  }, 10_000);
});

function job(overrides: Partial<{
  id: string; type: "course-tagging" | "backup"; status: "queued" | "running" | "succeeded" | "partially_succeeded" | "failed" | "cancelled"; cancelRequested: boolean;
}> = {}) {
  const type = overrides.type ?? "backup";
  return { id: overrides.id ?? "job-1", type, status: overrides.status ?? "queued", actorId: "user-1", createdAt: "2026-10-02T10:00:00Z", startedAt: null, completedAt: null, progress: 0, total: 4, processed: 0, succeeded: 0, skipped: 0, failed: 0, errors: [], result: null, correlationId: null, cancelRequested: overrides.cancelRequested ?? false };
}
function jsonResponse(body: unknown, status = 200) { return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } }); }

function createEventSourceStub() {
  class MockEventSource {
    readonly url: string;
    readonly listeners = new Map<string, Array<(event: Event) => void>>();
    onopen: ((event: Event) => void) | null = null;
    onerror: ((event: Event) => void) | null = null;
    readonly close = vi.fn();

    constructor(url: string) {
      this.url = url;
      instances.push(this);
    }

    addEventListener(type: string, listener: (event: Event) => void) {
      this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
    }

    open() { this.onopen?.(new Event("open")); }
    fail() { this.onerror?.(new Event("error")); }
    dispatch(type: string, data: unknown) {
      const event = new MessageEvent(type, { data: JSON.stringify(data) });
      for (const listener of this.listeners.get(type) ?? []) listener(event);
    }
  }

  const instances: MockEventSource[] = [];
  return { MockEventSource, instances };
}
