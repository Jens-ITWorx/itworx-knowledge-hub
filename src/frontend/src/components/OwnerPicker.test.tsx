import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { OwnerPicker } from "./OwnerPicker";

function jsonResponse(body: unknown) {
  return Promise.resolve({
    ok: true,
    status: 200,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
  });
}

describe("OwnerPicker", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("searches workspace members by name or email and selects one via the keyboard", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (typeof input === "string" && input.startsWith("/api/v1/workspace/members")) {
        return jsonResponse({
          items: [{ id: "user-1", displayName: "Jens Az", email: "jens@itworx.test" }],
        });
      }
      return jsonResponse({ items: [] });
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<OwnerPicker name="ownerId" aria-label="Eigenaar zoeken" />);

    const input = screen.getByRole("combobox", { name: "Eigenaar zoeken" });
    await user.click(input);
    await user.type(input, "Jens");

    expect(await screen.findByRole("option", { name: /Jens Az/ })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      expect.stringContaining("/api/v1/workspace/members?q=Jens"),
      expect.anything(),
    );

    await user.keyboard("{ArrowDown}{Enter}");

    expect(input).toHaveValue("Jens Az (jens@itworx.test)");
    // The hidden field is what the surrounding <form> actually submits.
    const hidden = document.querySelector('input[type="hidden"][name="ownerId"]') as HTMLInputElement;
    expect(hidden.value).toBe("user-1");
  });

  it("shows an empty state when no member matches, and clears a selection", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (typeof input === "string" && input.includes("q=geen-overeenkomst")) {
        return jsonResponse({ items: [] });
      }
      return jsonResponse({ items: [{ id: "user-1", displayName: "Jens Az", email: "jens@itworx.test" }] });
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();

    render(<OwnerPicker name="ownerId" defaultValue="user-1" aria-label="Eigenaar zoeken" />);

    expect(await screen.findByRole("button", { name: "Eigenaar wissen" })).toBeInTheDocument();

    const input = screen.getByRole("combobox", { name: "Eigenaar zoeken" });
    await user.click(input);
    await user.type(input, "geen-overeenkomst");

    expect(await screen.findByText("Geen gebruikers gevonden.")).toBeInTheDocument();

    await user.keyboard("{Escape}");
    await user.click(screen.getByRole("button", { name: "Eigenaar wissen" }));

    const hidden = document.querySelector('input[type="hidden"][name="ownerId"]') as HTMLInputElement;
    expect(hidden.value).toBe("");
  });

  it("resolves an already-set owner ID to a human-readable label instead of showing the raw GUID", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() =>
        jsonResponse({ items: [{ id: "user-2", displayName: "Tweede Beheerder", email: "tweede@itworx.test" }] }),
      ),
    );

    render(<OwnerPicker name="ownerId" defaultValue="user-2" aria-label="Eigenaar zoeken" />);

    const input = await screen.findByRole("combobox", { name: "Eigenaar zoeken" });
    expect(input).toHaveValue("Tweede Beheerder (tweede@itworx.test)");
  });

  it("is fully disabled when the disabled prop is set", () => {
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => jsonResponse({ items: [] })));

    render(<OwnerPicker name="ownerId" disabled aria-label="Eigenaar zoeken" />);

    expect(screen.getByRole("combobox", { name: "Eigenaar zoeken" })).toBeDisabled();
  });
});
