import { useMemo } from "react";

/**
 * One stable `dangerouslySetInnerHTML` object per HTML string. React 19 re-assigns
 * `innerHTML` whenever that object changes identity, so an inline `{ __html }` replaces
 * the rendered DOM on every re-render: focus is lost, and attributes or state added to
 * the server-sanitized content disappear. Only pass HTML the server already sanitized.
 */
export function useStableHtml(html: string | null | undefined): { __html: string } {
  const value = html ?? "";
  return useMemo(() => ({ __html: value }), [value]);
}
