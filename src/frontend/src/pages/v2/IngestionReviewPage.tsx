import { useCallback, useEffect, useRef, useState, type JSX } from "react";
import { Link, useParams } from "react-router";
import { ApiError } from "../../api/client";
import { decideProposal, getIngestionProposal, patchProposal, problemMessage, publishProposal, retryProposal } from "../../api/intake";
import type { IngestionProposalDetail, ProblemDetails } from "../../api/intakeTypes";
import { ErrorState } from "../../components/ingestion/ErrorState";
import { LoadingState } from "../../components/ingestion/LoadingState";
import { MobileReviewPanels } from "../../components/ingestion/MobileReviewPanels";
import { ProposalContentDiff } from "../../components/ingestion/ProposalContentDiff";
import { ProposalDecisionPane, type ProposalAction } from "../../components/ingestion/ProposalDecisionPane";
import { ProposalEvidencePane } from "../../components/ingestion/ProposalEvidencePane";
import { ProposalMetadataForm } from "../../components/ingestion/ProposalMetadataForm";
import { ProposalQueuePane } from "../../components/ingestion/ProposalQueuePane";
import { ProposalReviewHistory } from "../../components/ingestion/ProposalReviewHistory";
import { ProposalSourceList } from "../../components/ingestion/ProposalSourceList";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { canMutateProposal } from "./ingestionProposalMutations";

function problemFrom(error: unknown): ProblemDetails {
  const source = error instanceof ApiError ? error.problem : {};
  return { title: problemMessage(source).title, ...(source.status !== undefined ? { status: source.status } : {}), ...(source.correlationId ? { correlationId: source.correlationId } : {}) };
}
function idempotencyKey() { return globalThis.crypto?.randomUUID?.() ?? `publish-${Date.now()}-${Math.random().toString(36).slice(2)}`; }

export default function IngestionReviewPage(): JSX.Element {
  useDocumentTitle("Voorstel beoordelen"); const { proposalId = "" } = useParams(); const [detail, setDetail] = useState<IngestionProposalDetail | null>(null); const [problem, setProblem] = useState<ProblemDetails | null>(null); const [feedback, setFeedback] = useState<{ proposalId: string; message: string } | null>(null); const [pending, setPending] = useState(false); const [publishOpen, setPublishOpen] = useState(false); const [refresh, setRefresh] = useState(0); const [mobileStep, setMobileStep] = useState<"sources" | "evidence" | "decision">("sources"); const publishConfirmRef = useRef<HTMLButtonElement>(null); const publishTriggerRef = useRef<HTMLButtonElement>(null); const mobilePanelRef = useRef<HTMLElement>(null);
  const reload = useCallback(async (signal?: AbortSignal, preserveProblem = false) => { if (!proposalId) return; try { const next = await getIngestionProposal(proposalId, signal); if (!signal?.aborted) { setDetail(next); if (!preserveProblem) setProblem(null); } } catch (error) { if (!signal?.aborted) setProblem(problemFrom(error)); } }, [proposalId]);
  useEffect(() => {
    const controller = new AbortController();
    if (!proposalId) return () => controller.abort();

    getIngestionProposal(proposalId, controller.signal)
      .then((next) => {
        if (!controller.signal.aborted) {
          setDetail(next);
          setProblem(null);
        }
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) setProblem(problemFrom(error));
      });

    return () => controller.abort();
  }, [proposalId, refresh]);
  useEffect(() => { if (publishOpen) publishConfirmRef.current?.focus(); }, [publishOpen]);
  useEffect(() => { if (!publishOpen) return; const containFocus = (event: KeyboardEvent) => { if (event.key !== "Tab") return; const dialog = document.querySelector<HTMLElement>('[role="dialog"][aria-modal="true"]'); const focusable = Array.from(dialog?.querySelectorAll<HTMLElement>('a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])') ?? []); const first = focusable[0]; const last = focusable.at(-1); if (!first || !last) return; if (event.shiftKey && document.activeElement === first) { event.preventDefault(); last.focus(); } else if (!event.shiftKey && document.activeElement === last) { event.preventDefault(); first.focus(); } }; document.addEventListener("keydown", containFocus); return () => document.removeEventListener("keydown", containFocus); }, [publishOpen]);
  useEffect(() => { mobilePanelRef.current?.focus(); }, [mobileStep]);
  const closePublish = () => { setPublishOpen(false); publishTriggerRef.current?.focus(); };
  const conflict = async (error: unknown) => { const next = problemFrom(error); setProblem(next); setFeedback(null); if (next.status === 409 || next.status === 412) { await reload(undefined, true); } };
  const save = async (patch: { manifest?: string; rationale?: string }) => { if (!detail || detail.id !== proposalId || !canMutateProposal(detail, "edit")) return; setPending(true); try { setDetail(await patchProposal(detail.id, patch, detail.etag)); } catch (error) { await conflict(error); } finally { setPending(false); } };
  const action = async (kind: ProposalAction, comment?: string) => { if (!detail || detail.id !== proposalId || !canMutateProposal(detail, kind)) return; if (kind === "publish") { setPublishOpen(true); return; } setPending(true); setFeedback(null); try { const next = kind === "retry" ? await retryProposal(detail.id, {}, detail.etag, idempotencyKey()) : await decideProposal(detail.id, kind === "requestChanges" ? "request-changes" : kind, comment ? { comment } : {}, detail.etag); setDetail(next); setProblem(null); setFeedback({ proposalId: next.id, message: kind === "requestChanges" ? "Wijzigingen zijn gevraagd." : kind === "approve" ? "Voorstel goedgekeurd." : kind === "reject" ? "Voorstel afgewezen." : "Analyse opnieuw gestart." }); } catch (error) { await conflict(error); } finally { setPending(false); } };
  const confirmPublish = async () => { if (!detail || detail.id !== proposalId || !canMutateProposal(detail, "publish")) return; setPending(true); setPublishOpen(false); setFeedback(null); try { const published = await publishProposal(detail.id, { decision: "approve" }, detail.etag, idempotencyKey()); setDetail(published); setProblem(null); setFeedback({ proposalId: published.id, message: "Publicatie voltooid." }); } catch (error) { await conflict(error); } finally { setPending(false); } };
  if ((!detail || detail.id !== proposalId) && !problem) return <main id="main-content" tabIndex={-1} className="workspace-page"><LoadingState /></main>;
  if (!detail) { const recovery = problemMessage(problem ?? {}); return <main id="main-content" tabIndex={-1} className="workspace-page"><ErrorState error={problem ?? { title: recovery.title }} />{recovery.action === "return" ? <Link className="button secondary" to="/knowledge">Terug naar kennisbank</Link> : <button type="button" className="button secondary" onClick={() => setRefresh((current) => current + 1)}>{recovery.action === "refresh" ? "Voorstel vernieuwen" : "Opnieuw proberen"}</button>}{problem?.correlationId && <p>Referentie: {problem.correlationId}</p>}</main>; }
  const recovery = problem ? problemMessage(problem) : null;
  const hasSourceScanFailure = detail.sources.some((source) => /fail|error|reject|malware|blocked/i.test(source.scanResult));
  const problemPanel = problem && <div className="ingestion-review-problem"><ErrorState error={problem} />{recovery?.action === "return" ? <Link className="button secondary" to="/knowledge">Terug naar kennisbank</Link> : <button type="button" className="button secondary" onClick={() => setRefresh((current) => current + 1)}>{recovery?.action === "refresh" ? "Voorstel vernieuwen" : "Opnieuw proberen"}</button>}{problem.correlationId && <p>Referentie: {problem.correlationId}</p>}</div>;
  return <main id="main-content" tabIndex={-1} className="workspace-page ingestion-review-page"><h1 className="sr-only mobile-review-title" aria-hidden={mobileStep === "sources"}>Voorstel beoordelen</h1>{problemPanel}{feedback?.proposalId === proposalId && <p className="ingestion-review-feedback" role="status">{feedback.message}</p>}<MobileReviewPanels detail={detail} step={mobileStep} onStepChange={setMobileStep} /><div className="ingestion-review-grid"><section ref={mobileStep === "sources" ? mobilePanelRef : undefined} className="mobile-review-panel proposal-sources-panel" data-mobile-step="sources" data-mobile-active={mobileStep === "sources"} aria-label="Bronnen" tabIndex={-1}><ProposalQueuePane detail={detail} /><ProposalSourceList sources={detail.sources} /></section><section ref={mobileStep === "evidence" ? mobilePanelRef : undefined} className="mobile-review-panel ingestion-review-main" data-mobile-step="evidence" data-mobile-active={mobileStep === "evidence"} aria-label="Analyse en onderbouwing" tabIndex={-1}>{hasSourceScanFailure && <p className="ingestion-guard-message" role="status" aria-label="Bronwaarschuwing">Minstens één bron kon niet worden verwerkt.</p>}{detail.status === "Published" && detail.publishedPageId && <section className="ingestion-publication-result" role="status" aria-label="Publicatie voltooid"><h2>Publicatie voltooid</h2><p>Pagina: {detail.publishedPageId}</p>{detail.publishedPageRevisionNumber != null && <p>Paginarevisie: {detail.publishedPageRevisionNumber}</p>}<p>Referentie: {detail.correlationId}</p></section>}<ProposalEvidencePane detail={detail} /><ProposalContentDiff diff={detail.diff} mutationKind={detail.mutationKind} /><ProposalMetadataForm detail={detail} disabled={!canMutateProposal(detail, "edit") || pending} onSave={save} /><ProposalReviewHistory revisions={detail.revisions} /></section><section ref={mobileStep === "decision" ? mobilePanelRef : undefined} className="mobile-review-panel" data-mobile-step="decision" data-mobile-active={mobileStep === "decision"} tabIndex={-1}><ProposalDecisionPane detail={detail} pending={pending} canMutate={(kind) => canMutateProposal(detail, kind)} onAction={action} publishTriggerRef={publishTriggerRef} /></section></div>{publishOpen && <div className="dialog-overlay" role="presentation"><section className="editorial-dialog proposal-publish-dialog" role="dialog" aria-modal="true" aria-label="Publicatie bevestigen" onKeyDown={(event) => { if (event.key === "Escape") closePublish(); }}><h2>Publicatie bevestigen</h2><p>U publiceert {detail.mutationKind === "UpdatePage" ? "een update" : "een nieuwe pagina"} naar <strong>{detail.destination?.title || "de gekozen bestemming"}</strong>.</p><ul><li>Bijlagen: {detail.attachments.length}</li><li>Waarschuwingen: {detail.warnings.length}</li><li>Verwachte paginaversie: {detail.expectedTargetETag || "niet van toepassing"}</li><li>Voorstelrevisie: {detail.revisionNumber}</li></ul><div className="dialog-actions"><button className="button secondary" type="button" onClick={closePublish}>Annuleren</button><button ref={publishConfirmRef} className="button primary" type="button" disabled={pending} onClick={() => void confirmPublish()}>Definitief publiceren</button></div></section></div>}</main>;
}
