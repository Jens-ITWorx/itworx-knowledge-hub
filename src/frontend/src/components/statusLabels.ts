import {
  decisionStatusLabels,
  projectStatusLabels,
  runbookStatusLabels,
} from "../api/projectTypes";

/** Backend enum values (docs/07-domain-model.md, InfrastructureEnums.cs,
 * ProjectMilestoneState.cs) that reach the UI as raw untranslated strings unless a
 * caller explicitly maps them. StatusBadge falls back to this table so every status
 * value it renders is Dutch by default, not just the domains a page author happened
 * to remember to translate — found during the V2-M2 design-system audit: several V2
 * pages (dashboard widgets, project cards, service/infrastructure status rows)
 * displayed raw English enum values ("Planned", "Healthy", "Missing") side by side
 * with otherwise fully Dutch copy on the same screen. */
export const infrastructureHealthLabels: Record<string, string> = {
  Unknown: "Onbekend",
  Healthy: "Gezond",
  Degraded: "Verminderd",
  Unhealthy: "Ongezond",
  Stopped: "Gestopt",
};

const infrastructurePresenceLabels: Record<string, string> = {
  Proposed: "Voorgesteld",
  Present: "Aanwezig",
  Missing: "Niet aangetroffen",
  Archived: "Gearchiveerd",
};

const milestoneStateLabels: Record<string, string> = {
  Planned: "Gepland",
  InProgress: "Bezig",
  Completed: "Afgerond",
  Cancelled: "Geannuleerd",
};

/** Must stay in exact sync with the server-side allowlist
 * (EditorialProfileValidator.AllowedCategories/AllowedBackupStatuses,
 * docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H2) — the same
 * hardcoded-but-parallel convention already used for documentTypeLabels/
 * documentStatusLabels above, not a fetched catalog (unlike the ManualOverride field
 * catalog, whose own instructions specifically required a shared/fetched source of
 * truth; these two fields did not). */
export const infrastructureCategoryOptions = [
  "Infrastructure", "Networking", "Storage", "Security", "Monitoring", "Automation",
  "Knowledge", "Media", "Productivity", "Development", "Backup", "Other"
] as const;

export const infrastructureCategoryLabels: Record<string, string> = {
  Infrastructure: "Infrastructuur",
  Networking: "Netwerk",
  Storage: "Opslag",
  Security: "Beveiliging",
  Monitoring: "Monitoring",
  Automation: "Automatisering",
  Knowledge: "Kennis",
  Media: "Media",
  Productivity: "Productiviteit",
  Development: "Ontwikkeling",
  Backup: "Back-up",
  Other: "Overig",
};

export const infrastructureBackupStatusOptions = ["Unknown", "None", "Manual", "Automated", "AutomatedTested"] as const;

export const infrastructureBackupStatusLabels: Record<string, string> = {
  Unknown: "Onbekend",
  None: "Geen",
  Manual: "Handmatig",
  Automated: "Geautomatiseerd",
  AutomatedTested: "Geautomatiseerd en geverifieerd",
};

/** FactConfidence (InfrastructureEnums.cs) — used both as a plain confidence label
 * and as the allowed-value set for the "confidence" ManualOverride field. */
export const factConfidenceLabels: Record<string, string> = {
  Low: "Laag",
  Medium: "Gemiddeld",
  High: "Hoog",
};

/** Client-only synthetic status values that are not a backend enum member — e.g.
 * RunbooksOverviewPage/DashboardPage substitute this in place of the real status
 * when a runbook has gone stale, matching the "Herziening nodig" copy already shown
 * as the adjacent detail text for the same condition. */
const syntheticStatusLabels: Record<string, string> = {
  NeedsReview: "Herziening nodig",
};

export const statusValueLabels: Record<string, string> = {
  ...infrastructureHealthLabels,
  ...infrastructurePresenceLabels,
  ...milestoneStateLabels,
  ...syntheticStatusLabels,
  ...projectStatusLabels,
  ...decisionStatusLabels,
  ...runbookStatusLabels,
};
