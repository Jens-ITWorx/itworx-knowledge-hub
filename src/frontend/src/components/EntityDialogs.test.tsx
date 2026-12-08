import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { ProjectCreateDialog } from "./ProjectDialogs";
import { ProjectDecisionDialog } from "./ProjectWorkspaceActions";
import { RunbookCreateDialog } from "./RunbookCreateDialog";

function response(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

describe("entity creation dialogs", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("creates a project from the V2 portfolio interface", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/projects" && init?.method === "POST") return response({ id: "project-1", name: "Atlas" });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onCreated = vi.fn();
    const user = userEvent.setup();
    render(<ProjectCreateDialog currentUserId="user-1" onCreated={onCreated} />);

    await user.click(screen.getByRole("button", { name: "Nieuw project" }));
    await user.type(screen.getByLabelText("Naam"), "Atlas");
    await user.type(screen.getByLabelText("Samenvatting"), "Infrastructuurproject");
    await user.click(screen.getByRole("button", { name: "Project aanmaken" }));

    expect(onCreated).toHaveBeenCalledWith(expect.objectContaining({ id: "project-1", name: "Atlas" }));
  });

  it("creates a runbook with operational metadata", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/runbooks" && init?.method === "POST") return response({ id: "runbook-1", title: "PostgreSQL herstellen" });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onCreated = vi.fn();
    const user = userEvent.setup();
    render(<RunbookCreateDialog onCreated={onCreated} />);

    await user.click(screen.getByRole("button", { name: "Nieuw runbook" }));
    await user.type(screen.getByLabelText("Titel"), "PostgreSQL herstellen");
    await user.click(screen.getByLabelText("Onderhoudsvenster vereist"));
    await user.click(screen.getByRole("button", { name: "Runbook aanmaken" }));

    expect(onCreated).toHaveBeenCalledWith(expect.objectContaining({ id: "runbook-1" }));
  });

  it("creates a project-bound architecture decision", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/decisions" && init?.method === "POST") return response({ id: "decision-1", projectId: "project-1", title: "Kies PostgreSQL" });
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onCreated = vi.fn();
    const user = userEvent.setup();
    render(<ProjectDecisionDialog projectId="project-1" existingDecisions={[]} onCreated={onCreated} />);

    await user.click(screen.getByRole("button", { name: "Beslissing" }));
    await user.type(screen.getByLabelText("Titel"), "Kies PostgreSQL");
    await user.type(screen.getByLabelText("Samenvatting"), "Duurzame relationele opslag.");
    await user.click(screen.getByRole("button", { name: "Beslissing aanmaken" }));

    expect(onCreated).toHaveBeenCalledWith(expect.objectContaining({ id: "decision-1", projectId: "project-1" }));
  });

  it("only offers currently Accepted decisions as a supersession target, and sends the chosen id", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/decisions" && init?.method === "POST") {
        const body = JSON.parse(init.body as string) as { supersedesDecisionId: string | null };
        expect(body.supersedesDecisionId).toBe("decision-accepted");
        return response({ id: "decision-2", projectId: "project-1", title: "Kies MySQL in plaats van PostgreSQL" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const onCreated = vi.fn();
    const user = userEvent.setup();
    render(
      <ProjectDecisionDialog
        projectId="project-1"
        existingDecisions={[
          { id: "decision-accepted", decisionNumber: 1, status: "Accepted", summary: "Kies PostgreSQL" },
          { id: "decision-proposed", decisionNumber: 2, status: "Proposed", summary: "Kies Redis" }
        ]}
        onCreated={onCreated}
      />
    );

    await user.click(screen.getByRole("button", { name: "Beslissing" }));
    const supersedesField = screen.getByLabelText("Vervangt beslissing (optioneel)");
    expect(screen.getByRole("option", { name: /ADR-1: Kies PostgreSQL/ })).toBeInTheDocument();
    expect(screen.queryByRole("option", { name: /ADR-2: Kies Redis/ })).not.toBeInTheDocument();

    await user.type(screen.getByLabelText("Titel"), "Kies MySQL in plaats van PostgreSQL");
    await user.type(screen.getByLabelText("Samenvatting"), "Herziene keuze na loadtest.");
    await user.selectOptions(supersedesField, "decision-accepted");
    await user.click(screen.getByRole("button", { name: "Beslissing aanmaken" }));

    expect(onCreated).toHaveBeenCalledWith(expect.objectContaining({ id: "decision-2" }));
  });
});
