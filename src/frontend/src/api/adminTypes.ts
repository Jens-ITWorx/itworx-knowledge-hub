export type AdminUser = {
  id: string;
  displayName: string;
  email: string;
  role: "Reader" | "Editor" | "Administrator";
  enabled: boolean;
  createdAt: string;
  lastLoginAt: string | null;
};

export type BackupSummary = {
  backupId: string;
  createdAt: string;
  totalSizeBytes: number;
  tableCount: number;
  totalRowCount: number;
  attachmentCount: number;
  schemaVersion: string;
  productVersion: string;
  protected: boolean;
  protectionETag: string;
  integrityVerifiedAt: string | null;
  restoreVerifiedAt: string | null;
  lastRestoreSucceeded: boolean | null;
};

export type BackupListResponse = { items: BackupSummary[] };

export type ServiceAccountTokenSummary = {
  id: string;
  publicId: string;
  scopes: string[];
  createdAt: string;
  lastUsedAt: string | null;
  expiresAt: string | null;
  revokedAt: string | null;
};

export type ServiceAccountSummary = {
  id: string;
  name: string;
  description: string;
  enabled: boolean;
  createdAt: string;
  tokens: ServiceAccountTokenSummary[];
};

export type ServiceAccountListResponse = { items: ServiceAccountSummary[] };

export type CreatedServiceAccountToken = {
  serviceAccountId: string;
  tokenId: string;
  rawToken: string;
};

export type IssueRecoveryTokenResponse = {
  token: string;
  expiresAt: string;
};

export type TrashPurgeResponse = {
  purgedCount: number;
};

export type ImportPlanItem = {
  sourceIdentity: string;
  kind: string;
  proposedTitle: string;
  proposedParentSourceIdentity: string | null;
  conflict: string;
  conflictDetail: string | null;
};

export type ImportPreflightResponse = {
  status: string;
  jobId: string | null;
  adapterName: string | null;
  discoveredCount: number;
  plannedCount: number;
  items: ImportPlanItem[];
  warnings: string[];
  blockers: string[];
};

export type ExecuteImportResponse = {
  status: string;
  imported: number;
  skipped: number;
  failed: number;
  sourceUnchangedAfterExecution: boolean;
  diagnostics: string[];
};

export type RollbackImportResponse = {
  status: string;
  removedPages: number;
  preservedPages: number;
  removedAttachments: number;
};
