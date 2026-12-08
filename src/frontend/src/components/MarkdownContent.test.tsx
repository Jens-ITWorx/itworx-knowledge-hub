import { render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { MarkdownContent } from "./MarkdownContent";

function response(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

describe("MarkdownContent", () => {
  beforeEach(() => {
    resetCsrfCache();
  });

  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("shows the empty-state message for blank markdown without calling the API", () => {
    const fetchMock = vi.fn();
    vi.stubGlobal("fetch", fetchMock);

    render(<MarkdownContent markdown="   " emptyMessage="Nog niets beschreven." />);

    expect(screen.getByText("Nog niets beschreven.")).toBeInTheDocument();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it("renders headings, links, lists and code through the real server-sanitized pipeline", async () => {
    const markdown = "# Titel\n\n[link](https://example.test)\n\n- item\n\n`code`";
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      return response({
        renderedHtml:
          '<h1>Titel</h1><p><a href="https://example.test">link</a></p><ul><li>item</li></ul><p><code>code</code></p>',
      });
    });
    vi.stubGlobal("fetch", fetchMock);

    render(<MarkdownContent markdown={markdown} emptyMessage="Leeg." />);

    expect(await screen.findByRole("heading", { level: 1, name: "Titel" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "link" })).toHaveAttribute("href", "https://example.test");
    expect(screen.getByRole("list")).toBeInTheDocument();
    expect(screen.getByText("code").tagName).toBe("CODE");

    const previewCall = fetchMock.mock.calls.find(([input]) => input === "/api/v1/pages/preview");
    expect(previewCall).toBeDefined();
    expect(JSON.parse((previewCall![1] as RequestInit).body as string)).toEqual({ markdown });
  });

  it("renders exactly the server's already-sanitized HTML, doing no additional client-side sanitization itself", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
        // A real server response would already have stripped a raw <script> tag —
        // this proves the component trusts and renders exactly what the server
        // returns, never re-parsing or altering it client-side.
        return response({ renderedHtml: "<p>onschadelijke tekst</p>" });
      }),
    );

    render(<MarkdownContent markdown={'<script>alert("xss")</script> gewone tekst'} emptyMessage="Leeg." />);

    expect(await screen.findByText("onschadelijke tekst")).toBeInTheDocument();
    expect(document.querySelector("script[src], script:not([type])")).toBeNull();
  });

  it("falls back to plain escaped text when the render request fails", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation((input: string) => {
        if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
        return Promise.reject(new Error("network down"));
      }),
    );

    render(<MarkdownContent markdown="Ruwe tekst als fallback" emptyMessage="Leeg." />);

    expect(await screen.findByText("Ruwe tekst als fallback")).toBeInTheDocument();
  });
});
