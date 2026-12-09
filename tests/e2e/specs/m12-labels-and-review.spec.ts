import AxeBuilder from "@axe-core/playwright";
import { expect, test, type APIRequestContext, type Page } from "@playwright/test";
import { authenticatedStatePath } from "../global-setup";

/**
 * M12 end to end against the real backend, desktop and mobile: rename a label after a
 * preview, undo it, and find pages in the review overview. Every state is checked with
 * axe and operated with the keyboard.
 */
test.use({ storageState: authenticatedStatePath });

async function csrfHeaders(request: APIRequestContext) {
  const csrf = (await (await request.get("/api/v1/auth/csrf")).json()) as { token: string; headerName: string };
  return { [csrf.headerName]: csrf.token };
}

async function createPage(request: APIRequestContext, title: string, tags: string[]) {
  const response = await request.post("/api/v1/pages", {
    headers: await csrfHeaders(request),
    data: { parentPageId: null, title, documentType: "WikiPage", markdown: `Inhoud van ${title}.`, templateKey: null, tags },
  });
  expect(response.ok()).toBeTruthy();
  return (await response.json()) as { id: string; slug: string; tags: string[] };
}

async function expectNoAxeViolations(page: Page) {
  const result = await new AxeBuilder({ page }).analyze();
  expect(result.violations).toEqual([]);
}

test("labels are renamed after a preview and the change can be undone", async ({ page }, testInfo) => {
  const run = `${testInfo.project.name.replace(/[^a-z]/gi, "")}${Date.now().toString(36)}`;
  const oldLabel = `m12oud${run}`;
  const newLabel = `M12Nieuw${run}`;
  const first = await createPage(page.request, `M12 een ${run}`, [oldLabel]);
  await createPage(page.request, `M12 twee ${run}`, [oldLabel.toUpperCase()]);

  await page.goto("/knowledge/labels");
  await page.getByLabel("Labels filteren").fill(oldLabel);
  await expect(page.getByRole("rowheader", { name: oldLabel, exact: false })).toBeVisible();
  await expectNoAxeViolations(page);

  await page.getByRole("button", { name: new RegExp(`${oldLabel} hernoemen`, "i") }).focus();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("heading", { name: "Label hernoemen" })).toBeFocused();
  const input = page.getByLabel("Nieuw label");
  await input.fill("");
  await input.pressSequentially(newLabel);
  await expect(input).toHaveValue(newLabel);
  await page.getByRole("button", { name: "Voorbeeld bekijken" }).click();
  await expect(page.getByText("2 pagina's", { exact: true })).toBeVisible();
  await expectNoAxeViolations(page);

  await page.getByRole("button", { name: "Bevestigen" }).click();
  await expect(page.getByRole("status")).toContainText("2 pagina's aangepast");
  const afterRename = await (await page.request.get(`/api/v1/pages/${first.id}`)).json() as { tags: string[] };
  expect(afterRename.tags).toEqual([newLabel]);

  await page.getByRole("status").getByRole("button", { name: "Ongedaan maken" }).click();
  await expect(page.getByRole("status")).toContainText("Ongedaan gemaakt op 2 pagina's");
  const afterUndo = await (await page.request.get(`/api/v1/pages/${first.id}`)).json() as { tags: string[] };
  expect(afterUndo.tags).toEqual([oldLabel]);
  await expectNoAxeViolations(page);
});

test("the review overview lists unreviewed pages and links to them", async ({ page }, testInfo) => {
  const run = `${testInfo.project.name.replace(/[^a-z]/gi, "")}${Date.now().toString(36)}`;
  const created = await createPage(page.request, `M12 nakijken ${run}`, []);

  await page.goto("/knowledge");
  await page.getByRole("navigation", { name: "Kennisbankoverzichten" }).getByRole("link", { name: "Herziening" }).click();
  await expect(page.getByRole("heading", { name: "Herziening", level: 1 })).toBeVisible();
  await expectNoAxeViolations(page);

  await page.getByRole("button", { name: /Nooit nagekeken/ }).focus();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("button", { name: /Nooit nagekeken/ })).toHaveAttribute("aria-pressed", "true");
  const link = page.getByRole("link", { name: `M12 nakijken ${run}` });
  await expect(link).toBeVisible();
  await expectNoAxeViolations(page);

  await link.click();
  await expect(page).toHaveURL(new RegExp(`/knowledge/${created.id}`));
});
