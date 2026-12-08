import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError, resetCsrfCache } from "./client";
import { getIngestionProposal, getIngestionProposals, publishProposal, uploadProposalSource } from "./intake";

describe("intake API client", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("encodes bounded server-side queue filters and cursor pagination and propagates the abort signal", async () => {
    const controller = new AbortController();
    const fetchMock = vi.fn().mockResolvedValue(jsonResponse({ items: [], page: 2, pageSize: 50, total: 0, correlationId: "corr" }));
    vi.stubGlobal("fetch", fetchMock);

    await getIngestionProposals({ status: "ReadyForReview", projectId: "project-1", submitterId: "user-1", minAgeDays: 3, risk: "high", documentType: "runbook", pageSize: 500 }, controller.signal, "cursor-2");

    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/ingestion-proposals?status=ReadyForReview&projectId=project-1&submitterId=user-1&minAgeDays=3&risk=high&documentType=runbook&limit=100&cursor=cursor-2",
      { credentials: "same-origin", signal: controller.signal },
    );
  });

  it("sends proposal ETags and idempotency keys on publication", async () => {
    let publishedPath: RequestInfo | URL | undefined;
    let publishedInit: RequestInit | undefined;
    let calls = 0;
    const fetchMock = vi.fn((path: RequestInfo | URL, init?: RequestInit): Promise<Response> => {
      calls += 1;
      if (calls === 2) {
        publishedPath = path;
        publishedInit = init;
      }
      return Promise.resolve(calls === 1
        ? jsonResponse({ token: "csrf", headerName: "X-CSRF" })
        : jsonResponse(detail()));
    });
    vi.stubGlobal("fetch", fetchMock);

    await publishProposal("p-1", { decision: "approve" }, "rev-2", "idem-1");

    expect(publishedPath).toBe("/api/v1/ingestion-proposals/p-1/publish");
    const headers = new Headers(publishedInit?.headers);
    expect(headers.get("If-Match")).toBe("\"rev-2\"");
    expect(headers.get("Idempotency-Key")).toBe("idem-1");
    expect(headers.get("X-CSRF")).toBe("csrf");
  });

  it("uploads a source as multipart with CSRF, ETag and idempotency headers", async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(jsonResponse({ token: "csrf", headerName: "X-CSRF" })).mockResolvedValueOnce(jsonResponse(detail()));
    vi.stubGlobal("fetch", fetchMock);
    const file = new File(["source"], "source.txt", { type: "text/plain" });

    await uploadProposalSource("p-1", file, "rev-2", "upload-1");

    const [path, init] = fetchMock.mock.calls[1] as unknown as [string, RequestInit];
    expect(path).toBe("/api/v1/ingestion-proposals/p-1/sources");
    const headers = new Headers(init.headers);
    expect(headers.get("X-CSRF")).toBe("csrf");
    expect(headers.get("If-Match")).toBe('"rev-2"');
    expect(headers.get("Idempotency-Key")).toBe("upload-1");
    expect(headers.has("Content-Type")).toBe(false);
    expect(init.body).toBeInstanceOf(FormData);
    expect((init.body as FormData).get("file")).toStrictEqual(file);
  });

  it("maps RFC 7807 conflicts without losing the server correlation identifier", async () => {
    vi.stubGlobal("fetch", vi.fn().mockResolvedValue(problemResponse(412, { type: "https://itworx.local/problems/ingestion-concurrency-conflict", title: "Versieconflict.", status: 412, correlationId: "corr-412" })));

    const caught: unknown = await getIngestionProposal("p-1").catch((error: unknown): unknown => error);

    expect(caught).toBeInstanceOf(ApiError);
    expect((caught as ApiError).status).toBe(412);
    expect((caught as ApiError).problem.correlationId).toBe("corr-412");
  });

  it("propagates an AbortError instead of presenting cancellation as an offline failure", async () => {
    const cancellation = new DOMException("Request was cancelled.", "AbortError");
    vi.stubGlobal("fetch", vi.fn().mockRejectedValue(cancellation));

    const caught: unknown = await getIngestionProposal("p-1").catch((error: unknown): unknown => error);

    expect(caught).toBe(cancellation);
    expect(caught).not.toBeInstanceOf(ApiError);
  });
});

function detail() {
  return { id: "p-1", correlationId: "corr", status: "Approved", revisionNumber: 2, manifest: "Manifest", retryCount: 0, maxPublishRetries: 3, isRetryEligible: false, sources: [], revisions: [], etag: "rev-2" };
}

function jsonResponse(body: unknown): Response {
  return new Response(JSON.stringify(body), { status: 200, headers: { "content-type": "application/json" } });
}

function problemResponse(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/problem+json" } });
}
