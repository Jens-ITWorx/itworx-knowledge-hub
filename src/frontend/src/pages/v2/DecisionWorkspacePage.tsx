import { useNavigate, useOutletContext, useParams } from "react-router";
import type { SessionResponse } from "../../api/types";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { DecisionDetailView } from "../projects/DecisionDetailView";

export default function DecisionWorkspacePage() {
  useDocumentTitle("Architectuurbeslissing");
  const { projectId, decisionId } = useParams();
  const navigate = useNavigate();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  // Keyed by decisionId: this route reuses one element across navigations between
  // different decisions (lineage links, browser back/forward), and DecisionDetailView
  // relies on its caller to remount it on id change rather than resetting its own
  // state inside an effect (react-hooks/set-state-in-effect) — see its own comment.
  return <DecisionDetailView key={decisionId} decisionId={decisionId ?? ""} canEdit={session.role !== "Reader"} onBack={() => { void navigate(`/projects/${projectId}`); }} onNavigateToPage={(pageId) => { void navigate(`/knowledge/${pageId}`); }} onNavigateToDecision={(id) => { void navigate(`/projects/${projectId}/decisions/${id}`); }} />;
}
