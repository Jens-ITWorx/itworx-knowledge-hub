import { useMemo } from "react";

/**
 * One stable `dangerouslySetInnerHTML` object per HTML string. React 19.2 re-assigned
 * `innerHTML` whenever that object changed identity, so an inline `{ __html }` replaced
 * the rendered DOM on every re-render: focus was lost, and attributes or state added to
 * the server-sanitized content disappeared. React 19.3 compares the string instead; this
 * hook keeps the behaviour independent of the React version. Only pass HTML the server
 * already sanitized.
 */
export function useStableHtml(html: string | null | undefined): { __html: string } {
  const value = html ?? "";
  return useMemo(() => ({ __html: value }), [value]);
}
