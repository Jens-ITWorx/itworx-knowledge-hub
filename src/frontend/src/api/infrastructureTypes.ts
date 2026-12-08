export type InventorySnapshotSummary = {
  id: string;
  sourceKey: string;
  sourceHash: string;
  capturedAt: string;
  importedAt: string;
  hostCount: number;
  serviceCount: number;
};

export type InfrastructureHostSummary = {
  id: string;
  sourceKey: string;
  hostname: string;
  operatingSystem: string;
  kernelVersion: string;
  architecture: string;
  logicalCpuCount: number;
  totalMemoryBytes: number;
  presence: string;
  lastSeenAt: string;
};

export type InfrastructureOverview = {
  latestSnapshot: InventorySnapshotSummary | null;
  hosts: InfrastructureHostSummary[];
  serviceCount: number;
  proposedServiceCount: number;
  missingServiceCount: number;
  unhealthyServiceCount: number;
  unprotectedServiceCount: number;
};

export type InventoryChange = {
  id: string;
  snapshotId: string;
  targetKind: string;
  targetId: string;
  sourceKey: string;
  changeKind: string;
  changedFields: string[];
  recordedAt: string;
};

export type ImportCuratedInventoryResponse = {
  inventory: {
    snapshotId: string;
    alreadyImported: boolean;
    addedServices: number;
    updatedServices: number;
    missingServices: number;
    preservedEditorialProfiles: number;
    preservedOverrides: number;
  };
  createdEditorialProfiles: number;
  confirmedServices: number;
  archivedServices: number;
};

export type FactProvenance = {
  sourceKey: string;
  confidence: string;
  lastSnapshotId: string;
  observedAt: string;
};

export type InfrastructureServiceSummary = {
  id: string;
  sourceKey: string;
  name: string;
  detectedName: string;
  category: string;
  summary: string;
  runtimeKind: string;
  runtimeStatus: string;
  health: string;
  presence: string;
  confidence: string;
  imageReference: string;
  projectId: string | null;
  projectName?: string | null;
  backupStatus?: string;
  primaryEndpointUrl?: string | null;
  isFavorite: boolean;
  isHidden: boolean;
  componentCount: number;
  endpointCount: number;
  volumeCount: number;
  databaseCount: number;
  lastSeenAt: string;
};

/** Cursor-paginated envelope for `GET /infrastructure/services` (V2-R2) — matches the
 * `{ items, nextCursor }` shape already used by knowledge pages/projects lists. */
export type InfrastructureServiceListResponse = {
  items: InfrastructureServiceSummary[];
  nextCursor: string | null;
  /** Services matching the current filters across the whole catalog, not just this
   * page. Counted server-side before cursor pagination (OUX-4). */
  totalCount: number;
};

export type EditorialProfile = {
  id: string;
  displayName: string;
  summary: string;
  category: string;
  purpose: string;
  ownerId: string | null;
  projectId: string | null;
  repositoryUrl: string;
  liveUrl: string;
  backupStatus: string;
  monitoringUrl: string;
  maintenanceNotes: string;
  knownRisks: string;
  updateProcedure: string;
  rollbackProcedure: string;
  tags: string[];
  isFavorite: boolean;
  isHidden: boolean;
  isArchived: boolean;
  updatedAt: string;
  eTag: string;
};

export type FactEntity = { id: string; provenance: FactProvenance };
export type ServiceComponentFact = FactEntity & { name: string; kind: string; runtimeId: string; status: string; imageReference: string };
export type EndpointFact = FactEntity & { scheme: string; host: string; publishedPort: number | null; targetPort: number | null; url: string; isPublic: boolean };
export type NetworkFact = FactEntity & { name: string; driver: string; scope: string; internal: boolean };
export type VolumeFact = FactEntity & { name: string; mountPath: string; storageClass: string; readOnly: boolean; sizeBytes: number | null };
export type InfrastructureStorageRow = VolumeFact & { serviceId: string; serviceName: string };

/** Cursor-paginated envelope for `GET /infrastructure/storage` (V2-R5) — matches the
 * `{ items, nextCursor }` shape already used by `InfrastructureServiceListResponse`.
 * Breaking change from the prior bare-array response. */
export type InfrastructureStorageListResponse = {
  items: InfrastructureStorageRow[];
  nextCursor: string | null;
};
export type DatabaseFact = FactEntity & { name: string; engine: string; version: string; host: string; port: number | null; hostPortPublished: boolean };
export type DependencyFact = FactEntity & { dependsOnServiceId: string | null; dependsOnSourceKey: string; kind: string };
export type HealthFact = FactEntity & { state: string; checkKind: string; responseTimeMilliseconds: number | null };
export type DeploymentFact = FactEntity & { repositoryUrl: string; commit: string; imageReference: string; imageDigest: string; deployedAt: string | null };
export type BackupFact = FactEntity & { method: string; schedule: string; lastSuccessfulAt: string | null; restoreTested: boolean };

export type ManualOverride = {
  id: string;
  fieldName: string;
  value: unknown;
  reason: string;
  createdBy: string;
  updatedAt: string;
};

/** Mirrors ManualOverrideCatalog.Validate on the server
 * (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md, audit finding H3) — fetched,
 * not hardcoded, so the UI can never independently drift from what the backend will
 * actually accept. */
export type ManualOverrideFieldCatalogEntry = {
  fieldName: string;
  displayLabel: string;
  valueKind: "Text" | "Enum";
  maxStringLength: number;
  allowedEnumValues: string[] | null;
};

export type ManualOverrideFieldCatalogResponse = {
  targetKind: string;
  fields: ManualOverrideFieldCatalogEntry[];
};

export type InfrastructureServiceDetail = {
  service: InfrastructureServiceSummary;
  editorialProfile: EditorialProfile | null;
  editorialETag: string;
  overrides: ManualOverride[];
  components: ServiceComponentFact[];
  endpoints: EndpointFact[];
  networks: NetworkFact[];
  volumes: VolumeFact[];
  databases: DatabaseFact[];
  dependencies: DependencyFact[];
  healthObservations: HealthFact[];
  deployments: DeploymentFact[];
  backups: BackupFact[];
};
