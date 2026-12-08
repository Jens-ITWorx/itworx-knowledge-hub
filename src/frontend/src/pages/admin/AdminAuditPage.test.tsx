import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QueryProvider } from "../../query/QueryProvider";
import { MemoryRouter } from "react-router";
import AdminAuditPage from "./AdminAuditPage";
import { requestUrl } from "../../test-utils/request";

describe("AdminAuditPage", () => {
  afterEach(() => vi.unstubAllGlobals());

  it("reads the administrator audit endpoint, filters events, and follows its cursor", async () => {
    const fetchMock = vi.fn((input: RequestInfo | URL) => {
      const url = requestUrl(input);
      if (url === "/api/v1/admin/audit-log?limit=100") return jsonResponse({ items: [auditItem(10, "User", "page.created", "page"), auditItem(9, "ServiceAccount", "token.revoked", "service-token")], nextCursor: 9 });
      if (url === "/api/v1/admin/audit-log?limit=100&before=9") return jsonResponse({ items: [auditItem(8, "System", "cleanup.completed", "system")], nextCursor: null });
      throw new Error(`Unexpected request: ${url}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<QueryProvider><MemoryRouter><AdminAuditPage /></MemoryRouter></QueryProvider>);

    expect(await screen.findByText("Pagina Herstel bijgewerkt")).toBeInTheDocument();
    expect(screen.getByText("correlation-10")).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Doel openen: page" })).toHaveAttribute("href", "/knowledge/page-1");
    await user.selectOptions(screen.getByLabelText("Actortype"), "ServiceAccount");
    expect(screen.queryByText("Pagina Herstel bijgewerkt")).not.toBeInTheDocument();
    expect(screen.getByText("service-token token.revoked")).toBeInTheDocument();
    await user.selectOptions(screen.getByLabelText("Actortype"), "all");
    await user.click(screen.getByRole("button", { name: "Oudere gebeurtenissen" }));
    expect(await screen.findByText("system cleanup.completed")).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith("/api/v1/admin/audit-log?limit=100&before=9", expect.anything());
    expect(fetchMock).not.toHaveBeenCalledWith("/api/v1/activity", expect.anything());
  });
});

function auditItem(id: number, actorKind: string, action: string, targetType: string) {
  return { id, actorKind, actorId: `actor-${id}`, source: targetType, action, targetType, targetId: "page-1", summary: `${targetType === "page" ? "Pagina Herstel bijgewerkt" : `${targetType} ${action}`}`, occurredAt: "2026-10-02T10:00:00Z", correlationId: `correlation-${id}` };
}
function jsonResponse(body: unknown) { return new Response(JSON.stringify(body), { status: 200, headers: { "Content-Type": "application/json" } }); }
