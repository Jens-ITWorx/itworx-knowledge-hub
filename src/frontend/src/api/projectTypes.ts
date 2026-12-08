export type ProjectSummary = {
  id: string;
  name: string;
  slug: string;
  summary: string;
  status: string;
  priority: string;
  ownerId: string;
  repositoryUrl: string | null;
  liveUrl: string | null;
  updatedAt: string;
  iconAttachmentId: string | null;
};

export type ProjectListResponse = {
  items: ProjectSummary[];
  nextCursor: string | null;
  /** Projects matching the current filters across the whole portfolio, not just this
   * page. Counted server-side before cursor pagination (OUX-4). */
  totalCount: number;
};

export type ProjectCatalogTotals = {
  totalCount: number;
  activeCount: number;
};

export type ProjectDocumentSummary = {
  id: string;
  pageId: string;
  pageTitle: string;
  pageSlug: string;
  pageDocumentType: string;
  role: string;
};

export type ProjectUpdateSummary = {
  id: string;
  category: string;
  title: string;
  summaryMarkdown: string;
  verificationStatus: string;
  actorId: string;
  occurredAt: string;
  commitSha: string | null;
  releaseTag: string | null;
  issueIdentifier: string | null;
  url: string | null;
  pageId: string | null;
  decisionRecordId: string | null;
  milestoneId: string | null;
  attachmentReferenceId: string | null;
  supersedesUpdateId: string | null;
};

export type ProjectUpdatesResponse = {
  items: ProjectUpdateSummary[];
  nextCursor: string | null;
};

export type ProjectMilestoneSummary = {
  id: string;
  name: string;
  state: string;
  targetDate: string | null;
  completionDate: string | null;
  summary: string;
  successCriteria: string;
  eTag: string;
};

export type ProjectDecisionSummary = {
  id: string;
  decisionNumber: number;
  status: string;
  summary: string;
};

export type ProjectDetail = {
  id: string;
  name: string;
  slug: string;
  summary: string;
  status: string;
  priority: string;
  currentStateMarkdown: string;
  ownerId: string;
  startDate: string | null;
  targetDate: string | null;
  completionDate: string | null;
  repositoryUrl: string | null;
  liveUrl: string | null;
  documentationUrl: string | null;
  issueTrackerUrl: string | null;
  technologies: string[];
  documents: ProjectDocumentSummary[];
  recentUpdates: ProjectUpdateSummary[];
  milestones: ProjectMilestoneSummary[];
  decisions: ProjectDecisionSummary[];
  createdAt: string;
  updatedAt: string;
  eTag: string;
  iconAttachmentId: string | null;
};

export type CreateProjectRequest = {
  name: string;
  summary: string;
  priority: string;
  currentStateMarkdown: string;
  ownerId: string;
};

export type UpdateProjectRequest = {
  name: string;
  summary: string;
  priority: string;
  currentStateMarkdown: string;
  ownerId: string;
  startDate: string | null;
  targetDate: string | null;
  completionDate: string | null;
  repositoryUrl: string | null;
  liveUrl: string | null;
  documentationUrl: string | null;
  issueTrackerUrl: string | null;
  technologies: string[] | null;
};

export type CreateProjectUpdateRequest = {
  category: string;
  title: string;
  summaryMarkdown: string;
  verificationStatus: string;
  occurredAt: string | null;
  commitSha: string | null;
  releaseTag: string | null;
  issueIdentifier: string | null;
  url: string | null;
  pageId: string | null;
  decisionRecordId: string | null;
  milestoneId: string | null;
  attachmentReferenceId: string | null;
  supersedesUpdateId: string | null;
};

export type CreateProjectMilestoneRequest = {
  name: string;
  targetDate: string | null;
  summary: string;
  successCriteria: string;
};

export type UpdateProjectMilestoneRequest = {
  name: string;
  targetDate: string | null;
  summary: string;
  successCriteria: string;
  state: string;
};

export type LinkProjectDocumentRequest = {
  pageId: string;
  role: string;
};

export type DecisionLineageEntry = {
  id: string;
  decisionNumber: number;
  status: string;
  summary: string;
};

export type DecisionDetail = {
  id: string;
  workspaceId: string;
  projectId: string | null;
  pageId: string;
  decisionNumber: number;
  status: string;
  decisionDate: string;
  title: string;
  markdown: string;
  renderedHtml: string;
  summary: string;
  supersedes: DecisionLineageEntry | null;
  supersededBy: DecisionLineageEntry | null;
  createdAt: string;
  updatedAt: string;
  eTag: string;
};

export type DecisionSummary = {
  id: string;
  projectId: string | null;
  decisionNumber: number;
  status: string;
  title: string;
  decisionDate: string;
  summary: string;
  updatedAt: string;
};

export type DecisionListResponse = {
  items: DecisionSummary[];
  nextCursor: string | null;
};

export type CreateDecisionRequest = {
  parentPageId: string | null;
  projectId: string | null;
  title: string;
  markdown: string | null;
  summary: string;
  supersedesDecisionId: string | null;
};

export type RunbookDetail = {
  id: string;
  pageId: string;
  owner: string;
  riskLevel: string;
  status: string;
  requiresMaintenanceWindow: boolean;
  estimatedDurationMinutes: number | null;
  reviewDueAt: string | null;
  lastValidatedAt: string | null;
  validatedBy: string | null;
  isStale: boolean;
  title: string;
  markdown: string;
  renderedHtml: string;
  currentRevisionNumber: number;
  createdAt: string;
  updatedAt: string;
  eTag: string;
};

export type RunbookSummary = {
  id: string;
  pageId: string;
  title: string;
  riskLevel: string;
  status: string;
  isStale: boolean;
  lastValidatedAt: string | null;
  updatedAt: string;
};

export type RunbookListResponse = {
  items: RunbookSummary[];
  nextCursor: string | null;
};

export type CreateRunbookRequest = {
  parentPageId: string | null;
  title: string;
  markdown: string | null;
  templateKey: string | null;
  riskLevel: string;
  requiresMaintenanceWindow: boolean;
  estimatedDurationMinutes: number | null;
};

export type UpdateRunbookProfileRequest = {
  owner: string;
  riskLevel: string;
  status: string;
  requiresMaintenanceWindow: boolean;
  estimatedDurationMinutes: number | null;
  reviewDueAt: string | null;
};

export const projectStatusLabels: Record<string, string> = {
  Concept: "Concept",
  Planned: "Gepland",
  Active: "Actief",
  Blocked: "Geblokkeerd",
  Maintenance: "Onderhoud",
  Paused: "Gepauzeerd",
  Completed: "Afgerond",
  Archived: "Gearchiveerd"
};

export const projectPriorityLabels: Record<string, string> = {
  Low: "Laag",
  Medium: "Gemiddeld",
  High: "Hoog",
  Critical: "Kritiek"
};

export const decisionStatusLabels: Record<string, string> = {
  Proposed: "Voorgesteld",
  Accepted: "Geaccepteerd",
  Rejected: "Afgewezen",
  Superseded: "Vervangen",
  Withdrawn: "Ingetrokken"
};

export const runbookRiskLabels: Record<string, string> = {
  Low: "Laag",
  Medium: "Gemiddeld",
  High: "Hoog",
  Critical: "Kritiek"
};

export const runbookStatusLabels: Record<string, string> = {
  Draft: "Concept",
  Active: "Actief",
  Deprecated: "Verouderd"
};

export const projectUpdateCategoryLabels: Record<string, string> = {
  Progress: "Voortgang",
  Feature: "Functionaliteit",
  Fix: "Oplossing",
  Deployment: "Uitrol",
  Validation: "Validatie",
  Release: "Release",
  Decision: "Beslissing",
  Risk: "Risico",
  Blocker: "Blokkade",
  Documentation: "Documentatie",
  Maintenance: "Onderhoud"
};

export const projectUpdateVerificationLabels: Record<string, string> = {
  Reported: "Gemeld",
  Verified: "Geverifieerd",
  Superseded: "Vervangen"
};

export const projectDocumentRoleLabels: Record<string, string> = {
  Overview: "Overzicht",
  CurrentState: "Huidige stand",
  Architecture: "Architectuur",
  Deployment: "Uitrol",
  Infrastructure: "Infrastructuur",
  Security: "Beveiliging",
  Testing: "Testen",
  Troubleshooting: "Probleemoplossing",
  Release: "Release",
  UserDocumentation: "Gebruikersdocumentatie",
  Other: "Overig"
};
