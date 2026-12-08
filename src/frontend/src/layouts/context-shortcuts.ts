/**
 * Shortcuts are only listed where they actually fire (OUX-3). Ctrl+E is registered by
 * PageViewPage and only for a user who may edit; Ctrl+S is registered by the editor
 * route itself. Listing all three on every route -- which is what this panel used to do
 * -- advertises two keystrokes that silently do nothing nearly everywhere.
 */
export function activeShortcuts(pathname: string, canEdit: boolean) {
  const shortcuts: { label: string; keys: string }[] = [
    { label: "Opdrachten", keys: "Ctrl K" },
  ];
  const inEditor =
    pathname === "/knowledge/new" ||
    /^\/knowledge\/[^/]+(?:\/[^/]+)?\/edit$/.test(pathname);
  const onKnowledgeDocument = pathname.startsWith("/knowledge/") && !inEditor;
  if (canEdit && onKnowledgeDocument) shortcuts.push({ label: "Bewerken", keys: "Ctrl E" });
  if (inEditor) shortcuts.push({ label: "Opslaan", keys: "Ctrl S" });
  return shortcuts;
}
