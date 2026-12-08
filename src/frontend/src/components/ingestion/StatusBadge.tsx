import { BookOpenCheck, CheckCircle2, CircleX, ClipboardCheck, Inbox, LoaderCircle, MessageSquareWarning, TriangleAlert, Upload, type LucideIcon } from "lucide-react";
import type { JSX } from "react";
import type { IngestionProposalStatus } from "../../api/intakeTypes";

type StatusPresentation = { label: string; icon: LucideIcon; tone: "neutral" | "warning" | "positive" | "critical" };

const presentations: Record<IngestionProposalStatus, StatusPresentation> = {
  Received: { label: "Ontvangen", icon: Inbox, tone: "neutral" },
  Analyzing: { label: "Wordt geanalyseerd", icon: LoaderCircle, tone: "warning" },
  ReadyForReview: { label: "Klaar voor beoordeling", icon: ClipboardCheck, tone: "warning" },
  ChangesRequested: { label: "Wijzigingen gevraagd", icon: MessageSquareWarning, tone: "warning" },
  Approved: { label: "Goedgekeurd", icon: CheckCircle2, tone: "positive" },
  Publishing: { label: "Wordt gepubliceerd", icon: Upload, tone: "warning" },
  Published: { label: "Gepubliceerd", icon: BookOpenCheck, tone: "positive" },
  Rejected: { label: "Afgewezen", icon: CircleX, tone: "critical" },
  Failed: { label: "Mislukt", icon: TriangleAlert, tone: "critical" },
};

const unknownPresentation: StatusPresentation = { label: "Onbekende status", icon: TriangleAlert, tone: "neutral" };

export function StatusBadge({ status, label }: { status: IngestionProposalStatus; label?: string }): JSX.Element {
  // The API enum is additive. A newer server must not leak its raw enum into the UI
  // or prevent a reviewer from reading the rest of a queue row.
  const presentation = presentations[status] ?? unknownPresentation;
  const Icon = presentation.icon;

  return <span className={`ingestion-status-badge ${presentation.tone}`} role="status" data-status={status}><Icon aria-hidden="true" role="img" size={15} />{label ?? presentation.label}</span>;
}
