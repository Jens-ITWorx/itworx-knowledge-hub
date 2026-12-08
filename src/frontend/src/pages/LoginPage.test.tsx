import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { LoginPage } from "./LoginPage";
import { SessionProvider } from "../auth/SessionContext";

function renderLoginPage(recoveryStatus = 200) {
  const fetchMock = vi.fn().mockImplementation((input: RequestInfo | URL) => {
      const url = typeof input === "string" ? input : input instanceof URL ? input.href : input.url;
      if (url.endsWith("/api/v1/auth/session")) {
        return Promise.resolve({
          ok: true,
          status: 200,
          headers: new Headers({ "content-type": "application/json" }),
          json: () =>
            Promise.resolve({
              authenticated: false,
              setupRequired: false,
              userId: null,
              displayName: null,
              email: null,
              workspaceId: null,
              role: null
            })
        });
      }
      if (url.endsWith("/api/v1/auth/csrf")) {
        return Promise.resolve({
          ok: true,
          status: 200,
          headers: new Headers({ "content-type": "application/json" }),
          json: () => Promise.resolve({ token: "test-token", headerName: "X-CSRF-Token" })
        });
      }
      if (url.endsWith("/api/v1/auth/login")) {
        return Promise.resolve({
          ok: false,
          status: 401,
          headers: new Headers({ "content-type": "application/problem+json" }),
          json: () =>
            Promise.resolve({
              title: "Aanmelden mislukt.",
              detail: "E-mailadres of wachtwoord is onjuist.",
              status: 401
            })
        });
      }
      if (url.endsWith("/api/v1/auth/recovery/redeem")) {
        const body = { title: "Herstel", status: recoveryStatus };
        return Promise.resolve({
          ok: recoveryStatus < 400,
          status: recoveryStatus,
          headers: new Headers({ "content-type": "application/problem+json" }),
          // `mutate()` reads the body with `text()`, never `json()`.
          text: () => Promise.resolve(JSON.stringify(body)),
          json: () => Promise.resolve(body)
        });
      }
      throw new Error(`Unexpected fetch: ${url}`);
    });
  vi.stubGlobal("fetch", fetchMock);

  render(
    <SessionProvider>
      <LoginPage />
    </SessionProvider>
  );
  return fetchMock;
}

describe("LoginPage", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it("shows a generic error message after a failed login attempt", async () => {
    renderLoginPage();
    const user = userEvent.setup();

    await user.type(await screen.findByLabelText("E-mailadres"), "iemand@itworx.test");
    await user.type(screen.getByLabelText("Wachtwoord"), "wrong-password");
    await user.click(screen.getByRole("button", { name: "Aanmelden" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "E-mailadres of wachtwoord is onjuist."
    );
  });

  it("lets the user reveal and hide the entered password without changing its value", async () => {
    renderLoginPage();
    const user = userEvent.setup();
    const password = await screen.findByLabelText("Wachtwoord");

    await user.type(password, "correct-horse-battery-staple");
    expect(password).toHaveAttribute("type", "password");

    await user.click(screen.getByRole("button", { name: "Wachtwoord tonen" }));
    expect(password).toHaveAttribute("type", "text");
    expect(password).toHaveValue("correct-horse-battery-staple");

    await user.click(screen.getByRole("button", { name: "Wachtwoord verbergen" }));
    expect(password).toHaveAttribute("type", "password");
  });

  it("warns about Caps Lock while it is on, and stops warning once it is off", async () => {
    renderLoginPage();
    const user = userEvent.setup();
    const password = await screen.findByLabelText("Wachtwoord");

    await user.click(password);
    expect(screen.queryByText("Caps Lock staat aan.")).toBeNull();

    await user.keyboard("{CapsLock}a");
    expect(await screen.findByText("Caps Lock staat aan.")).toBeInTheDocument();

    await user.keyboard("{CapsLock}b");
    await waitFor(() => expect(screen.queryByText("Caps Lock staat aan.")).toBeNull());
  });

  it("redeems an operator-issued recovery code and returns the user to sign-in", async () => {
    const fetchMock = renderLoginPage();
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Gebruik een herstelcode" }));
    expect(screen.getByRole("heading", { name: "Herstelcode gebruiken" })).toBeInTheDocument();

    await user.type(screen.getByLabelText("Herstelcode"), "herstel-code-123");
    await user.type(screen.getByLabelText("Nieuw wachtwoord"), "een-lang-genoeg-wachtwoord");
    await user.type(screen.getByLabelText("Nieuw wachtwoord herhalen"), "een-lang-genoeg-wachtwoord");
    await user.click(screen.getByRole("button", { name: "Wachtwoord instellen" }));

    expect(await screen.findByRole("status")).toHaveTextContent(
      "Het wachtwoord is ingesteld. Meld u aan met het nieuwe wachtwoord."
    );
    expect(screen.getByRole("heading", { name: "Aanmelden" })).toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledWith(
      "/api/v1/auth/recovery/redeem",
      expect.objectContaining({ method: "POST" })
    );
  });

  it("never sends a mismatched or too-short new password to the server", async () => {
    const fetchMock = renderLoginPage();
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Gebruik een herstelcode" }));
    await user.type(screen.getByLabelText("Herstelcode"), "herstel-code-123");
    await user.type(screen.getByLabelText("Nieuw wachtwoord"), "een-lang-genoeg-wachtwoord");
    await user.type(screen.getByLabelText("Nieuw wachtwoord herhalen"), "iets-anders-getypt");
    await user.click(screen.getByRole("button", { name: "Wachtwoord instellen" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("De twee wachtwoorden zijn niet gelijk.");

    await user.clear(screen.getByLabelText("Nieuw wachtwoord"));
    await user.clear(screen.getByLabelText("Nieuw wachtwoord herhalen"));
    await user.type(screen.getByLabelText("Nieuw wachtwoord"), "kort");
    await user.type(screen.getByLabelText("Nieuw wachtwoord herhalen"), "kort");
    await user.click(screen.getByRole("button", { name: "Wachtwoord instellen" }));

    expect(await screen.findByRole("alert")).toHaveTextContent("minstens 12 tekens");
    expect(
      fetchMock.mock.calls.map(([url]) => String(url)).some((url) => url.includes("recovery/redeem")),
    ).toBe(false);
  });

  it("explains an expired or already-used recovery code without blaming the password", async () => {
    renderLoginPage(400);
    const user = userEvent.setup();

    await user.click(await screen.findByRole("button", { name: "Gebruik een herstelcode" }));
    await user.type(screen.getByLabelText("Herstelcode"), "verlopen-code");
    await user.type(screen.getByLabelText("Nieuw wachtwoord"), "een-lang-genoeg-wachtwoord");
    await user.type(screen.getByLabelText("Nieuw wachtwoord herhalen"), "een-lang-genoeg-wachtwoord");
    await user.click(screen.getByRole("button", { name: "Wachtwoord instellen" }));

    expect(await screen.findByRole("alert")).toHaveTextContent(
      "De herstelcode is ongeldig of verlopen. Vraag een beheerder om een nieuwe."
    );
  });
});
