import AxeBuilder from "@axe-core/playwright";
import { expect, test, type Page } from "@playwright/test";
import { authenticatedStatePath } from "../global-setup";

/**
 * M13 screens, desktop and mobile. The e2e stack has no Gitea, so the configured
 * state and a mirrored page's origin are served by route interception; the sync itself
 * is covered by the PostgreSQL-backed GitDocumentSyncTests. Every state passes axe.
 */
test.use({ storageState: authenticatedStatePath });

async function expectNoAxeViolations(page: Page) {
  const result = await new AxeBuilder({ page }).analyze();
  expect(result.violations).toEqual([]);
}

test("Beheer → Integraties explains an unconfigured Gitea", async ({ page }) => {
  await page.goto("/admin/integrations");
  const section = page.getByRole("region", { name: /Gitea-documenten/ });
  await expect(section).toBeVisible();
  await expect(section.getByText(/Gitea is nog niet geconfigureerd/)).toBeVisible();
  await expectNoAxeViolations(page);
});

test("a configured source shows its status and conflicts are resolvable with the keyboard", async ({ page }) => {
  let resolved = false;
  await page.route("**/api/v1/admin/git-sources", (route) => route.fulfill({ json: {
    configured: true, intervalHours: 6, items: [{
      id: "s1", repository: "Jens/handleidingen", branch: null, includePaths: ["README.md", "docs/**/*.md"], enabled: true, rootPageId: null,
      lastStatus: "Partial", lastErrorCode: null, lastSyncedAt: "2026-10-27T08:00:00Z", lastCommitSha: "0123456789abcdef0123456789abcdef01234567",
      lastBranch: "main", lastCounts: { created: 2, updated: 0, unchanged: 3, conflicts: 1, removed: 0, skipped: 0 }, openIssues: 1, eTag: "2"
    }]
  } }));
  await page.route("**/api/v1/admin/git-sources/s1/issues", (route) => route.fulfill({ json: { items: [
    { pageId: "00000000-0000-0000-0000-000000000001", title: "Back-up", path: "docs/back-up.md", state: resolved ? "AcceptSource" : "Conflict", updatedAt: "2026-10-27T08:00:00Z" }
  ] } }));
  await page.route("**/api/v1/admin/git-sources/s1/documents/*/resolve", (route) => { resolved = true; return route.fulfill({ status: 204 }); });

  await page.goto("/admin/integrations");
  const section = page.getByRole("region", { name: /Gitea-documenten/ });
  await expect(section.getByText("Jens/handleidingen")).toBeVisible();
  await section.getByRole("button", { name: "1 conflict" }).focus();
  await page.keyboard.press("Enter");
  await expect(section.getByRole("link", { name: "Back-up" })).toBeVisible();
  await expectNoAxeViolations(page);

  await section.getByRole("button", { name: "Gitea-versie overnemen" }).focus();
  await page.keyboard.press("Enter");
  await expect(section.getByText("De Gitea-versie wordt bij de volgende synchronisatie overgenomen.")).toBeVisible();
  expect(resolved).toBe(true);
});

test("a mirrored page shows where it comes from", async ({ page }) => {
  const response = await page.request.post("/api/v1/pages", {
    headers: await (async () => {
      const csrf = (await (await page.request.get("/api/v1/auth/csrf")).json()) as { token: string; headerName: string };
      return { [csrf.headerName]: csrf.token };
    })(),
    data: { parentPageId: null, title: `M13 herkomst ${Date.now().toString(36)}`, documentType: "Reference", markdown: "Inhoud.", templateKey: null },
  });
  expect(response.ok()).toBeTruthy();
  const created = (await response.json()) as { id: string; slug: string };
  await page.route(`**/api/v1/pages/${created.id}`, async (route) => {
    const original = await route.fetch();
    const body = await original.json();
    await route.fulfill({ response: original, json: { ...body, origin: {
      kind: "gitea", repository: "Jens/handleidingen", path: "docs/back-up.md", commitSha: "0123456789abcdef0123456789abcdef01234567",
      state: "Synced", webUrl: "https://gitea.example.com/Jens/handleidingen/src/commit/0123456/docs/back-up.md"
    } } });
  });

  await page.goto(`/knowledge/${created.id}/${created.slug}`);
  const banner = page.getByRole("complementary", { name: "Herkomst van deze pagina" });
  await expect(banner).toContainText("docs/back-up.md");
  await expect(banner.getByRole("link", { name: "Bekijk in Gitea" })).toBeVisible();
  await expectNoAxeViolations(page);
});
