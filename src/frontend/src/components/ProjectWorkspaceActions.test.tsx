import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import type { ProjectDetail } from "../api/projectTypes";
import { ProjectDocumentDialog, ProjectDocumentUnlinkButton, ProjectMilestoneDialog, ProjectStatusControl, ProjectUpdateDialog } from "./ProjectWorkspaceActions";

const project = { id: "project-1", status: "Active", eTag: "project-etag" } as ProjectDetail;

function response(body: unknown) { return Promise.resolve({ ok: true, status: 200, headers: new Headers({ "content-type": "application/json" }), json: () => Promise.resolve(body), text: () => Promise.resolve(JSON.stringify(body)) }); }

describe("project workspace actions", () => {
  afterEach(() => { resetCsrfCache(); vi.unstubAllGlobals(); });

  it("changes project status with optimistic concurrency", async () => {
    const onChanged = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/projects/project-1/status") { expect((init?.headers as Record<string, string>)["If-Match"]).toBe('"project-etag"'); expect(JSON.parse(init?.body as string)).toEqual({ status: "Maintenance" }); return response({}); }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(<ProjectStatusControl project={project} onChanged={onChanged} />);

    await user.selectOptions(screen.getByLabelText("Projectstatus wijzigen"), "Maintenance");

    expect(onChanged).toHaveBeenCalledOnce();
  });

  it("adds a project update through the workspace", async () => {
    const onCreated = vi.fn();
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/projects/project-1/updates") { expect(init?.method).toBe("POST"); return response({ id: "update-1" }); }
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const user = userEvent.setup();
    render(<ProjectUpdateDialog projectId="project-1" onCreated={onCreated} />);

    await user.click(screen.getByRole("button", { name: "Update" }));
    await user.type(screen.getByLabelText("Titel"), "V2 staging groen");
    await user.click(screen.getByRole("button", { name: "Update toevoegen" }));

    expect(onCreated).toHaveBeenCalledOnce();
  });

  it("adds a milestone with explicit success criteria", async () => {
    const onCreated = vi.fn();
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/projects/project-1/milestones") { expect(JSON.parse(init?.body as string)).toMatchObject({ name: "Productierelease", successCriteria: "Alle gates groen" }); return response({ id: "milestone-1" }); }
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const user = userEvent.setup();
    render(<ProjectMilestoneDialog projectId="project-1" onCreated={onCreated} />);

    await user.click(screen.getByRole("button", { name: "Mijlpaal" }));
    await user.type(screen.getByLabelText("Naam"), "Productierelease");
    await user.type(screen.getByLabelText("Succescriteria"), "Alle gates groen");
    await user.click(screen.getByRole("button", { name: "Mijlpaal toevoegen" }));

    expect(onCreated).toHaveBeenCalledOnce();
  });

  it("searches and links an existing knowledge page to a project", async () => {
    const onLinked = vi.fn();
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input.startsWith("/api/v1/search?")) return response({ items: [{ id: "page-1", parentPageId: null, title: "Deployment", slug: "deployment", documentType: "ProjectDocument", documentStatus: "Active", tags: [], updatedAt: "2026-08-02T00:00:00Z", snippet: "" }], nextCursor: null });
      if (input === "/api/v1/projects/project-1/documents") { expect(JSON.parse(init?.body as string)).toEqual({ pageId: "page-1", role: "Deployment" }); return response({ id: "document-1" }); }
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const user = userEvent.setup();
    render(<ProjectDocumentDialog projectId="project-1" linkedPageIds={[]} onLinked={onLinked} />);

    await user.click(screen.getByRole("button", { name: "Document koppelen" }));
    await user.type(screen.getByLabelText("Zoek kennispagina"), "deploy");
    await user.click(screen.getByRole("button", { name: "Zoeken" }));
    await user.selectOptions(await screen.findByLabelText("Kennispagina"), "page-1");
    await user.selectOptions(screen.getByLabelText("Documentrol"), "Deployment");
    await user.click(screen.getByRole("button", { name: "Document koppelen" }));

    expect(onLinked).toHaveBeenCalledOnce();
  });

  it("unlinks project documentation through the guarded endpoint", async () => {
    const onUnlinked = vi.fn();
    vi.stubGlobal("fetch", vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/projects/documents/document-1") { expect(init?.method).toBe("DELETE"); return response({}); }
      throw new Error(`Unexpected fetch: ${input}`);
    }));
    const user = userEvent.setup();
    render(<ProjectDocumentUnlinkButton document={{ id: "document-1", pageId: "page-1", pageTitle: "Deployment", pageSlug: "deployment", pageDocumentType: "ProjectDocument", role: "Deployment" }} onUnlinked={onUnlinked} />);

    await user.click(screen.getByRole("button", { name: "Deployment ontkoppelen" }));

    expect(onUnlinked).toHaveBeenCalledOnce();
  });
});
