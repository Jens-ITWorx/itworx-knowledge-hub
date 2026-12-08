import type { IngestionProposalDetail } from "../../api/intakeTypes";
import { isRetryEligible } from "../../api/intake";
import type { ProposalAction } from "../../components/ingestion/ProposalDecisionPane";

export type ProposalMutationAction = "edit" | ProposalAction;

const terminalStatuses = new Set(["Published", "Rejected"]);
const hasFailedScan = (value: string) => /fail|error|reject|malware|blocked/i.test(value);

export function canMutateProposal(
  detail: IngestionProposalDetail,
  action: ProposalMutationAction,
): boolean {
  if (!detail.etag?.trim() || terminalStatuses.has(detail.status)) return false;

  if (action === "edit") {
    return detail.permissions.canEdit && (
      detail.status === "Received"
      || detail.status === "ChangesRequested"
      || detail.status === "ReadyForReview"
      || detail.status === "Approved"
    );
  }

  if (action === "requestChanges") {
    return detail.permissions.canDecide && (
      detail.status === "ReadyForReview" || detail.status === "Approved"
    );
  }

  if (action === "approve" || action === "reject") {
    return detail.permissions.canDecide && detail.status === "ReadyForReview";
  }

  if (action === "publish") {
    return detail.permissions.canPublish
      && detail.status === "Approved"
      && !detail.sources.some((source) => hasFailedScan(source.scanResult));
  }

  return isRetryEligible(detail);
}
