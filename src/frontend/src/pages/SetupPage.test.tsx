import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { SetupPage } from "./SetupPage";
import { SessionProvider } from "../auth/SessionContext";

function renderSetupPage() {
  vi.stubGlobal(
    "fetch",
    vi.fn().mockResolvedValue({
      ok: true,
      status: 200,
      headers: new Headers({ "content-type": "application/json" }),
      json: () =>
        Promise.resolve({
          authenticated: false,
          setupRequired: true,
          userId: null,
          displayName: null,
          email: null,
          workspaceId: null,
          role: null
        })
    })
  );

  render(
    <SessionProvider>
      <SetupPage />
    </SessionProvider>
  );
}

describe("SetupPage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("blocks submission client-side when the password confirmation does not match", async () => {
    renderSetupPage();
    const user = userEvent.setup();


    await user.type(screen.getByLabelText("Naam van de eigenaar"), "Testpersoon");
    await user.type(screen.getByLabelText("E-mailadres"), "eigenaar@itworx.test");
    await user.type(screen.getByLabelText("Wachtwoord"), "correct-horse-battery-staple");
    await user.type(screen.getByLabelText("Bevestig wachtwoord"), "different-password-value");
    await user.click(screen.getByRole("button", { name: "Installatie voltooien" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "De wachtwoorden komen niet overeen."
    );
  });
});
