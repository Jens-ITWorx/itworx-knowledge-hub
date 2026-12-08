import { useEffect, useMemo } from "react";
import { useNavigate, useParams, useSearchParams } from "react-router";
import { newUuid } from "../../lib/uuid";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { PageEditorPage } from "../knowledge/PageEditorPage";

export default function KnowledgeEditorRoute({ mode }: { mode: "create" | "edit" }) {
  const { pageId } = useParams();
  const [params, setParams] = useSearchParams();
  const navigate = useNavigate();
  useDocumentTitle(mode === "create" ? "Nieuwe pagina" : "Pagina bewerken");
  const parent = params.get("parent");

  // A stable per-compose draft key that survives a hard refresh (V2-R1, audit finding
  // M3 "refresh en draft recovery"): read back from the URL if a page reload brought
  // us here with one already, otherwise generated once per distinct `parent` target.
  // Depending on `parent` (not just `[]`) means navigating to compose a *different*
  // new page (a different parent) correctly starts a fresh key instead of reusing an
  // unrelated in-progress draft — this route component itself does not remount on a
  // query-only navigation (only PageEditorPage's own `key` below does), so this must
  // be re-derived explicitly rather than assumed stable.
  const resumeKey = useMemo(
    () => (mode === "create" ? (params.get("draft") ?? `new-${newUuid()}`) : null),
    // Deliberately excludes `params`/`setParams`: only `parent` changing should
    // regenerate the key, not every unrelated query-string change.
    // eslint-disable-next-line react-hooks/exhaustive-deps
    [mode, parent]
  );

  useEffect(() => {
    if (mode === "create" && resumeKey && params.get("draft") !== resumeKey) {
      const next = new URLSearchParams(params);
      next.set("draft", resumeKey);
      setParams(next, { replace: true });
    }
  }, [mode, resumeKey, params, setParams]);

  const routeProps = mode === "edit" && pageId ? { pageId } : { parentPageId: parent };
  return (
    <PageEditorPage
      key={pageId ?? resumeKey ?? `new-${parent ?? "root"}`}
      mode={mode}
      resumeKey={resumeKey ?? undefined}
      {...routeProps}
      onSaved={(id) => {
        void navigate(`/knowledge/${id}`);
      }}
      onCancel={() => {
        void navigate(pageId ? `/knowledge/${pageId}` : parent ? `/knowledge/${parent}` : "/knowledge");
      }}
    />
  );
}
