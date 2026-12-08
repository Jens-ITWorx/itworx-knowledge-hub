import type { InfrastructureServiceDetail } from "../api/infrastructureTypes";
import { StatusBadge } from "./ProductPrimitives";
import { deploymentEvidence } from "./deployment-evidence";

export function DeploymentEvidence({ detail }: { detail: InfrastructureServiceDetail }) {
  return <ol className="deployment-flow" aria-label="Deployment-evidence">{deploymentEvidence(detail).map((step) => <li key={step.label} className={`evidence-${step.state.toLowerCase()}`}><strong>{step.label}</strong><StatusBadge value={step.state} /><small>{step.detail}</small></li>)}</ol>;
}
