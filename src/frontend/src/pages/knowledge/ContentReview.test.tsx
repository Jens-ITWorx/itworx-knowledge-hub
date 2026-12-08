import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../../api/client";
import type { PageDetail } from "../../api/knowledgeTypes";
import { ContentReview } from "./ContentReview";

const page: PageDetail = {
  id: "11111111-1111-1111-1111-111111111111", workspaceId: "w", parentPageId: null, title: "Naslag", slug: "naslag",
  markdown: "", renderedHtml: "", documentType: "Reference", documentStatus: "Active", currentRevisionNumber: 4,
  tags: [], breadcrumb: [], createdBy: null, updatedBy: null, createdAt: "2026-10-01T00:00:00Z",
  updatedAt: "2026-10-01T00:00:00Z", publishedAt: "2026-10-01T00:00:00Z", trashedAt: null, eTag: "etag-4", review: null,
};

const review = (revision: number, isCurrent: boolean) => ({
  reviewedBy: "u1", reviewedByName: "Jens", reviewedAt: "2026-10-20T10:00:00Z", reviewedRevisionNumber: revision, isCurrent,
});

describe("ContentReview", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("distinguishes never reviewed, current and outdated reviews in text", () => {
    const { rerender } = render(<ContentReview page={page} canReview={false} onReviewed={vi.fn()} onReload={vi.fn()} />);
    expect(screen.getByText("Nog niet inhoudelijk gecontroleerd.")).toBeInTheDocument();

    rerender(<ContentReview page={{ ...page, review: review(4, true) }} canReview={false} onReviewed={vi.fn()} onReload={vi.fn()} />);
    expect(screen.getByText(/Inhoudelijk gecontroleerd door Jens op .* \(revisie 4\)\./)).toBeInTheDocument();

    rerender(<ContentReview page={{ ...page, review: review(3, false) }} canReview={false} onReviewed={vi.fn()} onReload={vi.fn()} />);
    expect(screen.getByText(/Controle verouderd: revisie 3 .* De huidige versie is revisie 4\./)).toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("lets an editor confirm the version they read, bound by its ETag", async () => {
    const requests: { url: string; ifMatch: string | undefined }[] = [];
    vi.stubGlobal("fetch", vi.fn((url: string, init?: RequestInit) => {
      if (url === "/api/v1/auth/csrf") return Promise.resolve(Response.json({ token: "t", headerName: "X-CSRF" }));
      requests.push({ url, ifMatch: (init?.headers as Record<string, string>)["If-Match"] });
      return Promise.resolve(Response.json({ ...page, eTag: "etag-5", review: review(4, true) }));
    }));
    const onReviewed = vi.fn();
    render(<ContentReview page={{ ...page, review: review(3, false) }} canReview onReviewed={onReviewed} onReload={vi.fn()} />);

    await userEvent.setup().click(screen.getByRole("button", { name: "Revisie 4 als gecontroleerd markeren" }));

    expect(requests).toEqual([{ url: `/api/v1/pages/${page.id}/review`, ifMatch: '"etag-4"' }]);
    expect(onReviewed).toHaveBeenCalledWith(expect.objectContaining({ eTag: "etag-5" }));
  });

  it("explains a version conflict and offers to load the newer version", async () => {
    vi.stubGlobal("fetch", vi.fn((url: string) => url === "/api/v1/auth/csrf"
      ? Promise.resolve(Response.json({ token: "t", headerName: "X-CSRF" }))
      : Promise.resolve(Response.json({ title: "Versieconflict." }, { status: 412 }))));
    const onReload = vi.fn();
    const onReviewed = vi.fn();
    render(<ContentReview page={page} canReview onReviewed={onReviewed} onReload={onReload} />);
    const user = userEvent.setup();

    await user.click(screen.getByRole("button", { name: "Revisie 4 als gecontroleerd markeren" }));
    expect(await screen.findByRole("alert")).toHaveTextContent("Deze pagina is intussen gewijzigd.");
    await user.click(screen.getByRole("button", { name: "Nieuwe versie laden" }));

    expect(onReload).toHaveBeenCalledOnce();
    expect(onReviewed).not.toHaveBeenCalled();
  });

  it("offers no confirmation for an already current review", () => {
    render(<ContentReview page={{ ...page, review: review(4, true) }} canReview onReviewed={vi.fn()} onReload={vi.fn()} />);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});
