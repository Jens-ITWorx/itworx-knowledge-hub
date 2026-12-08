import { useNavigate, useOutletContext, useParams } from "react-router";
import type { SessionResponse } from "../../api/types";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { RunbookDetailView } from "../projects/RunbookDetailView";
// Keyed by runbookId: RunbookDetailView relies on its caller to remount it on id
// change (browser back/forward between two runbooks) rather than resetting its own
// state inside an effect — see DecisionWorkspacePage/DecisionDetailView's identical
// V2-M2 routing-audit note.
export default function RunbookWorkspacePage() { useDocumentTitle("Runbook"); const { runbookId } = useParams(); const navigate = useNavigate(); const { session } = useOutletContext<{ session: SessionResponse }>(); return <RunbookDetailView key={runbookId} runbookId={runbookId ?? ""} canEdit={session.role !== "Reader"} onBack={() => { void navigate("/runbooks"); }} onNavigateToPage={(pageId) => { void navigate(`/knowledge/${pageId}`); }} />; }
