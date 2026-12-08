import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { PageEditorPage, type PageEditorPageProps } from "./PageEditorPage";
import type { PageDetail } from "../../api/knowledgeTypes";
import { resetCsrfCache } from "../../api/client";
import { ToastProvider } from "../../notifications/ToastProvider";

const pageId = "11111111-1111-1111-1111-111111111111";
const sessionId = "33333333-3333-3333-3333-333333333333";

/**
 * jsdom always reports `matches: false`, so the outline's narrow-viewport branch would
 * never be exercised. This makes the breakpoint the test controls rather than something
 * the environment silently decides.
 */
function stubViewport(narrow: boolean) {
  vi.stubGlobal("matchMedia", (query: string) => ({
    matches: narrow && query.includes("1024px"),
    media: query,
    onchange: null,
    addListener: () => undefined,
    removeListener: () => undefined,
    addEventListener: () => undefined,
    removeEventListener: () => undefined,
    dispatchEvent: () => false,
  }));
}

function renderEditor(props: PageEditorPageProps): ReturnType<typeof render> {
  return render(
    <ToastProvider>
      <PageEditorPage {...props} />
    </ToastProvider>
  );
}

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

function detail(overrides: Partial<PageDetail> = {}): PageDetail {
  return {
    id: pageId,
    workspaceId: "22222222-2222-2222-2222-222222222222",
    parentPageId: null,
    title: "Overzicht",
    slug: "overzicht",
    markdown: "# Overzicht",
    renderedHtml: "<h1>Overzicht</h1>",
    documentType: "WikiPage",
    documentStatus: "Active",
    currentRevisionNumber: 1,
    tags: [],
    breadcrumb: [{ id: pageId, title: "Overzicht" }],
    createdBy: null,
    updatedBy: null,
    createdAt: "2026-01-01T00:00:00Z",
    updatedAt: "2026-01-01T00:00:00Z",
    publishedAt: "2026-01-01T00:00:00Z",
    trashedAt: null,
    eTag: "abc123",
    ...overrides
  };
}

describe("PageEditorPage", () => {
  let restoreCodeMirrorRangeLayout: (() => void) | undefined;

  afterEach(() => {
    restoreCodeMirrorRangeLayout?.();
    restoreCodeMirrorRangeLayout = undefined;
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("previews an unpublished page through the server renderer", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input.includes("/api/v1/auth/csrf")) {
        return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      }
      if (input === "/api/v1/pages/preview" && init?.method === "POST") {
        return Promise.resolve({
          ok: true,
          status: 200,
          headers: new Headers({ "content-type": "application/json" }),
          text: () => Promise.resolve(JSON.stringify({ renderedHtml: "<h1>Ongepubliceerd voorbeeld</h1>" }))
        });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });
    await user.click(screen.getByRole("button", { name: "Voorbeeld" }));

    expect(await screen.findByRole("heading", { name: "Ongepubliceerd voorbeeld" })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/pages/preview",
      expect.objectContaining({ method: "POST" })
    );
  });

  it("creates a new page from a blank document without ever touching the staging endpoints", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      const url = input;

      if (url.includes("/api/v1/templates")) return jsonResponse([]);
      if (url.includes("/api/v1/drafts/")) return notFoundResponse();
      if (url.includes("/api/v1/auth/csrf")) return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (url === "/api/v1/pages") return jsonResponse(detail({ title: "Nieuw onderwerp" }));
      if (url.startsWith("/api/v1/pages/staged")) throw new Error(`Should not reach staging when no attachment was uploaded: ${url}`);
      throw new Error(`Unexpected fetch: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    const onSaved = vi.fn();
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, onSaved, onCancel: vi.fn() });

    expect(await screen.findByRole("heading", { name: "Nieuwe pagina" })).toBeInTheDocument();

    await user.type(screen.getByLabelText("Paginatitel"), "Nieuw onderwerp");
    await user.click(screen.getByRole("button", { name: "Publiceren" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(pageId));
  });

  it("loads an existing page for editing and shows its current title", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      const url = input;

      if (url.includes("/api/v1/drafts/")) return notFoundResponse();
      if (url === `/api/v1/pages/${pageId}`) {
        return jsonResponse(detail());
      }
      throw new Error(`Unexpected fetch: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });

    expect(await screen.findByRole("heading", { name: "Bewerken: Overzicht" })).toBeInTheDocument();
    expect(screen.getByLabelText("Paginatitel")).toHaveValue("Overzicht");
  });

  it("uploads an attachment before first publication with a real, already-correct URL, then publishes atomically via the staging session", async () => {
    let commitBody: { markdown: string } | null = null;
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/templates") return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/pages/staged" && init?.method === "POST") {
        return jsonResponse({ sessionId, expiresAt: "2026-01-02T00:00:00Z" });
      }
      if (input === `/api/v1/pages/staged/${sessionId}/attachments` && init?.method === "POST") {
        return jsonResponse({ id: "attachment-1", filename: "diagram.png", mediaType: "image/png", deliveryPolicy: "InlinePreviewEligible", byteLength: 3, description: null, altText: null, createdAt: "2026-01-01T00:00:00Z" });
      }
      if (input === `/api/v1/pages/staged/${sessionId}/commit` && init?.method === "POST") {
        commitBody = JSON.parse(init.body as string) as { markdown: string };
        return jsonResponse(detail({ title: "Nieuwe pagina", markdown: commitBody.markdown, eTag: "final-etag" }));
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onSaved = vi.fn();
    const user = userEvent.setup();
    const { container } = renderEditor({ mode: "create", parentPageId: null, onSaved, onCancel: vi.fn() });

    await screen.findByRole("heading", { name: "Nieuwe pagina" });
    await user.type(screen.getByLabelText("Paginatitel"), "Nieuwe pagina");
    const fileInput = container.querySelector<HTMLInputElement>('input[type="file"]');
    expect(fileInput).not.toBeNull();
    await user.upload(fileInput!, new File(["png"], "diagram.png", { type: "image/png" }));

    // The real, final attachment URL is already in the editor the moment the upload
    // succeeds — no placeholder token ever existed to rewrite later (H1's stronger
    // alternative to server-side token replacement).
    await screen.findByText("1 bijlage klaar — nog niet gepubliceerd");

    await user.click(screen.getByRole("button", { name: "Publiceren" }));

    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(pageId));
    expect(commitBody!.markdown).toContain("/api/v1/attachments/attachment-1/content");
    expect(commitBody!.markdown).not.toContain("pending-attachment:");
  });

  it("keeps a trailing separator and the editor caret through autosave before inserting an attachment", async () => {
    const clientRectsDescriptor = Object.getOwnPropertyDescriptor(Range.prototype, "getClientRects");
    const boundingRectDescriptor = Object.getOwnPropertyDescriptor(Range.prototype, "getBoundingClientRect");
    Object.defineProperty(Range.prototype, "getClientRects", { configurable: true, value: () => [] });
    Object.defineProperty(Range.prototype, "getBoundingClientRect", { configurable: true, value: () => new DOMRect() });
    restoreCodeMirrorRangeLayout = () => {
      if (clientRectsDescriptor) Object.defineProperty(Range.prototype, "getClientRects", clientRectsDescriptor);
      else Reflect.deleteProperty(Range.prototype, "getClientRects");
      if (boundingRectDescriptor) Object.defineProperty(Range.prototype, "getBoundingClientRect", boundingRectDescriptor);
      else Reflect.deleteProperty(Range.prototype, "getBoundingClientRect");
    };

    const savedDrafts: Array<{ markdown: string }> = [];
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/templates") return jsonResponse([]);
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (input.includes("/api/v1/drafts/") && init?.method === "PUT") {
        const savedDraft = JSON.parse(init.body as string) as { markdown: string };
        savedDrafts.push(savedDraft);
        return jsonResponse({ draftKey: "new-test", pageId: null, baseRevisionNumber: null, title: "", markdown: savedDraft.markdown, updatedAt: "2026-01-01T00:01:00Z", expiresAt: "2026-01-15T00:00:00Z", baseRevisionIsStale: false });
      }
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === "/api/v1/pages/staged" && init?.method === "POST") return jsonResponse({ sessionId, expiresAt: "2026-01-02T00:00:00Z" });
      if (input === `/api/v1/pages/staged/${sessionId}/attachments` && init?.method === "POST") {
        return jsonResponse({ id: "attachment-1", filename: "diagram.png", mediaType: "image/png", deliveryPolicy: "InlinePreviewEligible", byteLength: 3, description: null, altText: null, createdAt: "2026-01-01T00:00:00Z" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    const { container } = renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel: vi.fn() });

    await screen.findByRole("heading", { name: "Nieuwe pagina" });
    await user.type(screen.getByLabelText("Paginatitel"), "Nieuwe pagina");
    const editor = screen.getByRole("textbox", { name: "Inhoud (Markdown)" });
    await user.type(editor, "Voor de afbeelding: ");

    await waitFor(() => expect(savedDrafts.some((draft) => draft.markdown === "Voor de afbeelding: ")).toBe(true), { timeout: 4000 });
    expect(editor.querySelector(".cm-line")?.textContent).toBe("Voor de afbeelding: ");

    const fileInput = container.querySelector<HTMLInputElement>('input[type="file"]');
    expect(fileInput).not.toBeNull();
    await user.upload(fileInput!, new File(["png"], "diagram.png", { type: "image/png" }));

    expect(editor.querySelector(".cm-line")?.textContent).toBe("Voor de afbeelding: ![diagram.png](/api/v1/attachments/attachment-1/content)");
  });

  it("lets the user discard a staging session and its already-uploaded attachments before publishing", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/templates") return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/pages/staged" && init?.method === "POST") return jsonResponse({ sessionId, expiresAt: "2026-01-02T00:00:00Z" });
      if (input === `/api/v1/pages/staged/${sessionId}/attachments`) {
        return jsonResponse({ id: "attachment-1", filename: "diagram.png", mediaType: "image/png", deliveryPolicy: "InlinePreviewEligible", byteLength: 3, description: null, altText: null, createdAt: "2026-01-01T00:00:00Z" });
      }
      if (input === `/api/v1/pages/staged/${sessionId}/discard`) return jsonResponse({ attachmentsRemoved: 1 });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    const { container } = renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel: vi.fn() });

    await screen.findByRole("heading", { name: "Nieuwe pagina" });
    const fileInput = container.querySelector<HTMLInputElement>('input[type="file"]');
    await user.upload(fileInput!, new File(["png"], "diagram.png", { type: "image/png" }));
    await screen.findByText("1 bijlage klaar — nog niet gepubliceerd");

    await user.click(screen.getByRole("button", { name: "alles opnieuw beginnen" }));

    await waitFor(() => expect(screen.queryByText(/bijlage klaar/)).not.toBeInTheDocument());
    expect(fetchMock).toHaveBeenCalledWith(`/api/v1/pages/staged/${sessionId}/discard`, expect.objectContaining({ method: "POST" }));
  });

  it("warns editors that managed source regions and user notes must be preserved", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      const url = input;
      if (url.includes("/api/v1/drafts/")) return notFoundResponse();
      if (url === `/api/v1/pages/${pageId}`) {
        return jsonResponse(detail({ tags: ["source:canvas", "managed-source"] }));
      }
      throw new Error(`Unexpected fetch: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });

    expect(await screen.findByRole("note")).toHaveTextContent("Laat de vier importmarkeringen");
    expect(screen.getByRole("note")).toHaveTextContent("eigen notities");
  });

  it("shows a version-conflict resolution UI on a stale ETag (412)", async () => {
    const published = detail({ title: "Overzicht (bijgewerkt)", eTag: "def456", currentRevisionNumber: 2 });

    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      const url = input;

      if (url.includes("/api/v1/drafts/")) return notFoundResponse();
      if (url.includes("/api/v1/auth/csrf")) {
        return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      }
      if (url === `/api/v1/pages/${pageId}` && init?.method === "PUT") {
        return jsonResponse({ title: "Versieconflict", status: 412 }, 412);
      }
      if (url === `/api/v1/pages/${pageId}`) {
        return jsonResponse(published);
      }
      throw new Error(`Unexpected fetch: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    const user = userEvent.setup();
    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });

    await screen.findByRole("heading", { name: /Bewerken:/ });
    await user.click(screen.getByRole("button", { name: "Wijzigingen publiceren" }));

    expect(await screen.findByText("Versieconflict")).toBeInTheDocument();
    expect(
      screen.getByRole("button", { name: "Mijn versie behouden" })
    ).toBeInTheDocument();
  });

  // --- M3: dirty/draft state now covers every editable field, not just title/Markdown
  // (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md).

  it("activates dirty state and autosave for a tags-only change", async () => {
    const saved: unknown[] = [];
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (input.includes("/api/v1/drafts/") && init?.method === "PUT") {
        saved.push(JSON.parse(init.body as string));
        return jsonResponse({ draftKey: "k", pageId, baseRevisionNumber: 1, title: "Overzicht", markdown: "# Overzicht", updatedAt: "2026-01-01T00:01:00Z", expiresAt: "2026-01-15T00:00:00Z", baseRevisionIsStale: false });
      }
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === `/api/v1/pages/${pageId}`) return jsonResponse(detail());
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: /Bewerken:/ });

    expect(screen.getByText("Opgeslagen")).toBeInTheDocument();
    await user.type(screen.getByLabelText("Labels"), "netwerk");
    expect(screen.getByText("Niet-opgeslagen wijzigingen")).toBeInTheDocument();

    await waitFor(() => expect(saved.length).toBeGreaterThan(0), { timeout: 3000 });
    const lastSaved = saved[saved.length - 1] as { tags: string[] };
    expect(lastSaved.tags).toContain("netwerk");
  });

  it("activates dirty state for a document-status-only change", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === `/api/v1/pages/${pageId}`) return jsonResponse(detail());
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: /Bewerken:/ });

    await user.selectOptions(screen.getByLabelText("Status"), "Archived");
    expect(screen.getByText("Niet-opgeslagen wijzigingen")).toBeInTheDocument();
  });

  it("activates dirty state for a document-type-only change", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === `/api/v1/pages/${pageId}`) return jsonResponse(detail());
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: /Bewerken:/ });

    await user.selectOptions(screen.getByLabelText("Type"), "Runbook");
    expect(screen.getByText("Niet-opgeslagen wijzigingen")).toBeInTheDocument();
  });

  it("activates dirty state for a change-summary-only edit", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === `/api/v1/pages/${pageId}`) return jsonResponse(detail());
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: /Bewerken:/ });

    await user.type(screen.getByLabelText("Wijzigingssamenvatting"), "Kleine correctie");
    expect(screen.getByText("Niet-opgeslagen wijzigingen")).toBeInTheDocument();
  });

  it("is not dirty on load and stays not-dirty until a real change is made", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === `/api/v1/pages/${pageId}`) return jsonResponse(detail());
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);

    renderEditor({ mode: "edit", pageId, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: /Bewerken:/ });

    expect(screen.getByText("Opgeslagen")).toBeInTheDocument();
  });

  it("recovers a create-mode draft's title, markdown and metadata from a resumeKey after a simulated refresh", async () => {
    const draftKey = "new-resume-key";
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input === `/api/v1/drafts/${draftKey}`) {
        return jsonResponse({
          draftKey, pageId: null, baseRevisionNumber: null, title: "Hersteld concept", markdown: "# Hersteld",
          tags: ["hersteld"], documentType: "Runbook", documentStatus: "Draft", changeSummary: null,
          updatedAt: "2026-01-01T00:05:00Z", expiresAt: "2026-01-15T00:00:00Z", baseRevisionIsStale: false
        });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, resumeKey: draftKey, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });

    const banner = await screen.findByText(/Er is een nieuwer lokaal concept/);
    expect(banner).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Concept herstellen" }));

    expect(screen.getByLabelText("Paginatitel")).toHaveValue("Hersteld concept");
    expect(screen.getByLabelText("Labels")).toHaveValue("hersteld");
  });

  it("shows an error toast with a retry action when publishing fails", async () => {
    let attempt = 0;
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/templates") return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      if (input === "/api/v1/auth/csrf") return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/pages" && init?.method === "POST") {
        attempt += 1;
        if (attempt === 1) return jsonResponse({ title: "Serverfout", status: 500, correlationId: "corr-123" }, 500);
        return jsonResponse(detail({ title: "Na retry" }));
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onSaved = vi.fn();
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, onSaved, onCancel: vi.fn() });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });
    await user.type(screen.getByLabelText("Paginatitel"), "Na retry");
    await user.click(screen.getByRole("button", { name: "Publiceren" }));

    expect(await screen.findByText("Publiceren is mislukt")).toBeInTheDocument();
    expect(await screen.findByText(/corr-123/)).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Opnieuw proberen" }));
    await waitFor(() => expect(onSaved).toHaveBeenCalledWith(pageId));
    expect(attempt).toBe(2);
  });

  it("keeps the document outline reachable on a viewport too narrow to dock it", async () => {
    stubViewport(true);
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });

    // Closed by default, and genuinely closed: hidden and inert, so it cannot swallow
    // a tap or a Tab intended for the canvas underneath it.
    const toggle = screen.getByRole("button", { name: /Outline/ });
    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("complementary", { name: "Documentoutline" })).toBeNull();

    await user.click(toggle);

    expect(toggle).toHaveAttribute("aria-expanded", "true");
    const outline = screen.getByRole("complementary", { name: "Documentoutline" });
    expect(outline).not.toHaveAttribute("hidden");

    // Scoped to the drawer: the scrim behind it carries the same accessible name on
    // purpose, so an unscoped query would be ambiguous.
    await user.click(within(outline).getByRole("button", { name: "Outline sluiten" }));
    await waitFor(() => expect(toggle).toHaveAttribute("aria-expanded", "false"));
  });

  it("leaves the outline docked, and its drawer controls closed, on a wide viewport", async () => {
    stubViewport(false);
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      throw new Error(`Unexpected fetch: ${input}`);
    }));

    renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel: vi.fn() });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });

    // Docked, never hidden, and with no scrim over the canvas: the breakpoint only
    // decides how the outline is presented, not whether it exists.
    const outline = screen.getByRole("complementary", { name: "Documentoutline" });
    expect(outline).not.toHaveAttribute("hidden");
    expect(outline).not.toHaveClass("drawer-open");
    expect(screen.queryByRole("button", { name: "Outline sluiten" })).toBeInTheDocument();
  });

  it("never hides the way out of the editor behind the publish action", async () => {
    stubViewport(true);
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input.includes("/api/v1/templates")) return jsonResponse([]);
      if (input.includes("/api/v1/drafts/")) return notFoundResponse();
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const onCancel = vi.fn();
    const user = userEvent.setup();

    renderEditor({ mode: "create", parentPageId: null, onSaved: vi.fn(), onCancel });
    await screen.findByRole("heading", { name: "Nieuwe pagina" });

    // Save state, cancel and publish are all present at once -- the mobile stylesheet
    // used to remove "Sluiten" entirely, leaving browser-back as the only exit.
    expect(screen.getByText("Opgeslagen")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Publiceren" })).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Sluiten" }));
    expect(onCancel).toHaveBeenCalled();
  });
});
