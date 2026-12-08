import { HighlightStyle, syntaxHighlighting } from "@codemirror/language";
import { EditorView } from "@codemirror/view";
import type { Extension } from "@codemirror/state";
import { tags as t } from "@lezer/highlight";

/**
 * Appearance for the Markdown editor.
 *
 * `@uiw/react-codemirror` installs its own `light` theme unless it is told not to, and
 * that theme hardcodes a white `.cm-editor` background. Combined with
 * `.editor-code-pane .cm-editor { color: var(--text) }` in design-system/editor.css, the
 * dark theme rendered near-white text on a white panel, and every Markdown syntax marker
 * in CodeMirror's default *light* highlight colours — near-black `##`, `**` and backticks
 * on top of that. The editor was effectively unreadable in either direction.
 *
 * PageEditorPage therefore passes `theme="none"` and applies what follows instead. Every
 * colour is a design token rather than a literal, so the editor follows `data-theme`
 * live, in the same repaint as the rest of the application — no extension has to be
 * rebuilt when the user switches theme, which matters because the editor's extension
 * array is memoised for the lifetime of the component.
 *
 * Because `theme="none"` also removes that library theme's chrome, everything CodeMirror
 * would otherwise leave at its light-mode defaults is specified here: selection, cursor,
 * search panel, autocomplete popup, matching brackets and fold placeholders.
 */

const selection = "color-mix(in srgb, var(--accent) 28%, transparent)";

const markdownHighlight = HighlightStyle.define([
  { tag: t.heading1, color: "var(--accent-strong)", fontWeight: "700", fontSize: "1.2em" },
  { tag: t.heading2, color: "var(--accent-strong)", fontWeight: "700", fontSize: "1.1em" },
  { tag: [t.heading3, t.heading4, t.heading5, t.heading6], color: "var(--accent-strong)", fontWeight: "700" },
  // The literal Markdown syntax: `##`, `**`, `>`, backticks, list bullets. Deliberately
  // the quietest thing on screen — it is scaffolding, not content.
  { tag: t.processingInstruction, color: "var(--text-faint)" },
  { tag: t.strong, color: "var(--text)", fontWeight: "700" },
  { tag: t.emphasis, color: "var(--text)", fontStyle: "italic" },
  { tag: t.strikethrough, color: "var(--text-faint)", textDecoration: "line-through" },
  { tag: [t.link, t.url], color: "var(--accent)", textDecoration: "underline", textUnderlineOffset: "0.2em" },
  // Mixed toward --text rather than used raw: bare --viz-secondary measures 4.3:1 on the
  // light theme's white editor surface, just under the 4.5:1 floor. The mix darkens it in
  // light mode and lightens it in dark mode, so one declaration clears AA in both (5.7:1
  // and 9.5:1 measured).
  { tag: t.monospace, color: "color-mix(in srgb, var(--viz-secondary) 80%, var(--text))" },
  { tag: t.quote, color: "var(--text-muted)", fontStyle: "italic" },
  { tag: t.list, color: "var(--accent)" },
  { tag: t.contentSeparator, color: "var(--text-faint)" },
  { tag: t.escape, color: "var(--warning)" },
  { tag: t.invalid, color: "var(--danger)" }
]);

const appearanceTheme = EditorView.theme({
  "&": { height: "100%", background: "transparent", color: "var(--text)" },
  ".cm-scroller": { fontFamily: "var(--font-mono)", lineHeight: "1.65" },
  ".cm-content": { padding: "18px 8px", caretColor: "var(--accent)" },
  ".cm-gutters": { background: "var(--surface-low)", color: "var(--text-faint)", border: "0" },
  ".cm-activeLine": { background: "color-mix(in srgb, var(--accent) 5%, transparent)" },
  ".cm-activeLineGutter": { background: "var(--accent-soft)", color: "var(--accent-strong)" },
  ".cm-foldPlaceholder": {
    border: "1px solid var(--border-subtle)", borderRadius: "var(--radius-sm)",
    background: "var(--surface-raised)", color: "var(--text-muted)", padding: "0 .35rem"
  },

  ".cm-cursor, .cm-dropCursor": { borderLeftColor: "var(--accent)", borderLeftWidth: "2px" },
  "&.cm-focused .cm-selectionBackground, .cm-selectionBackground, .cm-content ::selection": { background: selection },
  ".cm-selectionMatch": { background: "color-mix(in srgb, var(--accent) 16%, transparent)" },
  "&.cm-focused .cm-matchingBracket": {
    background: "color-mix(in srgb, var(--accent) 22%, transparent)", color: "inherit", outline: "0"
  },
  "&.cm-focused .cm-nonmatchingBracket": { background: "var(--danger-soft)", color: "var(--danger)" },

  ".cm-searchMatch": { background: "color-mix(in srgb, var(--warning) 30%, transparent)", outline: "0" },
  ".cm-searchMatch.cm-searchMatch-selected": { background: "color-mix(in srgb, var(--accent) 45%, transparent)" },

  ".cm-panels": { background: "var(--surface-low)", color: "var(--text)" },
  ".cm-panels.cm-panels-bottom": { borderTop: "1px solid var(--border-subtle)" },
  ".cm-panels.cm-panels-top": { borderBottom: "1px solid var(--border-subtle)" },
  ".cm-panel input, .cm-panel button, .cm-panel select": {
    border: "1px solid var(--border)", borderRadius: "var(--radius-md)",
    background: "var(--surface)", color: "var(--text)", padding: "0 .35rem"
  },
  ".cm-panel label": { color: "var(--text-muted)" },
  ".cm-button": { backgroundImage: "none" },

  ".cm-tooltip": {
    border: "1px solid var(--border-subtle)", borderRadius: "var(--radius-md)",
    background: "var(--surface-overlay)", color: "var(--text)", boxShadow: "var(--shadow-raised)"
  },
  ".cm-tooltip.cm-tooltip-autocomplete > ul > li": { color: "var(--text)", padding: "2px .4rem" },
  ".cm-tooltip.cm-tooltip-autocomplete > ul > li[aria-selected]": {
    background: "var(--accent-soft)", color: "var(--accent-strong)"
  },
  ".cm-completionDetail": { color: "var(--text-faint)", fontStyle: "normal" },
  ".cm-completionIcon": { color: "var(--text-faint)" }
});

/** Drop-in replacement for the editor's former inline `EditorView.theme(...)` call. */
export const editorAppearance: Extension = [appearanceTheme, syntaxHighlighting(markdownHighlight)];
