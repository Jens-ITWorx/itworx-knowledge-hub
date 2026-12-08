import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { resetCsrfCache } from "../api/client";
import { ServiceOverrideManager } from "./ServiceOverrideManager";

function response(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(status === 204 ? "" : JSON.stringify(body)),
  });
}

const catalogResponse = {
  targetKind: "Service",
  fields: [
    { fieldName: "detectedName", displayLabel: "Gedetecteerde naam", valueKind: "Text", maxStringLength: 300, allowedEnumValues: null },
    { fieldName: "health", displayLabel: "Healthstatus", valueKind: "Enum", maxStringLength: 0, allowedEnumValues: ["Unknown", "Healthy", "Degraded", "Unhealthy", "Stopped"] },
  ],
};

describe("ServiceOverrideManager", () => {
  afterEach(() => {
    resetCsrfCache();
    vi.unstubAllGlobals();
  });

  it("fetches the server-authoritative override field catalog rather than a hardcoded list", async () => {
    const fetchMock = vi.fn().mockImplementation((input: string) => {
      if (input === "/api/v1/infrastructure/overrides/catalog?targetKind=Service") return response(catalogResponse);
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    render(<ServiceOverrideManager serviceId="service-1" overrides={[]} onChanged={vi.fn()} />);

    await screen.findByRole("button", { name: /Override toevoegen/ });
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/infrastructure/overrides/catalog?targetKind=Service",
      expect.objectContaining({ credentials: "same-origin" })
    );
  });

  it("creates a reasoned override for a text field without changing the source fact", async () => {
    const onChanged = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/infrastructure/overrides/catalog?targetKind=Service") return response(catalogResponse);
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/infrastructure/services/service-1/overrides") {
        expect(init?.method).toBe("POST");
        expect(JSON.parse(init?.body as string)).toEqual({ fieldName: "detectedName", value: "itworx-knowledge-hub", reason: "Automatische naam was onduidelijk" });
        return response({ id: "override-1" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(<ServiceOverrideManager serviceId="service-1" overrides={[]} onChanged={onChanged} />);

    await user.click(await screen.findByRole("button", { name: /Override toevoegen/ }));
    await user.selectOptions(screen.getByLabelText("Fact"), "detectedName");
    await user.type(screen.getByLabelText("Gecorrigeerde waarde"), "itworx-knowledge-hub");
    await user.type(screen.getByLabelText("Reden"), "Automatische naam was onduidelijk");
    await user.click(screen.getByRole("button", { name: "Override opslaan" }));

    expect(onChanged).toHaveBeenCalledOnce();
  });

  it("renders an enum-typed field's value picker as a select of only the allowed values, never free text", async () => {
    const onChanged = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/infrastructure/overrides/catalog?targetKind=Service") return response(catalogResponse);
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/infrastructure/services/service-1/overrides") {
        expect(JSON.parse(init?.body as string)).toEqual({ fieldName: "health", value: "Degraded", reason: "Healthcheck gevalideerd" });
        return response({ id: "override-2" });
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(<ServiceOverrideManager serviceId="service-1" overrides={[]} onChanged={onChanged} />);

    await user.click(await screen.findByRole("button", { name: /Override toevoegen/ }));
    await user.selectOptions(screen.getByLabelText("Fact"), "health");
    const valueSelect = screen.getByLabelText("Gecorrigeerde waarde");
    expect(valueSelect.tagName).toBe("SELECT");
    await user.selectOptions(valueSelect, "Degraded");
    await user.type(screen.getByLabelText("Reden"), "Healthcheck gevalideerd");
    await user.click(screen.getByRole("button", { name: "Override opslaan" }));

    expect(onChanged).toHaveBeenCalledOnce();
  });

  it("removes an override through the explicit accessible action", async () => {
    const onChanged = vi.fn();
    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input === "/api/v1/infrastructure/overrides/catalog?targetKind=Service") return response(catalogResponse);
      if (input === "/api/v1/auth/csrf") return response({ token: "csrf", headerName: "X-CSRF-Token" });
      if (input === "/api/v1/infrastructure/overrides/override-1") {
        expect(init?.method).toBe("DELETE");
        return response(undefined, 204);
      }
      throw new Error(`Unexpected fetch: ${input}`);
    });
    vi.stubGlobal("fetch", fetchMock);
    const user = userEvent.setup();
    render(<ServiceOverrideManager serviceId="service-1" overrides={[{ id: "override-1", fieldName: "health", value: "Healthy", reason: "Gecontroleerd", createdBy: "user-1", updatedAt: "2026-08-02T00:00:00Z" }]} onChanged={onChanged} />);

    await user.click(await screen.findByRole("button", { name: "Override voor health verwijderen" }));

    expect(onChanged).toHaveBeenCalledOnce();
  });
});
