export type OutlineHeading = { id: string; text: string; level: 2 | 3 };

/**
 * Reads the h2/h3 headings and their renderer-generated IDs (Markdig auto identifiers,
 * kept by the server sanitizer) from already-sanitized page HTML. Parsing is
 * read-only: nothing from this document is ever inserted back into the page. Headings
 * without an ID or text are skipped; a repeated ID keeps only its first heading, so
 * every outline link has exactly one target.
 */
export function extractOutline(renderedHtml: string): OutlineHeading[] {
  if (typeof DOMParser === "undefined") return [];
  const document = new DOMParser().parseFromString(renderedHtml, "text/html");
  const seen = new Set<string>();
  const headings: OutlineHeading[] = [];
  for (const element of document.querySelectorAll("h2, h3")) {
    const id = element.id.trim();
    const text = (element.textContent ?? "").replace(/\s+/g, " ").trim();
    if (!id || !text || seen.has(id)) continue;
    seen.add(id);
    headings.push({ id, text, level: element.tagName === "H2" ? 2 : 3 });
  }
  return headings;
}
