/** Splits a server snippet on its `**term**` highlight markers. Everything is returned
 * as plain strings; nothing is ever interpreted as HTML or Markdown. */
export function snippetParts(snippet: string): { text: string; highlighted: boolean }[] {
  const parts: { text: string; highlighted: boolean }[] = [];
  const pattern = /\*\*(.+?)\*\*/g;
  let last = 0;
  for (let match = pattern.exec(snippet); match; match = pattern.exec(snippet)) {
    if (match.index > last) parts.push({ text: snippet.slice(last, match.index), highlighted: false });
    parts.push({ text: match[1] ?? "", highlighted: true });
    last = match.index + match[0].length;
  }
  if (last < snippet.length) parts.push({ text: snippet.slice(last), highlighted: false });
  return parts;
}
