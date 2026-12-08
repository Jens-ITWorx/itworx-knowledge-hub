import { snippetParts } from "../lib/snippetParts";

/** Renders a search snippet with its matches marked. React escapes every part, so a
 * snippet containing `<script>` or Markdown stays visible text. */
export function HighlightedSnippet({ snippet, className }: { snippet: string; className?: string }) {
  return (
    <span className={className}>
      {snippetParts(snippet).map((part, index) =>
        part.highlighted ? <mark key={index}>{part.text}</mark> : <span key={index}>{part.text}</span>,
      )}
    </span>
  );
}
