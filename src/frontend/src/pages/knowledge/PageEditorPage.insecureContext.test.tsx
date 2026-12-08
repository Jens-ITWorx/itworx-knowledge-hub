import { render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PageEditorPage } from "./PageEditorPage";
import { resetCsrfCache } from "../../api/client";
import { ToastProvider } from "../../notifications/ToastProvider";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

function notFoundResponse() {
  return Promise.resolve({
    ok: false,
    status: 404,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve({ title: "Niet gevonden" }),
    text: () => Promise.resolve(JSON.stringify({ title: "Niet gevonden" }))
  });
}

/**
 * Regression guard for the deployment reality, not a hypothetical: the Knowledge Hub is
 * reached over plain HTTP on a LAN address, which is not a secure context, so
 * `crypto.randomUUID` does not exist in the browser that actually runs this editor.
 * jsdom hands tests a secure-context crypto by default, which is exactly why the
 * original crash was invisible to the suite until production.
 */
describe("PageEditorPage outside a secure context", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("mounts without crypto.randomUUID", async () => {
    const getRandomValues = globalThis.crypto.getRandomValues.bind(globalThis.crypto);
    vi.stubGlobal("crypto", { getRandomValues });
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input.includes("/api/v1/auth/csrf")) return jsonResponse({ token: "t", headerName: "X-CSRF-Token" });
      if (input.includes("/api/v1/pages/preview")) return jsonResponse({ renderedHtml: "<p>ok</p>" });
      throw new Error(`Unexpected fetch: ${input}`);
    }));

    render(
      <ToastProvider>
        <PageEditorPage mode="create" parentPageId={null} onSaved={vi.fn()} onCancel={vi.fn()} />
      </ToastProvider>
    );

    expect(await screen.findByRole("heading", { name: "Nieuwe pagina" })).toBeInTheDocument();
    expect(screen.getByLabelText("Paginatitel")).toBeInTheDocument();
  });
});
