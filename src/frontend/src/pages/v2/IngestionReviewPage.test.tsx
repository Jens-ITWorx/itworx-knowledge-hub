import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter, Route, Routes } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import { isRetryEligible } from "../../api/intake";
import type { IngestionProposalDetail } from "../../api/intakeTypes";
import IngestionReviewPage from "./IngestionReviewPage";
import { canMutateProposal } from "./ingestionProposalMutations";

const detail: IngestionProposalDetail = {
  id: "proposal-1", correlationId: "corr-review-1", status: "ReadyForReview", revisionNumber: 4, sourceCount: 1,
  manifest: "# Onbetrouwbare <script>window.reviewPwned = true</script>", analysis: "Machineanalyse", reviewerComment: "Bestaande rationale",
  retryCount: 0, maxPublishRetries: 3, isRetryEligible: false, failedLifecycleStatus: null, failedProcessingStage: null, failureErrorType: null, failureMessage: null,
  sources: [{ id: "source-1", fileName: "bewijs.pdf", mimeType: "application/pdf", byteSize: 2048, digestSha256: "a".repeat(64), scanResult: "accepted", attachmentReferenceId: "attachment-1" }],
  revisions: [{ revisionNumber: 4, status: "ReadyForReview", operation: "analysis-completed", actorId: "reviewer-1", occurredAt: "2026-09-20T12:00:00Z" }],
  etag: "proposal-rev-4", citations: [{ label: "Bestaande pagina", pageId: "page-1", excerpt: "Geciteerde passage", confidence: 0.8 }],
  warnings: [{ code: "duplicate", message: "Mogelijk duplicaat", severity: "medium" }],
  duplicateCandidates: [{ pageId: "page-2", title: "Gelijksoortige pagina", kind: "duplicate" }], conflictCandidates: [{ pageId: "page-3", title: "Tegenstrijdige pagina", kind: "conflict" }],
  diff: { before: "Oude inhoud", after: "Nieuwe inhoud", summary: "Inhoud bijwerken" }, attachments: [{ id: "attachment-1", fileName: "bewijs.pdf", mimeType: "application/pdf", byteSize: 2048, digestSha256: "a".repeat(64), scanResult: "accepted", attachmentReferenceId: "attachment-1" }],
  expectedTargetETag: "page-rev-9", permissions: { canEdit: true, canDecide: true, canPublish: true },
  submitterId: "submitter-1", createdAt: "2026-09-19T12:00:00Z", destination: { pageId: "page-1", parentPageId: null, title: "Firewall-runbook" }, metadata: { documentType: "Runbook", documentStatus: "Active", projectId: "project-1", risk: "high" }, mutationKind: "UpdatePage",
};

function response(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), { status, headers: { "content-type": "application/json" } });
}

function requestUrl(path: RequestInfo | URL): string {
  const value = typeof path === "string" ? path : path instanceof URL ? path.href : path.url;
  return new URL(value, "http://localhost").pathname;
}

function requestMethod(path: RequestInfo | URL, init?: RequestInit): string | undefined {
  if (init?.method) return init.method;
  return typeof path === "string" || path instanceof URL ? undefined : path.method;
}

function renderReview() {
  return render(<MemoryRouter initialEntries={["/knowledge/intake/proposal-1"]}><Routes><Route path="/knowledge/intake/:proposalId" element={<IngestionReviewPage />} /></Routes></MemoryRouter>);
}

describe("IngestionReviewPage", () => {
  afterEach(() => { resetCsrfCache(); vi.unstubAllGlobals(); });

  it("only enables retry when the server marks a failed, permitted, non-terminal dossier eligible", () => {
    // Break caught: a client invents retry eligibility and can retry a published or rejected proposal.
    expect(isRetryEligible({ ...detail, status: "Failed", isRetryEligible: true })).toBe(true);
    expect(isRetryEligible({ ...detail, status: "Failed", isRetryEligible: false })).toBe(false);
    expect(isRetryEligible({ ...detail, status: "Published", isRetryEligible: true })).toBe(false);
    expect(isRetryEligible({ ...detail, status: "Rejected", isRetryEligible: true })).toBe(false);
    expect(isRetryEligible({ ...detail, status: "Failed", isRetryEligible: true, permissions: { ...detail.permissions, canEdit: false } })).toBe(false);
    expect(isRetryEligible({ ...detail, status: "Failed", isRetryEligible: true, etag: "" })).toBe(false);
  });

  it("keeps the dossier readable when a persisted source scan fails", async () => {
    // Break caught: a persisted negative scan result discards usable reviewer evidence together with the failed source.
    const partial = { ...detail, sources: [...detail.sources, { ...detail.sources[0], id: "source-scan-failed", fileName: "bron-met-scanfout.txt", scanResult: "failed" }] };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(partial),
    )));
    renderReview();

    expect(await screen.findByRole("heading", { name: "Voorstel beoordelen" })).toBeVisible();
    expect(screen.getByText("bewijs.pdf")).toBeVisible();
    expect(screen.getByText("bron-met-scanfout.txt")).toBeVisible();
    expect(screen.getByRole("status", { name: "Bronwaarschuwing" })).toHaveTextContent("Minstens één bron kon niet worden verwerkt.");
    expect(screen.getByText("Mogelijk duplicaat")).toBeVisible();
  });

  it("shows the real dossier evidence without treating proposal text as HTML", async () => {
    // Break caught: a reviewer cannot distinguish evidence from a created page, or untrusted proposal text becomes executable markup.
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(detail),
    )));
    const { container } = renderReview();

    expect(await screen.findByRole("heading", { name: "Voorstel beoordelen" })).toBeVisible();
    expect(screen.getByText("bewijs.pdf")).toBeVisible();
    expect(screen.getByText("Mogelijk duplicaat")).toBeVisible();
    expect(screen.getByText(/Tegenstrijdige pagina:/)).toBeVisible();
    expect(screen.getByText("Oude inhoud")).toBeVisible();
    expect(screen.getAllByText("Nieuwe inhoud").at(-1)).toBeVisible();
    expect(screen.getByText("Verwachte paginaversie: page-rev-9")).toBeVisible();
    expect(screen.getByText("Bestaande pagina")).toBeVisible();
    expect(screen.getByText("analysis-completed")).toBeVisible();
    expect(container.querySelector("script")).toBeNull();
  });

  it("shows proposed publication markdown when the current page snapshot is unavailable", async () => {
    // Break caught: an MCP proposal with stored Markdown is presented as though it had no proposed content.
    const update = { ...detail, diff: { before: null, after: "# MCP voorgestelde inhoud", summary: null } };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(update),
    )));
    renderReview();

    expect(await screen.findByText("# MCP voorgestelde inhoud")).toBeVisible();
    expect(screen.getByText("Huidige pagina-inhoud is niet beschikbaar.")).toBeVisible();
    expect(screen.queryByText("Geen inhoudsverschil beschikbaar.")).toBeNull();
  });

  it("renders hostile publication markdown as text instead of executable markup", async () => {
    // Break caught: publication text from an intake proposal could inject markup into the reviewer dossier.
    const hostileMarkdown = '<script>window.markdownPwned = true</script><img src=x onerror="window.markdownPwned = true">';
    const update = { ...detail, diff: { before: null, after: hostileMarkdown, summary: null } };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(update),
    )));
    const { container } = renderReview();

    expect(await screen.findByText(hostileMarkdown)).toBeVisible();
    expect(container.querySelector("script, img")).toBeNull();
    expect(window).not.toHaveProperty("markdownPwned");
  });

  it("confirms a successful rejection on every mobile review step", async () => {
    // Break caught: the server accepts a rejection but a reviewer at the sources step gets no visible confirmation.
    const rejected = {
      ...detail,
      status: "Rejected" as const,
      revisionNumber: 5,
      reviewerComment: "Onvoldoende onderbouwing.",
      etag: "proposal-rev-5",
      revisions: [...detail.revisions, { revisionNumber: 5, status: "Rejected" as const, operation: "rejected", actorId: "reviewer-1", occurredAt: "2026-09-20T12:05:00Z" }],
    };
    let rejectBody: string | undefined;
    const fetchMock = vi.fn((path: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(path);
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url.endsWith("/reject")) {
        rejectBody = typeof init?.body === "string" ? init.body : undefined;
        return Promise.resolve(response(rejected));
      }
      return Promise.resolve(response(detail));
    });
    vi.stubGlobal("fetch", fetchMock);
    renderReview();
    const user = userEvent.setup();

    await screen.findByRole("button", { name: "Volgende stap" });
    await user.click(screen.getByRole("button", { name: "Volgende stap" }));
    await user.click(screen.getByRole("button", { name: "Volgende stap" }));
    await user.type(screen.getByLabelText("Opmerking voor de beoordeling"), "Onvoldoende onderbouwing.");
    await user.click(screen.getByRole("button", { name: "Afwijzen" }));

    expect(await screen.findByText("Voorstel afgewezen.")).toBeVisible();
    expect(screen.getByText("Afgewezen")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Vorige stap" }));
    await user.click(screen.getByRole("button", { name: "Vorige stap" }));
    expect(screen.getByTestId("ingestion-progress")).toHaveTextContent("Stap 1 van 3: Bronnen");
    expect(screen.getByText("Voorstel afgewezen.")).toBeVisible();

    expect(JSON.parse(rejectBody ?? "null")).toEqual({ comment: "Onvoldoende onderbouwing." });
  });

  it("keeps a failed decision visible after returning to the sources step", async () => {
    // Break caught: a failed decision is rendered in the hidden evidence panel and looks like a no-op on mobile.
    const fetchMock = vi.fn((path: RequestInfo | URL) => {
      const url = requestUrl(path);
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url.endsWith("/reject")) return Promise.resolve(response({ status: 500, detail: "Server failure" }, 500));
      return Promise.resolve(response(detail));
    });
    vi.stubGlobal("fetch", fetchMock);
    renderReview();
    const user = userEvent.setup();

    await screen.findByRole("button", { name: "Volgende stap" });
    await user.click(screen.getByRole("button", { name: "Volgende stap" }));
    await user.click(screen.getByRole("button", { name: "Volgende stap" }));
    await user.type(screen.getByLabelText("Opmerking voor de beoordeling"), "Onvoldoende onderbouwing.");
    await user.click(screen.getByRole("button", { name: "Afwijzen" }));
    expect(await screen.findByText("Intake tijdelijk niet beschikbaar")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Vorige stap" }));
    await user.click(screen.getByRole("button", { name: "Vorige stap" }));

    expect(screen.getByRole("alert")).toHaveTextContent("Intake tijdelijk niet beschikbaar");
    expect(screen.getByRole("button", { name: "Opnieuw proberen" })).toBeVisible();
  });

  it("only permits guarded actions for the matching state, permission, and current ETag", () => {
    // Break caught: an unauthorized, stale, terminal, or failed-source proposal exposes a destructive control.
    expect(canMutateProposal(detail, "approve")).toBe(true);
    expect(canMutateProposal(detail, "edit")).toBe(true);
    expect(canMutateProposal({ ...detail, status: "Approved" }, "edit")).toBe(true);
    expect(canMutateProposal({ ...detail, etag: "" }, "approve")).toBe(false);
    expect(canMutateProposal({ ...detail, status: "Approved", etag: " " }, "edit")).toBe(false);
    expect(canMutateProposal({ ...detail, permissions: { ...detail.permissions, canDecide: false } }, "approve")).toBe(false);
    expect(canMutateProposal({ ...detail, status: "Approved", permissions: { ...detail.permissions, canEdit: false } }, "edit")).toBe(false);
    expect(canMutateProposal({ ...detail, status: "Published" }, "approve")).toBe(false);
    expect(canMutateProposal({ ...detail, status: "Rejected" }, "edit")).toBe(false);
    expect(canMutateProposal({ ...detail, status: "Approved" }, "publish")).toBe(true);
    expect(canMutateProposal({ ...detail, status: "Failed", isRetryEligible: true }, "retry")).toBe(true);
  });

  it("confirms publication and does not replay a 412 mutation while refreshing the dossier", async () => {
    // Break caught: a stale publish can be replayed after the server rejected its ETag, creating an unintended duplicate write.
    const current = { ...detail, status: "Approved" as const };
    const fetchMock = vi.fn((path: RequestInfo | URL) => {
      const url = requestUrl(path);
      if (url === "/api/v1/ingestion-proposals/proposal-1") return Promise.resolve(response(current));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      if (url.endsWith("/publish")) return Promise.resolve(response({ type: "https://itworx.local/problems/ingestion-concurrency-conflict", title: "Versieconflict", detail: "Het voorstel werd gewijzigd.", status: 412, correlationId: "corr-412" }, 412));
      return Promise.resolve(response({ ...current, revisionNumber: 5, etag: "proposal-rev-5" }));
    });
    vi.stubGlobal("fetch", fetchMock);
    renderReview();
    const user = userEvent.setup();

    await screen.findByRole("button", { name: "Publiceren" });
    await user.click(screen.getByRole("button", { name: "Publiceren" }));
    expect(screen.getByRole("dialog", { name: "Publicatie bevestigen" })).toHaveTextContent("Firewall-runbook");
    await user.click(screen.getByRole("button", { name: "Definitief publiceren" }));

    await screen.findByRole("alert");
    expect(screen.getByText("Voorstel is gewijzigd")).toBeVisible();
    expect(screen.getByText("Referentie: corr-412")).toBeVisible();
    await waitFor(() => expect(fetchMock).toHaveBeenCalledTimes(5));
    expect(fetchMock.mock.calls.filter(([path]) => requestUrl(path).endsWith("/publish"))).toHaveLength(1);
    expect(screen.getByRole("button", { name: "Voorstel vernieuwen" })).toBeVisible();
  });

  it("blocks all unsafe actions when a scan fails or the server omitted the current ETag", async () => {
    const unsafe = { ...detail, etag: "", sources: [{ ...detail.sources[0], scanResult: "malware-detected" }] };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(unsafe),
    )));
    renderReview();

    await screen.findByRole("heading", { name: "Voorstel beoordelen" });
    expect(screen.getByText("Bron vereist voor publicatie: minstens één bron heeft geen veilig scanresultaat.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Publiceren" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Goedkeuren" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Wijzigingen opslaan" })).toBeDisabled();
  });

  it("keeps a local reviewer draft until it is saved with the current ETag", async () => {
    const updated = { ...detail, manifest: "Aangepast voorstel", reviewerComment: "Aangepaste onderbouwing", etag: "proposal-rev-5" };
    const fetchMock = vi.fn((path: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(path);
      if (requestMethod(path, init) === "PATCH") return Promise.resolve(response(updated));
      if (url === "/api/v1/ingestion-proposals/proposal-1") return Promise.resolve(response({ ...detail, status: "Received" }));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      return Promise.reject(new Error(`Unexpected request: ${url}`));
    });
    vi.stubGlobal("fetch", fetchMock);
    renderReview();
    const user = userEvent.setup();

    const manifest = await screen.findByRole("textbox", { name: "Voorstel (beoordelaar)" });
    await user.clear(manifest);
    await user.type(manifest, "Aangepast voorstel");
    expect(screen.getByText("Niet-opgeslagen beoordelaarswijzigingen.")).toBeVisible();
    await user.click(screen.getByRole("button", { name: "Wijzigingen opslaan" }));

    await waitFor(() => expect(screen.queryByText("Niet-opgeslagen beoordelaarswijzigingen.")).toBeNull());
    const calls = fetchMock.mock.calls;
    const patch = calls.find(([, init]) => init?.method === "PATCH");
    const headers = new Headers(patch?.[1]?.headers);
    expect(headers.get("If-Match")).toBe('"proposal-rev-4"');
  });

  it("returns an edited approved proposal to review without publishing it", async () => {
    // Break caught: editing an approved proposal either remains publishable or is rejected instead of requiring a new review.
    const approved = { ...detail, status: "Approved" as const };
    const returnedToReview = { ...approved, status: "ReadyForReview" as const, manifest: "Gecorrigeerd voorstel", etag: "proposal-rev-5" };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL, init?: RequestInit) => {
      const url = requestUrl(path);
      if (requestMethod(path, init) === "PATCH") return Promise.resolve(response(returnedToReview));
      if (url === "/api/v1/ingestion-proposals/proposal-1") return Promise.resolve(response(approved));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      return Promise.reject(new Error(`Unexpected request: ${url}`));
    }));
    renderReview();
    const user = userEvent.setup();

    const manifest = await screen.findByRole("textbox", { name: "Voorstel (beoordelaar)" });
    await user.clear(manifest);
    await user.type(manifest, "Gecorrigeerd voorstel");
    const save = screen.getByRole("button", { name: "Wijzigingen opslaan" });
    await waitFor(() => expect(save).toBeEnabled());
    await user.click(save);

    await waitFor(() => expect(screen.getByRole("button", { name: "Goedkeuren" })).toBeEnabled());
    expect(screen.getByRole("button", { name: "Publiceren" })).toBeDisabled();
  });

  it("announces only the server-confirmed publication identifiers", async () => {
    const approved = { ...detail, status: "Approved" as const };
    const published = { ...approved, status: "Published" as const, publishedPageId: "page-confirmed", publishedPageRevisionNumber: 12, correlationId: "corr-published" };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => {
      const url = requestUrl(path);
      if (url === "/api/v1/ingestion-proposals/proposal-1") return Promise.resolve(response(approved));
      if (url === "/api/v1/pages/preview") return Promise.resolve(response({ renderedHtml: "<p>Machineanalyse</p>" }));
      if (url === "/api/v1/auth/csrf") return Promise.resolve(response({ token: "csrf", headerName: "X-CSRF" }));
      return Promise.resolve(response(published));
    }));
    renderReview();
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Publiceren" }));
    expect(screen.getByRole("button", { name: "Definitief publiceren" })).toHaveFocus();
    await user.click(screen.getByRole("button", { name: "Definitief publiceren" }));

    expect(await screen.findByRole("status", { name: "Publicatie voltooid" })).toHaveTextContent("page-confirmed");
    expect(screen.getByRole("status", { name: "Publicatie voltooid" })).toHaveTextContent("Paginarevisie: 12");
    expect(screen.getByRole("status", { name: "Publicatie voltooid" })).toHaveTextContent("corr-published");
  });

  it("presents one deterministic, keyboard-operated mobile review step at a time", async () => {
    // Break caught: a mobile reviewer can no longer move through source, evidence and decision panels without a mouse.
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(detail),
    )));
    renderReview();
    const user = userEvent.setup();

    await screen.findByRole("heading", { name: "Voorstel beoordelen" });
    expect(screen.getByTestId("ingestion-progress")).toHaveTextContent("Stap 1 van 3: Bronnen");
    expect(screen.getByRole("region", { name: "Bronnen" })).toHaveAttribute("data-mobile-active", "true");
    expect(screen.getByRole("region", { name: "Analyse en onderbouwing" })).toHaveAttribute("data-mobile-active", "false");

    screen.getByRole("button", { name: "Volgende stap" }).focus();
    await user.keyboard("{Enter}");
    expect(screen.getByTestId("ingestion-progress")).toHaveTextContent("Stap 2 van 3: Onderbouwing");
    expect(screen.getByRole("region", { name: "Analyse en onderbouwing" })).toHaveFocus();
    expect(screen.getByText("Mogelijk duplicaat")).toBeVisible();
    expect(screen.getByRole("heading", { name: "Voorgestelde inhoud" })).toBeVisible();

    await user.click(screen.getByRole("button", { name: "Volgende stap" }));
    expect(screen.getByTestId("ingestion-progress")).toHaveTextContent("Stap 3 van 3: Beslissing");
    expect(document.querySelector<HTMLElement>('[data-mobile-step="decision"]')).toHaveFocus();
    expect(screen.getByRole("button", { name: "Goedkeuren" })).toBeVisible();
  });

  it("restores focus to the publish trigger after Escape closes the confirmation dialog", async () => {
    // Break caught: closing the modal strands keyboard focus on removed dialog content instead of the action that opened it.
    const approved = { ...detail, status: "Approved" as const };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(approved),
    )));
    renderReview();
    const user = userEvent.setup();

    const publish = await screen.findByRole("button", { name: "Publiceren" });
    await user.click(publish);
    expect(screen.getByRole("dialog", { name: "Publicatie bevestigen" })).toBeVisible();
    await user.keyboard("{Escape}");
    expect(screen.queryByRole("dialog", { name: "Publicatie bevestigen" })).toBeNull();
    expect(publish).toHaveFocus();
  });

  it("contains Tab and Shift+Tab focus inside the publish confirmation", async () => {
    // Break caught: aria-modal alone lets a keyboard user tab into obscured review controls behind the dialog.
    const approved = { ...detail, status: "Approved" as const };
    vi.stubGlobal("fetch", vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(approved),
    )));
    renderReview();
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Publiceren" }));
    const cancel = screen.getByRole("button", { name: "Annuleren" });
    const confirm = screen.getByRole("button", { name: "Definitief publiceren" });
    expect(confirm).toHaveFocus();
    await user.keyboard("{Tab}");
    expect(cancel).toHaveFocus();
    await user.keyboard("{Shift>}{Tab}{/Shift}");
    expect(confirm).toHaveFocus();
  });

  it("blocks a blank reviewer manifest locally with an accessible error", async () => {
    // Break caught: an empty required manifest sends an avoidable PATCH and leaves assistive technology without a field error.
    const fetchMock = vi.fn((path: RequestInfo | URL) => Promise.resolve(
      requestUrl(path) === "/api/v1/pages/preview" ? response({ renderedHtml: "<p>Machineanalyse</p>" }) : response(detail),
    ));
    vi.stubGlobal("fetch", fetchMock);
    renderReview();
    const user = userEvent.setup();

    const manifest = await screen.findByRole("textbox", { name: "Voorstel (beoordelaar)" });
    await user.clear(manifest);
    await user.click(screen.getByRole("button", { name: "Wijzigingen opslaan" }));
    expect(screen.getByText("Een voorstel mag niet leeg zijn.")).toBeVisible();
    expect(manifest).toHaveAttribute("aria-invalid", "true");
    expect(manifest).toHaveAttribute("aria-describedby", "proposal-manifest-error");
    expect(manifest).toHaveFocus();
    expect(fetchMock.mock.calls.filter(([path], index) => index > 0 && requestMethod(path) === "PATCH")).toHaveLength(0);
  });
});
