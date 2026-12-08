export type PageSummary = {
  id: string;
  parentPageId: string | null;
  title: string;
  slug: string;
  documentType: string;
  documentStatus: string;
  hasChildren: boolean;
  updatedAt: string;
};

export type PageChildrenResponse = {
  items: PageSummary[];
  nextCursor: string | null;
};

export type BreadcrumbEntry = {
  id: string;
  title: string;
};

export type PageDetail = {
  id: string;
  workspaceId: string;
  parentPageId: string | null;
  title: string;
  slug: string;
  markdown: string;
  renderedHtml: string;
  documentType: string;
  documentStatus: string;
  currentRevisionNumber: number;
  tags: string[];
  breadcrumb: BreadcrumbEntry[];
  createdBy: string | null;
  updatedBy: string | null;
  createdAt: string;
  updatedAt: string;
  publishedAt: string | null;
  trashedAt: string | null;
  eTag: string;
  /** Content review metadata (M10 L08); null or absent when never reviewed. */
  review?: PageReviewInfo | null;
  /** Present when the page is mirrored from Gitea (M13): title and source part are read-only here. */
  origin?: PageOriginInfo | null;
};

export type PageReviewInfo = {
  reviewedBy: string;
  reviewedByName: string | null;
  reviewedAt: string;
  reviewedRevisionNumber: number;
  isCurrent: boolean;
};

export type CreatePageRequest = {
  parentPageId: string | null;
  title: string;
  documentType: string | null;
  markdown: string | null;
  templateKey: string | null;
  tags?: string[] | null;
};

export type UpdatePageRequest = {
  title: string;
  markdown: string;
  documentType: string;
  documentStatus: string;
  changeSummary: string | null;
  tags?: string[] | null;
};

export type PageRevisionSummary = {
  revisionNumber: number;
  title: string;
  documentType: string;
  documentStatus: string;
  authoredBy: string | null;
  changeSummary: string | null;
  createdAt: string;
};

export type PageRevisionDetailResponse = {
  revisionNumber: number;
  title: string;
  markdown: string;
  renderedHtml: string;
  documentType: string;
  documentStatus: string;
  authoredBy: string | null;
  changeSummary: string | null;
  createdAt: string;
};

export type BacklinkEntry = {
  id: string;
  title: string;
  slug: string;
  documentType: string;
};

export type BacklinksResponse = {
  items: BacklinkEntry[];
};

export type SearchResultItem = {
  id: string;
  parentPageId: string | null;
  title: string;
  slug: string;
  documentType: string;
  documentStatus: string;
  tags: string[];
  updatedAt: string;
  snippet: string;
};

export type SearchResponse = {
  items: SearchResultItem[];
  nextCursor: string | null;
};

export type TrashPurgeResponse = {
  purgedCount: number;
};

export type MovePageRequest = {
  newParentPageId: string | null;
  afterSiblingId: string | null;
};

export type TemplateSummary = {
  key: string;
  name: string;
  documentType: string;
  description: string;
};

export type DraftResponse = {
  draftKey: string;
  pageId: string | null;
  baseRevisionNumber: number | null;
  title: string;
  markdown: string;
  updatedAt: string;
  expiresAt: string;
  baseRevisionIsStale: boolean;
  tags?: string[] | null;
  documentType?: string | null;
  documentStatus?: string | null;
  changeSummary?: string | null;
};

export type SaveDraftRequest = {
  pageId: string | null;
  baseRevisionNumber: number | null;
  title: string;
  markdown: string;
  tags?: string[] | null;
  documentType?: string | null;
  documentStatus?: string | null;
  changeSummary?: string | null;
};

export type BeginPageCreationSessionRequest = {
  parentPageId: string | null;
};

export type PageCreationSessionResponse = {
  sessionId: string;
  expiresAt: string;
};

export type CommitPageCreationSessionRequest = {
  title: string;
  documentType: string | null;
  markdown: string | null;
  tags?: string[] | null;
};

export type DiscardPageCreationSessionResponse = {
  attachmentsRemoved: number;
};

export const documentTypeLabels: Record<string, string> = {
  WikiPage: "Wikipagina",
  StudyNote: "Studienotitie",
  CourseModule: "Cursusmodule",
  ProjectDocument: "Projectdocument",
  ArchitectureDecision: "Architectuurbeslissing",
  Runbook: "Runbook",
  Troubleshooting: "Probleemoplossing",
  Reference: "Naslag",
  ChangeLog: "Wijzigingslog",
  SessionNote: "Sessienotitie",
  Checklist: "Checklist"
};

export const documentStatusLabels: Record<string, string> = {
  Draft: "Concept",
  Active: "Actief",
  NeedsReview: "Te herzien",
  Deprecated: "Verouderd",
  Archived: "Gearchiveerd"
};

export type PageOriginInfo = {
  kind: "gitea";
  repository: string;
  path: string;
  commitSha: string;
  state: "Synced" | "Conflict" | "AcceptSource";
  webUrl: string | null;
};
