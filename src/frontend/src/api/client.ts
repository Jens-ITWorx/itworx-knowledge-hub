import type { CsrfTokenResponse, ProblemDetails } from "./types";

export class ApiError extends Error {
  readonly problem: ProblemDetails;
  readonly status: number;

  constructor(status: number, problem: ProblemDetails) {
    super(problem.detail ?? problem.title ?? `Aanvraag mislukt (${status}).`);
    this.status = status;
    this.problem = problem;
  }
}

let cachedCsrf: CsrfTokenResponse | null = null;

/** `fetch()` itself throws a raw, generic `TypeError` (e.g. "Failed to fetch") when
 * the browser has no network connection at all, DNS fails, or the connection is
 * refused — never when the server actually responds with an error status, which is
 * already handled separately below. Left uncaught, that raw browser-internal message
 * would surface to the user as-is via `ToastProvider`'s generic `Error` branch
 * (`notifications/toast-context.ts`), which is not an actionable Dutch message
 * (V2-R3, docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-completeness.md).
 * `ApiError(0, ...)` — status `0` is the conventional "no real HTTP response was ever
 * received" signal — lets every existing `ApiError`-aware call site (toasts, inline
 * error banners) handle this the same way it already handles any other API failure,
 * with a clear, consistent, offline-aware message instead of a raw browser string. */
function isAbortError(error: unknown): boolean {
  return (error instanceof DOMException || error instanceof Error) && error.name === "AbortError";
}

async function safeFetch(path: string, init?: RequestInit): Promise<Response> {
  try {
    return await fetch(path, init);
  } catch (error: unknown) {
    if (isAbortError(error)) {
      throw error;
    }
    throw new ApiError(0, {
      title: "Geen verbinding met de server.",
      detail: "Controleer uw internetverbinding en probeer het opnieuw.",
      status: 0
    });
  }
}

async function fetchCsrfToken(): Promise<CsrfTokenResponse> {
  const response = await safeFetch("/api/v1/auth/csrf", { credentials: "same-origin" });
  if (!response.ok) {
    throw new Error("Kon geen CSRF-token ophalen.");
  }
  const token = (await response.json()) as CsrfTokenResponse;
  cachedCsrf = token;
  return token;
}

async function parseProblem(response: Response): Promise<ProblemDetails> {
  try {
    const contentType = response.headers.get("content-type") ?? "";
    if (contentType.includes("json")) {
      return (await response.json()) as ProblemDetails;
    }
  } catch {
    // fall through to generic problem below
  }

  return { title: `Onverwachte serverfout (${response.status}).`, status: response.status };
}

/** GET requests never need a CSRF header — only cookie-authenticated mutations do. */
export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
  const response = await safeFetch(path, signal ? { credentials: "same-origin", signal } : { credentials: "same-origin" });
  if (!response.ok) {
    throw new ApiError(response.status, await parseProblem(response));
  }
  return (await response.json()) as T;
}

async function mutate<T>(
  method: string,
  path: string,
  body?: unknown,
  extraHeaders?: Record<string, string>
): Promise<T> {
  const csrf = cachedCsrf ?? (await fetchCsrfToken());

  const buildHeaders = (token: CsrfTokenResponse): Record<string, string> => ({
    "Content-Type": "application/json",
    [token.headerName]: token.token,
    ...extraHeaders
  });

  let response = await safeFetch(path, {
    method,
    credentials: "same-origin",
    headers: buildHeaders(csrf),
    body: body === undefined ? null : JSON.stringify(body)
  });

  if (response.status === 400 && cachedCsrf) {
    // The cached token may have gone stale (e.g. a new server-side antiforgery cookie
    // after a full page reload elsewhere); refresh once and retry exactly once.
    cachedCsrf = null;
    const refreshed = await fetchCsrfToken();
    response = await safeFetch(path, {
      method,
      credentials: "same-origin",
      headers: buildHeaders(refreshed),
      body: body === undefined ? null : JSON.stringify(body)
    });
  }

  if (!response.ok) {
    throw new ApiError(response.status, await parseProblem(response));
  }

  if (response.status === 204) {
    return undefined as T;
  }

  const text = await response.text();
  return (text.length === 0 ? undefined : JSON.parse(text)) as T;
}

/** Multipart file upload, with the same CSRF handshake as every other mutation —
 * never a JSON body, so this cannot reuse `mutate`. */
export async function apiUpload<T>(path: string, file: File, extraHeaders?: Record<string, string>): Promise<T> {
  const csrf = cachedCsrf ?? (await fetchCsrfToken());

  const buildForm = () => {
    const form = new FormData();
    form.set("file", file, file.name);
    return form;
  };

  let response = await safeFetch(path, {
    method: "POST",
    credentials: "same-origin",
    headers: { [csrf.headerName]: csrf.token, ...extraHeaders },
    body: buildForm()
  });

  if (response.status === 400 && cachedCsrf) {
    cachedCsrf = null;
    const refreshed = await fetchCsrfToken();
    response = await safeFetch(path, {
      method: "POST",
      credentials: "same-origin",
      headers: { [refreshed.headerName]: refreshed.token, ...extraHeaders },
      body: buildForm()
    });
  }

  if (!response.ok) {
    throw new ApiError(response.status, await parseProblem(response));
  }

  const text = await response.text();
  return (text.length === 0 ? undefined : JSON.parse(text)) as T;
}

export const apiPost = <T>(path: string, body?: unknown, extraHeaders?: Record<string, string>): Promise<T> =>
  mutate<T>("POST", path, body, extraHeaders);
export const apiPut = <T>(path: string, body?: unknown, extraHeaders?: Record<string, string>): Promise<T> =>
  mutate<T>("PUT", path, body, extraHeaders);
export const apiPatch = <T>(path: string, body?: unknown, extraHeaders?: Record<string, string>): Promise<T> => mutate<T>("PATCH", path, body, extraHeaders);
export const apiDelete = <T>(path: string, extraHeaders?: Record<string, string>): Promise<T> =>
  mutate<T>("DELETE", path, undefined, extraHeaders);

/** Builds the `If-Match` header value from a bare ETag as returned in API response
 * bodies (see docs/09-api-contract.md — "strong ETag plus If-Match"). */
export const ifMatchHeader = (eTag: string): Record<string, string> => ({ "If-Match": `"${eTag}"` });

export function resetCsrfCache(): void {
  cachedCsrf = null;
}
