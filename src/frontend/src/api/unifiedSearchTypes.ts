export type UnifiedSearchKind = "knowledge" | "projects" | "services" | "runbooks" | "decisions";

export type UnifiedSearchItem = {
  kind: UnifiedSearchKind;
  id: string;
  title: string;
  summary: string;
  snippet: string;
  updatedAt: string;
  href: string;
  /** Knowledge results: readable ancestor titles from the root to the parent. */
  path?: string[] | null;
  /** True when the path stops before the root (unreadable ancestor or depth bound). */
  pathTruncated?: boolean;
};

export type UnifiedSearchResponse = {
  items: UnifiedSearchItem[];
  counts: Record<UnifiedSearchKind | "total", number>;
  nextCursor: string | null;
};

export const searchKindLabels: Record<UnifiedSearchKind, string> = {
  knowledge: "Kennis", projects: "Projecten", services: "Services", runbooks: "Runbooks", decisions: "Besluiten",
};

export function safeSearchHref(href: string) {
  return href.startsWith("/") && !href.startsWith("//") && !href.includes("\\") ? href : "/search";
}
