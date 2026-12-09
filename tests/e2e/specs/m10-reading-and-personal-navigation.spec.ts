import AxeBuilder from "@axe-core/playwright";
import { expect, test, type APIRequestContext, type Browser, type Page } from "@playwright/test";
import { authenticatedStatePath } from "../global-setup";

/**
 * M10 end to end, desktop and mobile, with synthetic documents and two users:
 * tree reveal of a deep page, reader outline, keyboard-reachable wide content, personal
 * favourites that stay per user, content review, search context with safe marking,
 * the move-target picker and (desktop) the remembered tree width. Every state is
 * checked with axe.
 */
test.use({ storageState: authenticatedStatePath });

const run = `${Date.now().toString(36)}${Math.random().toString(36).slice(2, 6)}`;
const readerEmail = `m10-lezer-${run}@itworx.e2e`;
const readerPassword = ["m10", "lezer", "sterk", "wachtwoord"].join("-");

type Created = { id: string; title: string; eTag: string; currentRevisionNumber: number };

async function csrfHeaders(request: APIRequestContext) {
  const csrf = (await (await request.get("/api/v1/auth/csrf")).json()) as { token: string; headerName: string };
  return { [csrf.headerName]: csrf.token };
}

async function createPage(request: APIRequestContext, parentPageId: string | null, title: string, markdown: string): Promise<Created> {
  const response = await request.post("/api/v1/pages", {
    headers: await csrfHeaders(request),
    data: { parentPageId, title, documentType: "WikiPage", markdown, templateKey: null },
  });
  expect(response.ok()).toBeTruthy();
  return (await response.json()) as Created;
}

async function expectNoAxeViolations(page: Page) {
  // Full rule set, like the rest of the suite (including best practices such as "region").
  const result = await new AxeBuilder({ page }).analyze();
  expect(result.violations).toEqual([]);
}

async function readerPage(browser: Browser, baseURL: string | undefined) {
  const context = await browser.newContext({ baseURL, storageState: { cookies: [], origins: [] } });
  const page = await context.newPage();
  await page.goto("/login");
  await page.getByLabel("E-mailadres").fill(readerEmail);
  await page.getByLabel("Wachtwoord", { exact: true }).fill(readerPassword);
  await page.getByRole("button", { name: "Aanmelden" }).click();
  await expect(page.getByRole("button", { name: "Accountmenu" })).toBeVisible();
  return { context, page };
}

test.describe.serial("M10 reading, navigation, review and search", () => {
  let root: Created;
  let middle: Created;
  let deep: Created;

  test.beforeAll(async ({ request }, testInfo) => {
    const suffix = `${run}-${testInfo.project.name}`;
    root = await createPage(request, null, `M10 wortel ${suffix}`, "Wortel.");
    middle = await createPage(request, root.id, `M10 midden ${suffix}`, "Midden.");
    deep = await createPage(request, middle.id, `M10 diep ${suffix}`, [
      "## Installatie", "Eerste deel met m10zoekterm.", "",
      "## Installatie", "Tweede deel.", "",
      "### Details", "| Kolom A | Kolom B | Kolom C | Kolom D | Kolom E | Kolom F |", "|---|---|---|---|---|---|",
      "| een heel lange celwaarde | nog een lange celwaarde | derde | vierde | vijfde | zesde |", "",
      "```", "docker compose -p voorbeeld up -d --build en nog een heel lange regel code", "```",
    ].join("\n"));
    if (testInfo.project.name === "chromium-desktop") {
      const created = await request.post("/api/v1/admin/users", {
        headers: await csrfHeaders(request),
        data: { displayName: "M10 Lezer", email: readerEmail, password: readerPassword, role: "Reader" },
      });
      expect(created.ok()).toBeTruthy();
    }
  });

  test("a deep link reveals the page in the tree and offers a readable outline", async ({ page }, testInfo) => {
    await page.goto(`/knowledge/${deep.id}`);
    await expect(page.getByRole("heading", { level: 1, name: /M10 diep/ })).toBeVisible();

    const toggle = page.getByRole("button", { name: "Kennisboom", exact: true });
    const dialog = page.getByRole("dialog", { name: "Kennisboom navigatie" });
    if (testInfo.project.name.includes("mobile")) {
      await toggle.focus();
      await page.keyboard.press("Enter");
      await expect(dialog.getByRole("button", { name: "Kennisboom sluiten" })).toBeFocused();
    }
    const tree = page.getByRole("navigation", { name: "Kennisboom" });
    await expect(tree.getByRole("button", { name: /^M10 diep/ })).toHaveAttribute("aria-current", "page");
    await expect(tree.getByRole("button", { name: /M10 midden .* inklappen/ })).toHaveAttribute("aria-expanded", "true");
    if (testInfo.project.name.includes("mobile")) {
      await tree.getByRole("button", { name: `Acties voor ${deep.title}` }).click();
      await expect(dialog.getByRole("menuitem", { name: "Subpagina" })).toBeVisible();
      await page.keyboard.press("Escape");
      await expect(dialog).toBeVisible();
      await expect(dialog.getByRole("menu")).toHaveCount(0);
      await dialog.getByRole("button").last().focus();
      await page.keyboard.press("Tab");
      await expect(page.locator(".knowledge-content :focus, .product-topbar :focus")).toHaveCount(0);
      await page.keyboard.press("Escape");
      await expect(dialog).toHaveCount(0);
      await expect(toggle).toBeFocused();
      await toggle.click();
      await expect(tree.getByRole("button", { name: /M10 midden .* inklappen/ })).toHaveAttribute("aria-expanded", "true");
      await dialog.getByRole("button", { name: "Kennisboom sluiten" }).click();
    }

    // The outline sits beside the text only when the document column is wide enough;
    // otherwise (narrow desktop window or mobile) it is a collapsed disclosure.
    const wide = page.getByRole("navigation", { name: "Op deze pagina", exact: true });
    let outline = wide;
    if (!(await wide.isVisible())) {
      await page.locator("summary", { hasText: "Op deze pagina" }).click();
      outline = page.getByRole("navigation", { name: "Op deze pagina (compact)" });
    }
    const sections = outline.getByRole("link", { name: "Installatie" });
    await expect(sections).toHaveCount(2);
    await sections.nth(1).click();
    await expect(page.locator(".page-content h2").nth(1)).toBeFocused();

    await expect(page.locator(".page-content table")).toHaveAttribute("tabindex", "0");
    await expect(page.locator(".page-content pre")).toHaveAttribute("tabindex", "0");
    await expectNoAxeViolations(page);
  });

  test("favourites are personal: the reader's choice never appears for the owner", async ({ page, browser, baseURL }, testInfo) => {
    test.skip(testInfo.project.name !== "chromium-desktop", "Two-user check runs once.");
    await page.goto(`/knowledge/${deep.id}`);
    await page.getByRole("button", { name: "Aan favorieten toevoegen" }).click();
    await expect(page.getByRole("button", { name: "Uit favorieten verwijderen" })).toBeVisible();

    const reader = await readerPage(browser, baseURL);
    try {
      await reader.page.goto("/knowledge/new");
      await expect(reader.page.getByRole("heading", { name: "Kennisbank", exact: true })).toBeVisible();
      await expect(reader.page.getByRole("link", { name: "Nieuwe pagina" })).toHaveCount(0);
      await reader.page.goto(`/knowledge/${middle.id}/edit`);
      await expect(reader.page.getByRole("heading", { name: middle.title, level: 1 })).toBeVisible();
      await expect(reader.page.getByRole("button", { name: "Aan favorieten toevoegen" })).toBeEnabled();
      await reader.page.getByRole("button", { name: "Aan favorieten toevoegen" }).click();
      await expect(reader.page.getByRole("status").filter({ hasText: "Toegevoegd aan je favorieten." })).toBeVisible();
      await reader.page.goto("/knowledge");
      const readerFavourites = reader.page.locator("article", { has: reader.page.getByRole("heading", { name: "Favorieten" }) });
      await expect(readerFavourites.getByRole("button", { name: new RegExp(`^${middle.title}`) })).toBeVisible();
      await expect(readerFavourites.getByRole("button", { name: new RegExp(`^${deep.title}`) })).toHaveCount(0);
      await expectNoAxeViolations(reader.page);
    } finally {
      await reader.context.close();
    }

    await page.goto("/knowledge");
    const ownerFavourites = page.locator("article", { has: page.getByRole("heading", { name: "Favorieten" }) });
    await expect(ownerFavourites.getByRole("button", { name: new RegExp(`^${deep.title}`) })).toBeVisible();
    await expect(ownerFavourites.getByRole("button", { name: new RegExp(`^${middle.title}`) })).toHaveCount(0);
  });

  test("an editor records which revision was reviewed", async ({ page }) => {
    await page.goto(`/knowledge/${root.id}`);
    const review = page.getByRole("region", { name: "Inhoudelijke controle" });
    const confirm = review.getByRole("button", { name: /als gecontroleerd markeren/ });
    await confirm.click();
    await expect(review).toContainText("Inhoudelijk gecontroleerd door");
    await expect(review).toContainText(`(revisie ${root.currentRevisionNumber})`);
    await expectNoAxeViolations(page);
  });

  test("search results show where a document lives and mark the match", async ({ page }) => {
    await page.goto("/knowledge");
    await page.getByRole("searchbox", { name: "Zoeken in de kennisbank" }).fill("m10zoekterm");
    await page.getByRole("button", { name: "Zoeken", exact: true }).click();
    await expect(page.getByLabel("Onderdeel", { exact: true })).toHaveValue("knowledge");
    const result = page.getByRole("link", { name: /M10 diep/ }).first();
    await expect(result).toContainText(/M10 wortel .* \/ M10 midden/);
    await expect(result.locator("mark").first()).toHaveText(/m10zoekterm/i);
    await expectNoAxeViolations(page);
  });

  test("the move picker lists destinations as keyboard-operable radio buttons", async ({ page }) => {
    await page.goto(`/knowledge/${deep.id}`);
    await page.getByRole("button", { name: "Meer pagina-acties" }).click();
    await page.getByRole("menuitem", { name: "Verplaatsen" }).click();
    const dialog = page.getByRole("dialog", { name: "Pagina verplaatsen" });
    await expect(dialog.getByRole("radio").first()).toBeVisible();
    await expect(dialog.getByRole("radio", { name: /M10 diep/ })).toHaveCount(0);
    await expectNoAxeViolations(page);
    await dialog.getByRole("button", { name: "Annuleren" }).click();
  });

  test("the tree width is adjustable by keyboard and remembered", async ({ page }, testInfo) => {
    test.skip(testInfo.project.name.includes("mobile"), "The tree is a drawer on mobile.");
    await page.goto(`/knowledge/${root.id}`);
    const separator = page.getByRole("separator", { name: "Breedte kennisboom" });
    await separator.focus();
    await page.keyboard.press("Home");
    await page.keyboard.press("ArrowRight");
    await expect(separator).toHaveAttribute("aria-valuenow", "280");
    // Saved on the server after the preference debounce.
    await expect.poll(async () => (await (await page.request.get("/api/v1/me/preferences")).json()).knowledgeTreeWidth).toBe(280);
    await page.reload();
    await expect(page.getByRole("separator", { name: "Breedte kennisboom" })).toHaveAttribute("aria-valuenow", "280");
    await expectNoAxeViolations(page);
  });
});
