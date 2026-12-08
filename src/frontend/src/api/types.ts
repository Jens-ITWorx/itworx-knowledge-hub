export type SessionResponse = {
  authenticated: boolean;
  setupRequired: boolean;
  userId: string | null;
  displayName: string | null;
  email: string | null;
  workspaceId: string | null;
  role: "Reader" | "Editor" | "Administrator" | null;
  features?: { ingestionProposals: boolean } | null;
};

export type SetupStatusResponse = {
  setupRequired: boolean;
};

export type ProblemDetails = {
  type?: string;
  title?: string;
  detail?: string;
  status?: number;
  correlationId?: string;
  errors?: Record<string, string[]>;
};

export type CsrfTokenResponse = {
  token: string;
  headerName: string;
};
