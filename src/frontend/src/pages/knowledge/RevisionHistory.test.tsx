import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { RevisionHistory } from "./RevisionHistory";
import { resetCsrfCache } from "../../api/client";

const pageId = "11111111-1111-1111-1111-111111111111";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

describe("RevisionHistory", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("lists revisions, previews one, and restores it against the current ETag", async () => {
    const fetchMock = vi
      .fn()
      .mockImplementation((input: string, init?: RequestInit) => {
        if (input.includes("/revisions/1/restore")) {
          expect(
            (init?.headers as Record<string, string> | undefined)?.["If-Match"],
          ).toBe('"current-etag"');
          return jsonResponse({ id: pageId, title: "Oude titel" });
        }
        if (input.includes("/auth/csrf")) {
          return jsonResponse({
            token: "test-token",
            headerName: "X-CSRF-Token",
          });
        }
        if (input.endsWith("/revisions/1")) {
          return jsonResponse({
            revisionNumber: 1,
            title: "Oude titel",
            markdown: "Oude inhoud",
            renderedHtml: "<p>Oude inhoud</p>",
            documentType: "WikiPage",
            documentStatus: "Active",
            authoredBy: null,
            changeSummary: null,
            createdAt: "2026-01-01T00:00:00Z",
          });
        }
        if (input.endsWith("/revisions")) {
          return jsonResponse([
            {
              revisionNumber: 2,
              title: "Nieuwe titel",
              documentType: "WikiPage",
              documentStatus: "Active",
              authoredBy: null,
              changeSummary: "Bijgewerkt",
              createdAt: "2026-01-02T00:00:00Z",
            },
            {
              revisionNumber: 1,
              title: "Oude titel",
              documentType: "WikiPage",
              documentStatus: "Active",
              authoredBy: null,
              changeSummary: null,
              createdAt: "2026-01-01T00:00:00Z",
            },
          ]);
        }
        throw new Error(`Unexpected fetch: ${input}`);
      });
    vi.stubGlobal("fetch", fetchMock);

    const onRestored = vi.fn();
    const user = userEvent.setup();

    render(
      <RevisionHistory
        pageId={pageId}
        currentETag="current-etag"
        currentMarkdown="Nieuwe inhoud"
        onRestored={onRestored}
      />,
    );

    await user.click(screen.getByText("Revisiegeschiedenis"));

    expect(
      await screen.findByRole("button", { name: "Revisie 2: Nieuwe titel" }),
    ).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Revisie 1: Oude titel" }),
    ).toBeInTheDocument();

    await user.click(
      screen.getByRole("button", { name: "Revisie 1: Oude titel" }),
    );

    expect(
      await screen.findByRole("heading", { name: "Revisie 1: Oude titel" }),
    ).toBeInTheDocument();
    expect(
      screen.getByLabelText("Verschil tussen revisie 1 en de huidige versie"),
    ).toHaveTextContent("−Oude inhoud");
    expect(
      screen.getByLabelText("Verschil tussen revisie 1 en de huidige versie"),
    ).toHaveTextContent("+Nieuwe inhoud");

    await user.click(
      screen.getByRole("button", { name: "Deze revisie herstellen" }),
    );

    expect(onRestored).toHaveBeenCalledWith(
      expect.objectContaining({ title: "Oude titel" }),
    );
  });
});
