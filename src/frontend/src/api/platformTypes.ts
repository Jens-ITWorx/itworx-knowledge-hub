import type { ActivityItem } from "./activityTypes";

export type IngestionProposalPolicy = {
  enabled: boolean;
  maximumSourceCount: number;
  maximumSourceBytes: number;
  failedRetryLimit: number;
};

export type BackupPolicyExpectation = {
  expectedIntervalHours: number;
  scheduleDescription: string;
  dailyRetentionCount: number;
  weeklyRetentionCount: number;
  monthlyRetentionCount: number;
  protectedBackupCount: number;
  restoreVerificationMaxAgeDays: number;
};

export type PlatformSettingsRequest = {
  displayName: string;
  primaryLocale: string;
  timeZone: string;
  ingestionProposals: IngestionProposalPolicy;
  backupPolicyExpectation: BackupPolicyExpectation;
  inventoryFreshnessPolicy: { warningAfterHours: number };
};

export type PlatformSettingsResponse = PlatformSettingsRequest & {
  schemaVersion: 1;
  eTag: string;
  isDefault: boolean;
  backupPolicyExpectation: BackupPolicyExpectation & { enforcement: string };
  updatedAt: string | null;
};

export type DataSourceKind = "Inventory" | "Gitea" | "KnowledgeClient" | "ManualIntake" | "LeafWiki" | "CuratedPackage";
export type DataSourceState = "Unknown" | "Healthy" | "Degraded" | "Failed";
export type DataSourceErrorCode = "authentication" | "connectivity" | "validation" | "unexpected";

export type DataSourceSummary = {
  id: string;
  sourceKey: string;
  displayName: string;
  kind: DataSourceKind;
  enabled: boolean;
  state: DataSourceState;
  configurationState: string;
  syncAuthority: string;
  expectedIntervalHours: number;
  lastAttemptAt: string | null;
  lastSuccessAt: string | null;
  lastFailureAt: string | null;
  dataObservedAt: string | null;
  recordCount: number | null;
  lastErrorCode: string | null;
  lastCorrelationId: string | null;
  eTag: string;
  actions: string[];
};

export type DataSourceListResponse = { items: DataSourceSummary[]; nextCursor: string | null };
export type RegisterDataSourceRequest = { sourceKey: string; displayName: string; kind: DataSourceKind; expectedIntervalHours: number };
export type ConfigureDataSourceRequest = { displayName: string; enabled: boolean; expectedIntervalHours: number };
export type ReportDataSourceRequest = { success: boolean; recordCount: number | null; errorCode: DataSourceErrorCode | null; correlationId: string | null };

export type SystemInfoResponse = {
  product: string;
  version: string;
  commit: string;
  schemaVersion: string;
  environment: string;
  primaryLocale: string;
  timeZone: string;
  uptimeSeconds: number;
  release: {
    semanticVersion: string | null;
    releaseTag: string | null;
    sourceCommit: string | null;
    imageRepository: string | null;
    imageTag: string | null;
    imageId: string | null;
    imageDigest: string | null;
    buildTimestamp: string | null;
    deploymentTimestamp: string | null;
    openApiVersion: string | null;
    openApiHash: string | null;
    frontendBuildHash: string | null;
    databaseMigrationRange: string | null;
    inventorySnapshotId: string | null;
    backupId: string | null;
  };
};

export type StagingCleanupRunSummary = {
  sessionsExpired: number;
  sessionsClaimed: number;
  sessionsLostRace: number;
  attachmentReferencesRemoved: number;
  blobsRemoved: number;
  warnings: string[];
};

export type StagingCleanupStatusResponse = {
  activeSessionCount: number;
  expiredPendingCleanupCount: number;
  runInProgress: boolean;
  lastRunStartedAt: string | null;
  lastRunCompletedAt: string | null;
  lastRunTrigger: string | null;
  lastResult: StagingCleanupRunSummary | null;
};

export type RunStagingCleanupResponse = { dryRun: boolean; result: StagingCleanupRunSummary };

export type AdminJobType = "course-tagging" | "backup";
export type AdminJobStatus = "queued" | "running" | "succeeded" | "partially_succeeded" | "failed" | "cancelled";
export type AdminJobError = { code: string; message: string; itemId: string | null };
export type AdminJob = {
  id: string;
  type: AdminJobType;
  status: AdminJobStatus;
  actorId: string;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
  progress: number;
  total: number;
  processed: number;
  succeeded: number;
  skipped: number;
  failed: number;
  errors: AdminJobError[];
  result: Record<string, unknown> | null;
  correlationId: string | null;
  cancelRequested: boolean;
};
export type AdminJobListResponse = { items: AdminJob[] };

export type AdminAuditItem = ActivityItem & { correlationId: string | null };
export type AdminAuditListResponse = { items: AdminAuditItem[]; nextCursor: number | null };

export type BackupStatusResponse = {
  state: "Unknown" | "Stale" | "Current" | "Failing";
  scheduleAuthority: string;
  scheduleDescription: string;
  nextScheduledRun: string | null;
  nextExpectedBy: string | null;
  lastSuccessfulBackupAt: string | null;
  lastIntegrityVerifiedAt: string | null;
  lastVerifiedRestoreAt: string | null;
  restoreConfidence: "Unknown" | "Stale" | "Verified";
  storedBackupBytes: number;
  protectedCount: number;
  expectedIntervalHours: number;
  applicationRetentionCount: number;
  dailyRetentionExpectation: number;
  weeklyRetentionExpectation: number;
  monthlyRetentionExpectation: number;
  restoreVerificationMaxAgeDays: number;
  /** Internal planner (M10 L11): Disabled, Active, or why it cannot run. */
  schedulerState?: "Disabled" | "Active" | "MissingActor" | "ActorNotAdministrator" | "JobsDisabled" | "NoWorkspace";
  schedulerMessage?: string | null;
  currentIntervalJobStatus?: string | null;
  lastFailedBackupAt?: string | null;
};
