import { useEffect, useId, useState } from "react";
import { apiGet, apiPatch, apiPost, apiPut, ApiError, ifMatchHeader } from "../api/client";
import type { PageChildrenResponse, PageDetail } from "../api/knowledgeTypes";
import type {
  AdminUser,
  BackupListResponse,
  BackupSummary,
  CreatedServiceAccountToken,
  IssueRecoveryTokenResponse,
  ServiceAccountListResponse,
  ServiceAccountSummary,
  TrashPurgeResponse
} from "../api/adminTypes";
import { InventoryReviewPanel } from "../components/InventoryReviewPanel";
import { LeafWikiImportPanel } from "../components/LeafWikiImportPanel";
import type { ImportCuratedInventoryResponse } from "../api/infrastructureTypes";
import { copyText } from "../lib/clipboard";

const IMPORT_SCOPES = ["pages:read", "pages:write", "attachments:read", "attachments:write"];
const KNOWLEDGE_INTAKE_SCOPES = ["knowledge:search", "pages:read", "projects:read", "ingestion:write"];
const KNOWLEDGE_READER_SCOPES = ["knowledge:search", "pages:read"];
const PAGE_ID_PATTERN = /^[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}$/i;
const COURSE_TAG_PATTERN = /^[a-z0-9][a-z0-9-]{1,63}$/;
const MAX_COURSE_TAG_PAGES = 1_000;
const MAX_PAGE_TAG_COUNT = 25;

type CourseTagPreviewPage = Pick<PageDetail, "id" | "parentPageId" | "title" | "tags">;
type CourseTagPreview = { rootId: string; tag: string; pages: CourseTagPreviewPage[] };

function hasCourseTag(page: Pick<PageDetail, "tags">, tag: string) {
  return page.tags.some((existing) => existing.toLowerCase() === tag);
}

async function scanCourseSubtree(rootId: string, onProgress: (count: number) => void): Promise<CourseTagPreviewPage[]> {
  const queue = [rootId];
  const scheduled = new Set(queue);
  const visited = new Set<string>();
  const pages: CourseTagPreviewPage[] = [];

  while (queue.length > 0) {
    const pageId = queue.shift()!;
    if (visited.has(pageId)) continue;
    if (visited.size >= MAX_COURSE_TAG_PAGES) {
      throw new Error(`De paginastructuur bevat meer dan ${MAX_COURSE_TAG_PAGES} pagina's. Kies een kleinere hoofdpagina.`);
    }
    visited.add(pageId);

    const page = await apiGet<PageDetail>(`/api/v1/pages/${pageId}`);
    if (page.trashedAt) {
      if (pageId === rootId) throw new Error("De gekozen hoofdpagina staat in de prullenbak.");
      continue;
    }
    pages.push({ id: page.id, parentPageId: page.parentPageId, title: page.title, tags: page.tags });
    if (pages.length % 10 === 0) onProgress(pages.length);

    let cursor: string | null = null;
    const seenCursors = new Set<string>();
    do {
      const params = new URLSearchParams({ limit: "100" });
      if (cursor) params.set("cursor", cursor);
      const children: PageChildrenResponse = await apiGet(
        `/api/v1/pages/${pageId}/children?${params.toString()}`
      );
      for (const child of children.items) {
        if (!scheduled.has(child.id)) {
          scheduled.add(child.id);
          queue.push(child.id);
        }
      }
      cursor = children.nextCursor;
      if (cursor && seenCursors.has(cursor)) {
        throw new Error("De kindpagina herhaalde een cursor. De scan is gestopt zonder pagina's te wijzigen.");
      }
      if (cursor) seenCursors.add(cursor);
    } while (cursor);
  }

  return pages;
}

// Infrastructure/project/runbook automation (e.g. curated inventory sync, project
// dossiers, runbook publishing) needs a distinct, still-minimal scope set from the
// page/attachment import preset above — neither preset alone covers every
// automation use case, and a service account can never mint or escalate its own
// broader token (ServiceAccountsEndpoints.cs), so every real scope combination an
// operator needs must be selectable here up front.
const AUTOMATION_SCOPES = [
  "infrastructure:read", "infrastructure:write",
  "projects:read", "projects:write", "project-updates:append",
  "runbooks:read", "runbooks:write"
];

// A real, one-time LeafWiki migration is a distinct, higher-stakes operation
// (reads an operator-mounted server directory and mutates the whole page tree) —
// deliberately its own narrow preset rather than folded into AUTOMATION_SCOPES, so
// a token minted for everyday infra/project publishing is never also able to
// trigger a migration.
const MIGRATION_SCOPES = ["imports:read", "imports:execute"];

function formatDate(value: string | null) {
  return value ? new Intl.DateTimeFormat("nl-BE", { dateStyle: "medium", timeStyle: "short" }).format(new Date(value)) : "Nog niet";
}

const STALE_TOKEN_DAYS = 30;

/** Rotation hint for one active token (V2-R5, docs/adr/ADR-029-v2-r5-final-hardening.md
 * — "beheeroverzicht" for active/never-used/stale tokens). Purely informational: never
 * auto-revokes anything, only flags a token an operator should probably review. */
function tokenRotationHint(token: { createdAt: string; lastUsedAt: string | null }): string | null {
  const referenceDate = token.lastUsedAt ? new Date(token.lastUsedAt) : new Date(token.createdAt);
  const daysSinceReference = (Date.now() - referenceDate.getTime()) / (1000 * 60 * 60 * 24);
  if (!token.lastUsedAt && daysSinceReference > STALE_TOKEN_DAYS) {
    return "Nooit gebruikt sinds aanmaak — controleer of dit token nog nodig is.";
  }
  if (token.lastUsedAt && daysSinceReference > STALE_TOKEN_DAYS) {
    return `Niet meer gebruikt sinds ${formatDate(token.lastUsedAt)} — overweeg rotatie of intrekking.`;
  }
  return null;
}

function formValue(formData: FormData, name: string) {
  const value = formData.get(name);
  return typeof value === "string" ? value : "";
}

function formatBytes(value: number) {
  if (value < 1024) return `${value} B`;
  if (value < 1024 * 1024) return `${(value / 1024).toFixed(1)} KB`;
  return `${(value / (1024 * 1024)).toFixed(1)} MB`;
}

function readTextFile(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(typeof reader.result === "string" ? reader.result : "");
    reader.onerror = () => reject(reader.error ?? new Error("Het bestand kon niet worden gelezen."));
    reader.readAsText(file);
  });
}

export function AdminPage() {
  const [users, setUsers] = useState<AdminUser[]>([]);
  const [backups, setBackups] = useState<BackupSummary[]>([]);
  const [serviceAccounts, setServiceAccounts] = useState<ServiceAccountSummary[]>([]);
  const [createdToken, setCreatedToken] = useState<CreatedServiceAccountToken | null>(null);
  const [creatingServiceAccount, setCreatingServiceAccount] = useState(false);
  const [scanningCoursePages, setScanningCoursePages] = useState(false);
  const [taggingCoursePages, setTaggingCoursePages] = useState(false);
  const [courseRootId, setCourseRootId] = useState("");
  const [courseTag, setCourseTag] = useState("");
  const [courseTagPreview, setCourseTagPreview] = useState<CourseTagPreview | null>(null);
  const [confirmedCourseTag, setConfirmedCourseTag] = useState(false);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [creatingUser, setCreatingUser] = useState(false);
  const [inventoryFile, setInventoryFile] = useState<File | null>(null);
  const [importingInventory, setImportingInventory] = useState(false);
  const [inventoryRefreshVersion, setInventoryRefreshVersion] = useState(0);
  const [issuedRecoveryToken, setIssuedRecoveryToken] = useState<{ userEmail: string; token: string; expiresAt: string } | null>(null);
  const [issuingRecoveryTokenFor, setIssuingRecoveryTokenFor] = useState<string | null>(null);
  const [purgingTrash, setPurgingTrash] = useState(false);
  const userFormId = useId();
  const courseTagFormId = useId();

  async function load() {
    setLoading(true);
    setError(null);
    try {
      const [userResponse, backupResponse, serviceAccountResponse] = await Promise.all([
        apiGet<AdminUser[]>("/api/v1/admin/users"),
        apiGet<BackupListResponse>("/api/v1/admin/backups"),
        apiGet<ServiceAccountListResponse>("/api/v1/service-accounts")
      ]);
      setUsers(userResponse);
      setBackups(backupResponse.items);
      setServiceAccounts(serviceAccountResponse.items);
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Beheergegevens konden niet worden geladen.");
    } finally {
      setLoading(false);
    }
  }


  useEffect(() => {
    let cancelled = false;
    Promise.all([
      apiGet<AdminUser[]>("/api/v1/admin/users"),
      apiGet<BackupListResponse>("/api/v1/admin/backups"),
      apiGet<ServiceAccountListResponse>("/api/v1/service-accounts")
    ])
      .then(([userResponse, backupResponse, serviceAccountResponse]) => {
        if (!cancelled) {
          setUsers(userResponse);
          setBackups(backupResponse.items);
          setServiceAccounts(serviceAccountResponse.items);
        }
      })
      .catch((caught) => {
        if (!cancelled) setError(caught instanceof ApiError ? caught.message : "Beheergegevens konden niet worden geladen.");
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => { cancelled = true; };
  }, []);

  async function updateUser(user: AdminUser, patch: { role?: string; enabled?: boolean }) {
    setError(null);
    setNotice(null);
    try {
      await apiPatch(`/api/v1/admin/users/${user.id}`, patch);
      setNotice(`Gebruiker ${user.email} is bijgewerkt.`);
      await load();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Gebruiker bijwerken is mislukt.");
    }
  }

  async function issueRecoveryToken(user: AdminUser) {
    setError(null);
    setNotice(null);
    setIssuedRecoveryToken(null);
    setIssuingRecoveryTokenFor(user.id);
    try {
      const response = await apiPost<IssueRecoveryTokenResponse>(`/api/v1/admin/users/${user.id}/recovery-tokens`);
      setIssuedRecoveryToken({ userEmail: user.email, token: response.token, expiresAt: response.expiresAt });
      setNotice(`Herstelcode voor ${user.email} is aangemaakt. Deel deze veilig; hij wordt niet opnieuw getoond.`);
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Herstelcode aanmaken is mislukt.");
    } finally {
      setIssuingRecoveryTokenFor(null);
    }
  }

  async function purgeTrash() {
    setError(null);
    setNotice(null);
    setPurgingTrash(true);
    try {
      const result = await apiPost<TrashPurgeResponse>("/api/v1/admin/trash/purge");
      setNotice(
        result.purgedCount === 0
          ? "Geen pagina's kwamen in aanmerking voor definitieve verwijdering (bewaartermijn nog niet verstreken)."
          : `${result.purgedCount} pagina('s) definitief verwijderd uit de prullenbak.`
      );
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Prullenbak legen is mislukt.");
    } finally {
      setPurgingTrash(false);
    }
  }

  async function createUser(formData: FormData) {
    setError(null);
    setNotice(null);
    try {
      await apiPost("/api/v1/admin/users", {
        displayName: formValue(formData, "displayName"),
        email: formValue(formData, "email"),
        password: formValue(formData, "password"),
        role: formValue(formData, "role") || "Reader"
      });
      setCreatingUser(false);
      setNotice("Gebruiker is aangemaakt.");
      await load();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Gebruiker aanmaken is mislukt.");
    }
  }

  async function createBackup() {
    setError(null);
    setNotice(null);
    try {
      await apiPost("/api/v1/admin/backups");
      setNotice("Back-up is aangemaakt.");
      await load();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Back-up aanmaken is mislukt.");
    }
  }

  async function createServiceAccount(namePrefix: string, description: string, scopes: string[]) {
    setError(null);
    setNotice(null);
    setCreatedToken(null);
    setCreatingServiceAccount(true);
    try {
      const token = await apiPost<CreatedServiceAccountToken>("/api/v1/service-accounts", {
        name: `${namePrefix} ${new Date().toISOString().slice(0, 10)}`,
        description,
        scopes
      });
      setCreatedToken(token);
      setNotice("Serviceaccount is aangemaakt. Bewaar het token nu; het wordt niet opnieuw getoond.");
      await load();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Serviceaccount aanmaken is mislukt.");
    } finally {
      setCreatingServiceAccount(false);
    }
  }

  function createImportServiceAccount() {
    return createServiceAccount(
      "Kennisimport",
      "Tijdelijke minimaal-scoped serviceaccount voor gecontroleerde kennisimport.",
      IMPORT_SCOPES
    );
  }

  function createKnowledgeIntakeServiceAccount() {
    return createServiceAccount(
      "Kennisintegratie",
      "Beperkt serviceaccount voor kennis zoeken en lezen, met documentvoorstellen ter menselijke beoordeling.",
      KNOWLEDGE_INTAKE_SCOPES
    );
  }

  function createAutomationServiceAccount() {
    return createServiceAccount(
      "Infrastructuur- en projectbeheer",
      "Tijdelijke minimaal-scoped serviceaccount voor infrastructuursynchronisatie, projectdossiers en runbooks.",
      AUTOMATION_SCOPES
    );
  }

  function createMigrationServiceAccount() {
    return createServiceAccount(
      "LeafWiki-migratie",
      "Tijdelijke minimaal-scoped serviceaccount voor een eenmalige, gecontroleerde LeafWiki-migratie.",
      MIGRATION_SCOPES
    );
  }

  function createQuizMonitorReaderServiceAccount() {
    return createServiceAccount(
      "QuizMonitor kennislezer",
      "Alleen zoeken en kennisdocumenten lezen voor QuizMonitor.",
      KNOWLEDGE_READER_SCOPES
    );
  }

  async function previewCourseTag() {
    const rootId = courseRootId.trim();
    const tag = courseTag.trim().toLowerCase();
    setCourseTagPreview(null);
    setConfirmedCourseTag(false);
    if (!PAGE_ID_PATTERN.test(rootId) || !COURSE_TAG_PATTERN.test(tag)) {
      setError("Voer een geldige pagina-ID en cursustag in.");
      setNotice(null);
      return;
    }

    setScanningCoursePages(true);
    setError(null);
    setNotice("Paginastructuur wordt gescand…");
    try {
      const pages = await scanCourseSubtree(rootId, (count) => {
        setNotice(`Paginastructuur scannen… ${count} pagina's gevonden.`);
      });
      setCourseTagPreview({ rootId, tag, pages });
      const alreadyTagged = pages.filter((page) => hasCourseTag(page, tag)).length;
      const atTagLimit = pages.filter((page) => !hasCourseTag(page, tag) && page.tags.length >= MAX_PAGE_TAG_COUNT).length;
      setNotice(
        `Voorbeeld klaar: ${pages.length} pagina's gevonden; ${alreadyTagged} hebben de tag al.` +
        (atTagLimit > 0 ? ` ${atTagLimit} pagina's hebben al ${MAX_PAGE_TAG_COUNT} tags en kunnen niet worden bijgewerkt.` : "")
      );
    } catch (caught) {
      setError(`Paginastructuur scannen is mislukt: ${caught instanceof Error ? caught.message : "onbekende fout"}`);
    } finally {
      setScanningCoursePages(false);
    }
  }

  async function applyCourseTag() {
    if (!courseTagPreview || !confirmedCourseTag) return;
    const pendingCount = courseTagPreview.pages.filter(
      (page) => !hasCourseTag(page, courseTagPreview.tag) && page.tags.length < MAX_PAGE_TAG_COUNT
    ).length;
    if (pendingCount === 0) return;

    setTaggingCoursePages(true);
    setError(null);
    setNotice("Cursustag wordt toegevoegd…");
    let updated = 0;
    let skipped = 0;
    try {
      for (const scannedPage of courseTagPreview.pages) {
        const page = await apiGet<PageDetail>(`/api/v1/pages/${scannedPage.id}`);
        if (
          page.trashedAt ||
          page.parentPageId !== scannedPage.parentPageId ||
          hasCourseTag(page, courseTagPreview.tag) ||
          page.tags.length >= MAX_PAGE_TAG_COUNT
        ) {
          skipped++;
          continue;
        }

        await apiPut<PageDetail>(`/api/v1/pages/${page.id}`, {
          title: page.title,
          markdown: page.markdown,
          documentType: page.documentType,
          documentStatus: page.documentStatus,
          tags: [...page.tags, courseTagPreview.tag],
          changeSummary: `Cursustag ${courseTagPreview.tag} toegevoegd`
        }, ifMatchHeader(page.eTag));
        updated++;
        if (updated % 10 === 0) setNotice(`${updated} pagina's bijgewerkt…`);
      }

      setNotice(`Cursustag ${courseTagPreview.tag} toegevoegd aan ${updated} pagina's; ${skipped} pagina's overgeslagen.`);
      setCourseTagPreview(null);
      setConfirmedCourseTag(false);
    } catch (caught) {
      setConfirmedCourseTag(false);
      const detail = caught instanceof Error ? caught.message : "onbekende fout";
      setError(`Taggen gestopt na ${updated} pagina's; ${skipped} pagina's overgeslagen. ${detail} Scan de paginastructuur opnieuw om verder te gaan.`);
    } finally {
      setTaggingCoursePages(false);
    }
  }

  async function importCuratedInventory() {
    if (!inventoryFile) return;
    setError(null);
    setNotice(null);
    setImportingInventory(true);
    try {
      const parsed: unknown = JSON.parse(await readTextFile(inventoryFile));
      if (typeof parsed !== "object" || parsed === null || !("inventory" in parsed) || !("services" in parsed)) {
        throw new Error("Het bestand is geen geldig gecureerd inventarispakket.");
      }
      const inventory = (parsed as { inventory?: unknown }).inventory;
      const rawSourceHash = typeof inventory === "object" && inventory !== null && "sourceHash" in inventory
        ? (inventory as { sourceHash?: unknown }).sourceHash
        : null;
      const sourceHash = typeof rawSourceHash === "string" ? rawSourceHash : "";
      const result = await apiPost<ImportCuratedInventoryResponse>(
        "/api/v1/infrastructure/inventory/curated-package",
        parsed,
        sourceHash ? { "Idempotency-Key": `curated-inventory-${sourceHash}` } : undefined,
      );
      setNotice(
        `Inventaris verwerkt: ${result.inventory.addedServices} nieuwe services, ` +
        `${result.createdEditorialProfiles} profielen en ${result.confirmedServices} bevestigingen.`,
      );
      setInventoryFile(null);
      setInventoryRefreshVersion((version) => version + 1);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "De gecureerde inventaris kon niet worden verwerkt.");
    } finally {
      setImportingInventory(false);
    }
  }

  async function revokeServiceAccountToken(tokenId: string) {
    setError(null);
    setNotice(null);
    try {
      await apiPost(`/api/v1/service-accounts/tokens/${tokenId}/revoke`);
      if (createdToken?.tokenId === tokenId) setCreatedToken(null);
      setNotice("Serviceaccounttoken is ingetrokken.");
      await load();
    } catch (caught) {
      setError(caught instanceof ApiError ? caught.message : "Serviceaccounttoken intrekken is mislukt.");
    }
  }

  // Both values below are shown exactly once and cannot be retrieved afterwards, so a
  // confirmation must reflect what actually happened: reporting success after a failed
  // copy is how a token gets lost for good.
  async function copyCreatedToken() {
    if (!createdToken) return;
    if (await copyText(createdToken.rawToken)) setNotice("Token is naar het klembord gekopieerd.");
    else setError("Kopiëren naar het klembord is mislukt. Selecteer en kopieer het token hierboven handmatig voordat u dit scherm verlaat.");
  }

  async function copyRecoveryToken() {
    if (!issuedRecoveryToken) return;
    if (await copyText(issuedRecoveryToken.token)) setNotice("Herstelcode is naar het klembord gekopieerd.");
    else setError("Kopiëren naar het klembord is mislukt. Selecteer en kopieer de herstelcode hierboven handmatig voordat u dit scherm verlaat.");
  }

  return (
    <main id="main-content" tabIndex={-1} className="knowledge-main">
      <div className="page-heading">
        <div>
          <p className="eyebrow">Beheer</p>
          <h1>Gebruikers en back-ups</h1>
          <p>Beveiligde beheeracties voor de actieve werkruimte. Gevoelige tokens worden nooit opnieuw getoond.</p>
        </div>
      </div>

      {error && <div className="form-error-summary" role="alert">{error}</div>}
      {notice && <div className="form-success" role="status">{notice}</div>}
      {loading && <p role="status">Beheergegevens worden geladen…</p>}

      {!loading && (
        <>
          <section className="status-card admin-section" aria-labelledby="users-title">
            <div className="section-heading">
              <p className="eyebrow">Toegang</p>
              <h2 id="users-title">Gebruikers</h2>
            </div>
            <button type="button" className="secondary-action" onClick={() => setCreatingUser((open) => !open)}>
              {creatingUser ? "Annuleren" : "Gebruiker toevoegen"}
            </button>
          </section>

          {creatingUser && (
            <form className="admin-form" aria-labelledby={userFormId} onSubmit={(event) => { event.preventDefault(); void createUser(new FormData(event.currentTarget)); }}>
              <h2 id={userFormId} className="sr-only">Gebruiker toevoegen</h2>
              <div className="field"><label htmlFor="admin-display-name">Naam</label><input id="admin-display-name" name="displayName" required /></div>
              <div className="field"><label htmlFor="admin-email">E-mailadres</label><input id="admin-email" name="email" type="email" required /></div>
              <div className="field"><label htmlFor="admin-password">Tijdelijk wachtwoord</label><input id="admin-password" name="password" type="password" minLength={12} required /></div>
              <div className="field"><label htmlFor="admin-role">Rol</label><select id="admin-role" name="role" defaultValue="Reader"><option value="Reader">Lezer</option><option value="Editor">Redacteur</option><option value="Administrator">Beheerder</option></select></div>
              <button type="submit" className="primary-action page-action-button">Gebruiker aanmaken</button>
            </form>
          )}

          <div className="admin-list" aria-label="Gebruikerslijst">
            {users.map((user) => (
              <article className="admin-row" key={user.id}>
                <div><strong>{user.displayName}</strong><span>{user.email}</span><small>Laatst aangemeld: {formatDate(user.lastLoginAt)}</small></div>
                <label>Rol<select aria-label={`Rol voor ${user.email}`} value={user.role} onChange={(event) => void updateUser(user, { role: event.target.value })}><option value="Reader">Lezer</option><option value="Editor">Redacteur</option><option value="Administrator">Beheerder</option></select></label>
                <label className="checkbox-field"><span>Actief</span><input aria-label={`Actieve status voor ${user.email}`} type="checkbox" checked={user.enabled} onChange={(event) => void updateUser(user, { enabled: event.target.checked })} /></label>
                <button
                  type="button"
                  className="secondary-action"
                  disabled={issuingRecoveryTokenFor === user.id}
                  onClick={() => void issueRecoveryToken(user)}
                >
                  {issuingRecoveryTokenFor === user.id ? "Aanmaken…" : "Herstelcode aanmaken"}
                </button>
              </article>
            ))}
          </div>

          {issuedRecoveryToken && (
            <section className="admin-token-panel" aria-labelledby="recovery-token-title">
              <h3 id="recovery-token-title">Eenmalige herstelcode voor {issuedRecoveryToken.userEmail}</h3>
              <p>
                Deel deze code veilig (nooit per e-mail zonder aparte beveiliging) met de gebruiker.
                Geldig tot {formatDate(issuedRecoveryToken.expiresAt)}. Wordt na het sluiten niet opnieuw getoond.
              </p>
              <code data-testid="recovery-token">{issuedRecoveryToken.token}</code>
              <div className="admin-token-actions">
                <button type="button" className="primary-action" onClick={() => void copyRecoveryToken()}>Code kopiëren</button>
                <button type="button" className="secondary-action" onClick={() => setIssuedRecoveryToken(null)}>Sluiten</button>
              </div>
            </section>
          )}

          <section className="status-card admin-section" aria-labelledby="service-accounts-title">
            <div className="section-heading">
              <div>
                <p className="eyebrow">Automatisering</p>
                <h2 id="service-accounts-title">Serviceaccounts</h2>
                <p>Maak een tijdelijk token met uitsluitend de rechten die de taak vereist.</p>
              </div>
            </div>
            <div className="admin-token-actions">
              <button type="button" className="secondary-action" disabled={creatingServiceAccount} onClick={() => void createQuizMonitorReaderServiceAccount()}>
                {creatingServiceAccount ? "Aanmaken…" : "QuizMonitor read-only token aanmaken"}
              </button>
              <button type="button" className="secondary-action" disabled={creatingServiceAccount} onClick={() => void createKnowledgeIntakeServiceAccount()}>
                {creatingServiceAccount ? "Aanmaken…" : "Kennisintegratie serviceaccount aanmaken"}
              </button>
              <button type="button" className="secondary-action" disabled={creatingServiceAccount} onClick={() => void createImportServiceAccount()}>
                {creatingServiceAccount ? "Aanmaken…" : "Importserviceaccount aanmaken (pagina's en bijlagen)"}
              </button>
              <button type="button" className="secondary-action" disabled={creatingServiceAccount} onClick={() => void createAutomationServiceAccount()}>
                {creatingServiceAccount ? "Aanmaken…" : "Automatiseringsserviceaccount aanmaken (infrastructuur, projecten, runbooks)"}
              </button>
              <button type="button" className="secondary-action" disabled={creatingServiceAccount} onClick={() => void createMigrationServiceAccount()}>
                {creatingServiceAccount ? "Aanmaken…" : "Migratieserviceaccount aanmaken (LeafWiki-import)"}
              </button>
            </div>
          </section>

          {createdToken && (
            <section className="admin-token-panel" aria-labelledby="created-token-title">
              <h3 id="created-token-title">Eenmalig serviceaccounttoken</h3>
              <p>Dit token wordt na het sluiten niet opnieuw getoond.</p>
              <code data-testid="service-account-token">{createdToken.rawToken}</code>
              <div className="admin-token-actions">
                <button type="button" className="primary-action" onClick={() => void copyCreatedToken()}>Token kopiëren</button>
                <button type="button" className="secondary-action" onClick={() => void revokeServiceAccountToken(createdToken.tokenId)}>Token intrekken</button>
              </div>
            </section>
          )}

          <div className="admin-list" aria-label="Serviceaccountlijst">
            {serviceAccounts.length === 0 && <p>Nog geen serviceaccounts.</p>}
            {serviceAccounts.map((account) => (
              <article className="admin-row" key={account.id}>
                <div>
                  <strong>{account.name}</strong>
                  <span>{account.description}</span>
                  <small>{account.tokens.length} token(s) · aangemaakt {formatDate(account.createdAt)}</small>
                </div>
                <div className="admin-token-actions">
                  {account.tokens.filter((token) => !token.revokedAt).map((token) => {
                    const hint = tokenRotationHint(token);
                    return (
                      <div key={token.id} className="admin-token-row">
                        <small>
                          Laatst gebruikt: {token.lastUsedAt ? formatDate(token.lastUsedAt) : "nooit"}
                          {hint && <span className="status-chip warning"> · {hint}</span>}
                        </small>
                        <button type="button" className="secondary-action" onClick={() => void revokeServiceAccountToken(token.id)}>
                          Token {token.publicId} intrekken
                        </button>
                      </div>
                    );
                  })}
                  {account.tokens.every((token) => token.revokedAt) && <span className="status-chip">Geen actief token</span>}
                </div>
              </article>
            ))}
          </div>

          <section className="status-card admin-section admin-course-tagging" aria-labelledby={`${courseTagFormId}-title`}>
            <div className="section-heading">
              <div>
                <p className="eyebrow">Kennisordening</p>
                <h2 id={`${courseTagFormId}-title`}>Cursustag aan paginastructuur toevoegen</h2>
                <p>
                  Scan eerst de hoofdpagina en alle onderliggende pagina&apos;s. De preview toont wat wordt bijgewerkt;
                  tags worden pas na uw bevestiging toegevoegd en bestaande inhoud en tags blijven behouden.
                </p>
                <p>Per scan worden maximaal {MAX_COURSE_TAG_PAGES} pagina&apos;s meegenomen.</p>
              </div>
            </div>
            <form className="admin-form admin-course-tagging-form" onSubmit={(event) => { event.preventDefault(); void previewCourseTag(); }}>
              <div className="field">
                <label htmlFor={`${courseTagFormId}-root-id`}>Hoofdpagina-ID</label>
                <input
                  id={`${courseTagFormId}-root-id`}
                  type="text"
                  autoCapitalize="none"
                  spellCheck={false}
                  placeholder="Pagina-UUID"
                  value={courseRootId}
                  disabled={scanningCoursePages || taggingCoursePages}
                  onChange={(event) => {
                    setCourseRootId(event.target.value);
                    setCourseTagPreview(null);
                    setConfirmedCourseTag(false);
                    setError(null);
                    setNotice(null);
                  }}
                />
              </div>
              <div className="field">
                <label htmlFor={`${courseTagFormId}-tag`}>Cursustag</label>
                <input
                  id={`${courseTagFormId}-tag`}
                  type="text"
                  autoCapitalize="none"
                  spellCheck={false}
                  placeholder="bijvoorbeeld quizmonitor-ccna"
                  value={courseTag}
                  disabled={scanningCoursePages || taggingCoursePages}
                  onChange={(event) => {
                    setCourseTag(event.target.value);
                    setCourseTagPreview(null);
                    setConfirmedCourseTag(false);
                    setError(null);
                    setNotice(null);
                  }}
                />
              </div>
              <button type="submit" className="secondary-action page-action-button" disabled={scanningCoursePages || taggingCoursePages}>
                {scanningCoursePages ? "Scannen…" : "Paginastructuur scannen"}
              </button>
            </form>
            {courseTagPreview && (() => {
              const alreadyTagged = courseTagPreview.pages.filter((page) => hasCourseTag(page, courseTagPreview.tag)).length;
              const atTagLimit = courseTagPreview.pages.filter(
                (page) => !hasCourseTag(page, courseTagPreview.tag) && page.tags.length >= MAX_PAGE_TAG_COUNT
              ).length;
              const pendingCount = courseTagPreview.pages.length - alreadyTagged - atTagLimit;
              return (
                <section className="admin-token-panel admin-course-tag-preview" aria-labelledby={`${courseTagFormId}-preview-title`}>
                  <h3 id={`${courseTagFormId}-preview-title`}>Voorbeeld cursustag</h3>
                  <p>Hoofdpagina: <code>{courseTagPreview.rootId}</code></p>
                  <p>{courseTagPreview.pages.length} {courseTagPreview.pages.length === 1 ? "pagina gevonden" : "pagina's gevonden"}</p>
                  <p>
                    {alreadyTagged} {alreadyTagged === 1 ? "pagina heeft" : "pagina's hebben"} de tag al; {pendingCount} worden bijgewerkt.
                  </p>
                  {atTagLimit > 0 && (
                    <p role="note">
                      {atTagLimit} pagina&apos;s hebben al {MAX_PAGE_TAG_COUNT} tags en worden overgeslagen om bestaande tags te behouden.
                    </p>
                  )}
                  {courseTagPreview.pages.length > 0 && (
                    <details>
                      <summary>Gevonden pagina&apos;s bekijken</summary>
                      <ul>
                        {courseTagPreview.pages.slice(0, 20).map((page) => (
                          <li key={page.id}>
                            {page.title} — {hasCourseTag(page, courseTagPreview.tag)
                              ? "tag is al aanwezig"
                              : page.tags.length >= MAX_PAGE_TAG_COUNT ? "overgeslagen: maximumaantal tags" : "tag wordt toegevoegd"}
                          </li>
                        ))}
                      </ul>
                      {courseTagPreview.pages.length > 20 && <p>En nog {courseTagPreview.pages.length - 20} pagina&apos;s.</p>}
                    </details>
                  )}
                  <label className="checkbox-field">
                    <input
                      type="checkbox"
                      checked={confirmedCourseTag}
                      disabled={taggingCoursePages || pendingCount === 0}
                      onChange={(event) => setConfirmedCourseTag(event.target.checked)}
                    />
                    <span>Ik bevestig het taggen van de gevonden pagina&apos;s.</span>
                  </label>
                  <div className="admin-token-actions">
                    <button
                      type="button"
                      className="primary-action"
                      disabled={taggingCoursePages || pendingCount === 0 || !confirmedCourseTag}
                      onClick={() => void applyCourseTag()}
                    >
                      {taggingCoursePages ? "Pagina's bijwerken…" : `Tag aan ${pendingCount} pagina's toevoegen`}
                    </button>
                  </div>
                </section>
              );
            })()}
          </section>

          <section className="status-card admin-section" aria-labelledby="backups-title">
            <div className="section-heading"><p className="eyebrow">Herstelbaarheid</p><h2 id="backups-title">Back-ups</h2></div>
            <button type="button" className="secondary-action" onClick={() => void createBackup()}>Nieuwe back-up</button>
          </section>
          <div className="admin-list" aria-label="Back-uplijst">
            {backups.length === 0 && <p>Nog geen applicatie-back-ups geregistreerd.</p>}
            {backups.map((backup) => <BackupRow key={backup.backupId} backup={backup} />)}
          </div>

          <section className="status-card admin-section" aria-labelledby="trash-title">
            <div className="section-heading">
              <div>
                <p className="eyebrow">Opschonen</p>
                <h2 id="trash-title">Prullenbak</h2>
                <p>
                  Verwijdert definitief alleen pagina&apos;s waarvan de bewaartermijn na
                  verplaatsing naar de prullenbak al is verstreken. Pagina&apos;s binnen hun
                  bewaartermijn blijven ongemoeid.
                </p>
              </div>
            </div>
            <button type="button" className="secondary-action" disabled={purgingTrash} onClick={() => void purgeTrash()}>
              {purgingTrash ? "Bezig…" : "Prullenbak legen"}
            </button>
          </section>

          <section className="status-card admin-section" aria-labelledby="inventory-import-title">
            <div className="section-heading">
              <div>
                <p className="eyebrow">Gestructureerde infrastructuur</p>
                <h2 id="inventory-import-title">Gecureerd inventarispakket</h2>
                <p>Alleen secret-vrije JSON uit de gecontroleerde generator. Bestaande menselijke tekst en overrides blijven behouden.</p>
              </div>
            </div>
            <form className="inventory-import-form" onSubmit={(event) => { event.preventDefault(); void importCuratedInventory(); }}>
              <label>
                JSON-pakket
                <input
                  type="file"
                  accept="application/json,.json"
                  disabled={importingInventory}
                  onChange={(event) => setInventoryFile(event.target.files?.[0] ?? null)}
                />
              </label>
              <button className="button primary" type="submit" disabled={!inventoryFile || importingInventory}>
                {importingInventory ? "Inventaris verwerken…" : "Pakket controleren en importeren"}
              </button>
            </form>
          </section>
          <InventoryReviewPanel key={inventoryRefreshVersion} />

          <LeafWikiImportPanel />
        </>
      )}
    </main>
  );
}

function BackupRow({ backup }: { backup: BackupSummary }) {
  return <article className="admin-row"><div><strong>{backup.backupId}</strong><span>{formatDate(backup.createdAt)} · {formatBytes(backup.totalSizeBytes)}</span><small>{backup.totalRowCount} rijen · {backup.attachmentCount} bijlagen · schema {backup.schemaVersion}</small></div><span className="status-chip">{backup.productVersion}</span></article>;
}
