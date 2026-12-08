import { describe, expect, it } from "vitest";
import { activeShortcuts } from "./context-shortcuts";

/**
 * The context inspector used to advertise Ctrl+E and Ctrl+S on every route. Neither is
 * registered outside the knowledge document view and the editor, so most of the panel's
 * "Sneltoetsen" section was describing keystrokes that did nothing.
 */
describe("context inspector shortcuts", () => {
  const keys = (pathname: string, canEdit: boolean) =>
    activeShortcuts(pathname, canEdit).map((shortcut) => shortcut.keys);

  it("offers only the command palette on operational routes", () => {
    expect(keys("/", true)).toEqual(["Ctrl K"]);
    expect(keys("/infrastructure/services", true)).toEqual(["Ctrl K"]);
    expect(keys("/projects/9f1", true)).toEqual(["Ctrl K"]);
  });

  it("offers Ctrl+E only where the document view registers it", () => {
    expect(keys("/knowledge/9f1/netwerk", true)).toEqual(["Ctrl K", "Ctrl E"]);
    expect(keys("/knowledge/9f1", true)).toEqual(["Ctrl K", "Ctrl E"]);
    // The knowledge landing page is not a document, so there is nothing to edit.
    expect(keys("/knowledge", true)).toEqual(["Ctrl K"]);
  });

  it("never offers Ctrl+E to a reader who cannot edit", () => {
    expect(keys("/knowledge/9f1/netwerk", false)).toEqual(["Ctrl K"]);
  });

  it("offers Ctrl+S only inside the editor, and stops offering Ctrl+E there", () => {
    expect(keys("/knowledge/9f1/netwerk/edit", true)).toEqual(["Ctrl K", "Ctrl S"]);
    expect(keys("/knowledge/9f1/edit", true)).toEqual(["Ctrl K", "Ctrl S"]);
    expect(keys("/knowledge/new", true)).toEqual(["Ctrl K", "Ctrl S"]);
  });
});
