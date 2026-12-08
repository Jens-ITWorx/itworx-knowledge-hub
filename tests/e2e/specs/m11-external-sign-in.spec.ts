import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { OWNER_EMAIL, OWNER_PASSWORD } from "./support/credentials";
import { expectAuthenticatedShell } from "./support/v2";

/**
 * M11 (ADR-043). The e2e stack has no Authentik, so the provider list and link state
 * are served by route interception. The real provider round trip is covered by the
 * PostgreSQL-backed ExternalLoginTests; this spec covers what people see and use.
 */
const provider = { id: "oidc", displayName: "Authentik", loginUrl: "/api/v1/auth/external/oidc/login" };

async function offerProvider(page: Page) {
  await page.route("**/api/v1/auth/external/providers", (route) =>
    route.fulfill({ json: { providers: [provider] } }));
}

test.describe("M11 external sign-in", () => {
  test("the sign-in screen offers Authentik next to the password form and explains failures", async ({ page }) => {
    await offerProvider(page);
    await page.goto("/?extern=niet-gekoppeld");

    const link = page.getByRole("link", { name: "Aanmelden met Authentik" });
    await expect(link).toBeVisible();
    await expect(link).toHaveAttribute("href", "/api/v1/auth/external/oidc/login?returnUrl=%2F");
    await expect(page.getByRole("alert")).toContainText("nog niet gekoppeld");
    await expect(page).toHaveURL(/\/$/);
    await expect(page.getByLabel("E-mailadres")).toBeVisible();

    // Reachable with the keyboard before the e-mail field.
    await page.keyboard.press("Tab");
    for (let step = 0; step < 6 && !(await link.evaluate((element) => element === document.activeElement)); step++) {
      await page.keyboard.press("Tab");
    }
    await expect(link).toBeFocused();

    const accessibility = await new AxeBuilder({ page }).analyze();
    expect(accessibility.violations).toEqual([]);
  });

  test("Instellingen shows the link state with keyboard-operable link and unlink actions", async ({ page }) => {
    let linked = true;
    await page.route("**/api/v1/me/external-logins", (route) =>
      route.fulfill({ json: { items: [{ provider: "oidc", displayName: "Authentik", linked }] } }));
    await page.route("**/api/v1/me/external-logins/oidc", (route) => {
      if (route.request().method() !== "DELETE") return route.fallback();
      linked = false;
      return route.fulfill({ status: 204 });
    });

    await page.goto("/");
    await page.getByLabel("E-mailadres").fill(OWNER_EMAIL);
    await page.getByLabel("Wachtwoord", { exact: true }).fill(OWNER_PASSWORD);
    await page.getByRole("button", { name: "Aanmelden" }).click();
    await expectAuthenticatedShell(page);

    await page.goto("/settings?koppeling=gelukt");
    const section = page.getByRole("region", { name: "Externe aanmelding" });
    await expect(section).toBeVisible();
    await expect(section.getByText("De koppeling is ingesteld")).toBeVisible();
    await expect(section.getByText("Gekoppeld", { exact: true })).toBeVisible();

    const accessibility = await new AxeBuilder({ page }).include(".settings-page").analyze();
    expect(accessibility.violations).toEqual([]);

    await section.getByRole("button", { name: "Ontkoppelen" }).focus();
    await page.keyboard.press("Enter");
    await section.getByRole("button", { name: "Ja, ontkoppelen" }).focus();
    await page.keyboard.press("Enter");

    await expect(section.getByText("De koppeling met Authentik is verwijderd")).toBeVisible();
    await expect(section.getByRole("button", { name: "Koppelen met Authentik" })).toBeVisible();
  });
});
