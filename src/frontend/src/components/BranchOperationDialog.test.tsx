import { render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import type { PageDetail } from "../api/knowledgeTypes";
import { parseLabels } from "../api/curation";
import { PageActions } from "./PageActions";

const page: PageDetail = {
  id: "11111111-1111-1111-1111-111111111111",
  workspaceId: "22222222-2222-2222-2222-222222222222",
  parentPageId: null,
  title: "Unraid",
  slug: "unraid",
  markdown: "# Unraid",
  renderedHtml: "<h1>Unraid</h1>",
  documentType: "WikiPage",
  documentStatus: "Draft",
  currentRevisionNumber: 1,
  tags: [],
  breadcrumb: [],
  createdBy: null,
  updatedBy: null,
  createdAt: "2026-08-02T00:00:00Z",
  updatedAt: "2026-08-02T00:00:00Z",
  publishedAt: "2026-08-02T00:00:00Z",
  trashedAt: null,
  eTag: "page-etag",
};

function response(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": status < 400 ? "application/json" : "application/problem+json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body)),
  });
}

function renderActions(onUpdated = vi.fn()) {
  render(<PageActions page={page} onEdit={vi.fn()} onCreateChild={vi.fn()} onNavigate={vi.fn()} onUpdated={onUpdated} onTrash={vi.fn()} />);
  return onUpdated;
}

async function openDialog(user: ReturnType<typeof userEvent.setup>) {
  await user.click(screen.getByRole("button", { name: "Meer pagina-acties" }));
  await user.click(screen.getByRole("menuitem", { name: "Tak bewerken" }));
  return screen.getByRole("dialog", { name: "Tak bewerken" });
}

describe("BranchOperationDialog", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("previews a status change, applies exactly what was previewed, refreshes the page and can undo", async () => {
    const bodies: Record<string, unknown> = {};
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/branch-operations/preview") {
        bodies.preview = JSON.parse(init!.body as string);
        return response({ branchPageCount: 12, affectedPageCount: 11, skippedPageCount: 0, samplePageTitles: ["Unraid", "Netwerk"] });
      }
      if (input === "/api/v1/branch-operations") {
        bodies.apply = JSON.parse(init!.body as string);
        return response({ id: "op-1", branchPageCount: 12, affectedPageCount: 11, skippedPageCount: 0, samplePageTitles: ["Unraid"] });
      }
      if (input === "/api/v1/branch-operations/op-1/undo") return response({ restoredPageCount: 10, skippedPageCount: 1 });
      if (input === `/api/v1/pages/${page.id}`) return response({ ...page, documentStatus: "Active", eTag: "next" });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    const onUpdated = renderActions();

    const dialog = await openDialog(user);
    expect(within(dialog).getByRole("radio", { name: "Status wijzigen" })).toBeChecked();
    expect(within(dialog).getByRole("combobox", { name: "Nieuwe status" })).toHaveValue("Active");
    await user.click(within(dialog).getByRole("button", { name: "Voorbeeld bekijken" }));

    expect(await within(dialog).findByText(/van 12 pagina's in deze tak veranderen/)).toBeInTheDocument();
    expect(within(dialog).getByText("En nog 9 andere.")).toBeInTheDocument();
    expect(within(dialog).getByText(/nieuwe revisie/)).toBeInTheDocument();
    await user.click(within(dialog).getByRole("button", { name: "Toepassen op 11 pagina's" }));

    expect(await within(dialog).findByText(/11 pagina's gewijzigd \(status Actief\)/)).toBeInTheDocument();
    expect(bodies.apply).toEqual(bodies.preview);
    expect(bodies.apply).toEqual({ rootPageId: page.id, kind: "set-status", status: "Active", labels: null });
    expect(onUpdated).toHaveBeenCalledWith(expect.objectContaining({ documentStatus: "Active" }));

    await user.click(within(dialog).getByRole("button", { name: "Ongedaan maken" }));
    expect(await within(dialog).findByText(/10 pagina's hersteld, 1 pagina overgeslagen/)).toBeInTheDocument();
    expect(within(dialog).queryByRole("button", { name: "Ongedaan maken" })).not.toBeInTheDocument();
  });

  it("asks for labels, and changing the form after a preview requires a new preview", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/branch-operations/preview") return response({ branchPageCount: 3, affectedPageCount: 3, skippedPageCount: 1, samplePageTitles: ["Unraid"] });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    renderActions();

    const dialog = await openDialog(user);
    await user.click(within(dialog).getByRole("radio", { name: "Labels toevoegen" }));
    await user.click(within(dialog).getByRole("button", { name: "Voorbeeld bekijken" }));
    expect(within(dialog).getByRole("alert")).toHaveTextContent("Vul minstens één label in.");
    expect(fetchMock).not.toHaveBeenCalledWith("/api/v1/branch-operations/preview", expect.anything());

    await user.type(within(dialog).getByRole("textbox", { name: "Labels" }), "rag:publish, rag:space:unraid");
    await user.click(within(dialog).getByRole("button", { name: "Voorbeeld bekijken" }));
    expect(await within(dialog).findByText(/1 pagina overgeslagen omdat ze al het maximum aantal labels hebben/)).toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Toepassen op 3 pagina's" })).toBeInTheDocument();

    await user.type(within(dialog).getByRole("textbox", { name: "Labels" }), ", extra");
    expect(within(dialog).queryByRole("button", { name: /Toepassen/ })).not.toBeInTheDocument();
    expect(within(dialog).getByRole("button", { name: "Voorbeeld bekijken" })).toBeInTheDocument();
  });

  it("shows the server's reason when the branch cannot be changed", async () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      return response({ title: "Ongeldige aanvraag.", status: 422, detail: "Deze tak heeft meer dan 2000 pagina's. Kies een kleinere tak." }, 422);
    }));
    const user = userEvent.setup();
    renderActions();

    const dialog = await openDialog(user);
    await user.click(within(dialog).getByRole("button", { name: "Voorbeeld bekijken" }));

    expect(await within(dialog).findByRole("alert")).toHaveTextContent(/meer dan 2000/);
  });

  it("parses comma-separated labels and drops empty entries", () => {
    expect(parseLabels(" rag:publish, ,rag:space:unraid ,")).toEqual(["rag:publish", "rag:space:unraid"]);
  });
});
