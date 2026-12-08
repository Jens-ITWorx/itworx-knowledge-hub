import { render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import type { PageChildrenResponse, PageDetail } from "../api/knowledgeTypes";
import { AdminPage } from "./AdminPage";

const rootId = "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa";
const firstChildId = "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb";
const secondChildId = "cccccccc-cccc-4ccc-8ccc-cccccccccccc";
const courseTag = "quizmonitor-ccna";

function page(id: string, title: string, tags: string[], eTag: string): PageDetail {
  return {
    id,
    workspaceId: "dddddddd-dddd-4ddd-8ddd-dddddddddddd",
    parentPageId: id === rootId ? null : rootId,
    title,
    slug: title.toLowerCase().replaceAll(" ", "-"),
    markdown: `# ${title}\n\nBestaande lesinhoud blijft behouden.`,
    renderedHtml: `<h1>${title}</h1>`,
    documentType: "CourseModule",
    documentStatus: "Active",
    currentRevisionNumber: 3,
    tags,
    breadcrumb: [],
    createdBy: null,
    updatedBy: null,
    createdAt: "2026-09-26T10:00:00Z",
    updatedAt: "2026-09-26T11:00:00Z",
    publishedAt: null,
    trashedAt: null,
    eTag,
  };
}

function jsonResponse(body: unknown, status = 200): Response {
  return {
    ok: status >= 200 && status < 300,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  } as Response;
}

function baseAdminResponse(input: string): Response | null {
  if (input.endsWith("/admin/users")) return jsonResponse([]);
  if (input.endsWith("/admin/backups")) return jsonResponse({ items: [] });
  if (input === "/api/v1/service-accounts") return jsonResponse({ items: [] });
  if (input.includes("/infrastructure/changes")) return jsonResponse([]);
  if (input.includes("/infrastructure/services?")) return jsonResponse({ items: [], nextCursor: null });
  return null;
}

function stubCourseApi(options: {
  pages?: Record<string, PageDetail>;
  children?: Record<string, PageChildrenResponse[]>;
  failUpdateFor?: string;
}) {
  const pages = options.pages ?? {
    [rootId]: page(rootId, "QuizMonitor CCNA", ["opleiding"], "root-etag"),
    [firstChildId]: page(firstChildId, "Netwerkbasis", [courseTag, "bestaand"], "first-etag"),
    [secondChildId]: page(secondChildId, "Subnetten", ["bestaand"], "second-etag"),
  };
  const children = options.children ?? {
    [rootId]: [
      { items: [{ id: firstChildId } as PageChildrenResponse["items"][number]], nextCursor: "volgende" },
      { items: [{ id: secondChildId } as PageChildrenResponse["items"][number]], nextCursor: null },
    ],
    [firstChildId]: [{ items: [], nextCursor: null }],
    [secondChildId]: [{ items: [], nextCursor: null }],
  };
  const updates: Array<{ id: string; body: unknown; headers: HeadersInit | undefined }> = [];
  const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
    if (input.endsWith("/auth/csrf")) return Promise.resolve(jsonResponse({ token: "csrf", headerName: "X-CSRF-Token" }));
    const standard = baseAdminResponse(input);
    if (standard) return Promise.resolve(standard);
    if (input.startsWith("/api/v1/pages/") && input.includes("/children?")) {
      const match = input.match(/^\/api\/v1\/pages\/([^/]+)\/children\?(.*)$/);
      if (!match) throw new Error(`Ongeldige kindroute: ${input}`);
      const parentId = match[1]!;
      const query = match[2]!;
      const cursor = new URLSearchParams(query).get("cursor");
      const response = children[parentId]?.[cursor ? 1 : 0];
      if (!response) throw new Error(`Onverwachte kindroute: ${input}`);
      return Promise.resolve(jsonResponse(response));
    }
    if (input.startsWith("/api/v1/pages/") && init?.method === "PUT") {
      const id = input.slice("/api/v1/pages/".length);
      const body = typeof init.body === "string" ? JSON.parse(init.body) as unknown : init.body;
      updates.push({ id, body, headers: init.headers });
      if (id === options.failUpdateFor) {
        return Promise.resolve(jsonResponse({ title: "ETag-conflict", detail: "De pagina is intussen gewijzigd." }, 412));
      }
      const existing = pages[id];
      if (!existing) throw new Error(`Onverwachte pagina-update: ${input}`);
      return Promise.resolve(jsonResponse({ ...existing, ...(body as object) }));
    }
    if (input.startsWith("/api/v1/pages/")) {
      const id = input.slice("/api/v1/pages/".length);
      const detail = pages[id];
      if (!detail) throw new Error(`Onverwachte pagina: ${input}`);
      return Promise.resolve(jsonResponse(detail));
    }
    throw new Error(`Onverwachte fetch: ${input}`);
  });
  vi.stubGlobal("fetch", fetchMock);
  return { fetchMock, updates };
}

afterEach(() => {
  resetCsrfCache();
  vi.unstubAllGlobals();
});

describe("AdminPage QuizMonitor reader token", () => {
  it("creates a one-time token with only search and page-read scopes", async () => {
    const user = userEvent.setup();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.endsWith("/auth/csrf")) return Promise.resolve(jsonResponse({ token: "csrf", headerName: "X-CSRF-Token" }));
      if (input === "/api/v1/service-accounts" && init?.method === "POST") {
        if (typeof init.body !== "string") throw new Error("JSON-body verwacht");
        const request = JSON.parse(init.body) as { name: string; description: string; scopes: string[] };
        expect(request.name).toMatch(/^QuizMonitor kennislezer \d{4}-\d{2}-\d{2}$/);
        expect(request.scopes).toEqual(["knowledge:search", "pages:read"]);
        expect(request.description).toMatch(/alleen.*zoeken.*lezen/i);
        return Promise.resolve(jsonResponse({ serviceAccountId: "sa-quiz", tokenId: "token-quiz", rawToken: "ikh_quiz_reader_once" }));
      }
      const standard = baseAdminResponse(input);
      if (standard) return Promise.resolve(standard);
      throw new Error(`Onverwachte fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    render(<AdminPage />);

    await user.click(await screen.findByRole("button", { name: "QuizMonitor read-only token aanmaken" }));

    expect(await screen.findByTestId("service-account-token")).toHaveTextContent("ikh_quiz_reader_once");
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/service-accounts", expect.objectContaining({ method: "POST" }));
  });
});

describe("AdminPage course tagging", () => {
  it("previews every child page before confirmation and preserves content and existing tags", async () => {
    const user = userEvent.setup();
    const { fetchMock, updates } = stubCourseApi({});
    render(<AdminPage />);

    await user.type(await screen.findByLabelText("Hoofdpagina-ID"), rootId);
    await user.type(screen.getByLabelText("Cursustag"), "QuizMonitor-CCNA");
    await user.click(screen.getByRole("button", { name: "Paginastructuur scannen" }));

    const preview = await screen.findByRole("region", { name: "Voorbeeld cursustag" });
    expect(within(preview).getByText("3 pagina's gevonden")).toBeInTheDocument();
    expect(preview).toHaveTextContent("1 pagina heeft de tag al");
    expect(updates).toHaveLength(0);

    await user.click(within(preview).getByRole("checkbox", { name: "Ik bevestig het taggen van de gevonden pagina's." }));
    await user.click(within(preview).getByRole("button", { name: "Tag aan 2 pagina's toevoegen" }));

    await waitFor(() => expect(updates).toHaveLength(2));
    expect(updates.map((update) => update.id)).toEqual([rootId, secondChildId]);
    expect(updates[0]).toMatchObject({
      body: {
        title: "QuizMonitor CCNA",
        markdown: "# QuizMonitor CCNA\n\nBestaande lesinhoud blijft behouden.",
        documentType: "CourseModule",
        documentStatus: "Active",
        tags: ["opleiding", courseTag],
      },
    });
    expect(updates[0]?.headers).toEqual({
      "Content-Type": "application/json",
      "If-Match": '"root-etag"',
      "X-CSRF-Token": "csrf",
    });
    expect(updates[1]).toMatchObject({
      body: { tags: ["bestaand", courseTag] },
    });
    expect(updates[1]?.headers).toEqual({
      "Content-Type": "application/json",
      "If-Match": '"second-etag"',
      "X-CSRF-Token": "csrf",
    });
    expect(fetchMock.mock.calls.filter(([input]) => String(input).includes("/children?")).map(([input]) => String(input)))
      .toContain(`/api/v1/pages/${rootId}/children?limit=100&cursor=volgende`);
    expect(await screen.findByRole("status")).toHaveTextContent("Cursustag quizmonitor-ccna toegevoegd aan 2 pagina's");
  });

  it("rejects malformed page identifiers and tags without loading or changing pages", async () => {
    const user = userEvent.setup();
    const { fetchMock, updates } = stubCourseApi({});
    render(<AdminPage />);

    await user.type(await screen.findByLabelText("Hoofdpagina-ID"), "not-a-page-id");
    await user.type(screen.getByLabelText("Cursustag"), "tag with spaces");
    await user.click(screen.getByRole("button", { name: "Paginastructuur scannen" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Voer een geldige pagina-ID en cursustag in.");
    expect(fetchMock.mock.calls.some(([input]) => String(input).startsWith("/api/v1/pages/"))).toBe(false);
    expect(updates).toHaveLength(0);
  });

  it("skips pages already at the tag limit instead of silently dropping an existing tag", async () => {
    const user = userEvent.setup();
    const fullTagList = Array.from({ length: 25 }, (_, index) => `bestaand-${index + 1}`);
    const { updates } = stubCourseApi({
      pages: { [rootId]: page(rootId, "Volledige cursus", fullTagList, "full-etag") },
      children: { [rootId]: [{ items: [], nextCursor: null }] },
    });
    render(<AdminPage />);

    await user.type(await screen.findByLabelText("Hoofdpagina-ID"), rootId);
    await user.type(screen.getByLabelText("Cursustag"), courseTag);
    await user.click(screen.getByRole("button", { name: "Paginastructuur scannen" }));

    const preview = await screen.findByRole("region", { name: "Voorbeeld cursustag" });
    expect(within(preview).getByRole("note")).toHaveTextContent("1 pagina's hebben al 25 tags");
    expect(within(preview).getByRole("checkbox")).toBeDisabled();
    expect(within(preview).getByRole("button", { name: "Tag aan 0 pagina's toevoegen" })).toBeDisabled();
    expect(updates).toHaveLength(0);
  });

  it("reports partial progress when an ETag conflict stops a confirmed tagging run", async () => {
    const user = userEvent.setup();
    const { updates } = stubCourseApi({ failUpdateFor: secondChildId });
    render(<AdminPage />);

    await user.type(await screen.findByLabelText("Hoofdpagina-ID"), rootId);
    await user.type(screen.getByLabelText("Cursustag"), courseTag);
    await user.click(screen.getByRole("button", { name: "Paginastructuur scannen" }));
    const preview = await screen.findByRole("region", { name: "Voorbeeld cursustag" });
    await user.click(within(preview).getByRole("checkbox", { name: "Ik bevestig het taggen van de gevonden pagina's." }));
    await user.click(within(preview).getByRole("button", { name: "Tag aan 2 pagina's toevoegen" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("Taggen gestopt na 1 pagina");
    expect(screen.getByRole("alert")).toHaveTextContent("De pagina is intussen gewijzigd.");
    expect(updates.map((update) => update.id)).toEqual([rootId, secondChildId]);
  });
});
