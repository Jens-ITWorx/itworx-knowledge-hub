type Deployment = { repositoryUrl: string; commit: string; imageReference: string; imageDigest: string; deployedAt: string | null };
type Health = { state: string; provenance: { observedAt: string } };
type Backup = { lastSuccessfulAt: string | null; restoreTested: boolean };
type Evidence = { deployments: Deployment[]; healthObservations: Health[]; backups: Backup[]; service?: { presence: string } };
export type EvidenceState = "Verified" | "Current" | "Stale" | "Degraded" | "Failed" | "Unknown";
export type DeploymentStep = { label: string; state: EvidenceState; detail: string };

function recent(value: string | null | undefined, now: number, hours = 24) {
  if (!value) return "Unknown" as const;
  const timestamp = Date.parse(value);
  if (!Number.isFinite(timestamp) || timestamp > now) return "Unknown" as const;
  return now - timestamp <= hours * 3_600_000 ? "Current" as const : "Stale" as const;
}

export function deploymentEvidence(evidence: Evidence, now = Date.now()): DeploymentStep[] {
  const deployment = [...evidence.deployments].sort((a, b) => (Date.parse(b.deployedAt ?? "") || 0) - (Date.parse(a.deployedAt ?? "") || 0))[0];
  const health = [...evidence.healthObservations].sort((a, b) => Date.parse(b.provenance.observedAt) - Date.parse(a.provenance.observedAt))[0];
  const backup = [...evidence.backups].sort((a, b) => (Date.parse(b.lastSuccessfulAt ?? "") || 0) - (Date.parse(a.lastSuccessfulAt ?? "") || 0))[0];
  const healthAge = recent(health?.provenance.observedAt, now);
  const absent = evidence.service?.presence === "Missing" || evidence.service?.presence === "Archived";
  const healthState: EvidenceState = absent ? "Unknown" : !health || healthAge !== "Current" ? healthAge : health.state === "Healthy" ? "Current" : health.state === "Degraded" ? "Degraded" : ["Unhealthy", "Stopped"].includes(health.state) ? "Failed" : "Unknown";
  return [
    { label: "Repository", state: deployment?.repositoryUrl && /^(?:[a-f0-9]{40}|[a-f0-9]{64})$/i.test(deployment.commit) ? "Current" : "Unknown", detail: deployment?.commit || "Geen broncommit vastgelegd" },
    { label: "Build", state: "Unknown", detail: "Geen CI-run of gevalideerd buildresultaat aangeleverd" },
    { label: "Image", state: /^sha256:[a-f0-9]{64}$/i.test(deployment?.imageDigest ?? "") ? "Current" : "Unknown", detail: deployment?.imageDigest || "Geen onveranderlijke image-digest vastgelegd" },
    { label: "Deployment", state: deployment?.deployedAt && Number.isFinite(Date.parse(deployment.deployedAt)) && Date.parse(deployment.deployedAt) <= now ? "Current" : "Unknown", detail: deployment?.deployedAt || "Geen deploymenttijd vastgelegd" },
    { label: "Health", state: healthState, detail: absent ? "Service niet aanwezig; historische health is geen actuele controle" : health ? `${health.state} · ${health.provenance.observedAt}` : "Geen healthcheck waargenomen" },
    { label: "Back-up", state: recent(backup?.lastSuccessfulAt, now), detail: backup?.lastSuccessfulAt ? `${backup.lastSuccessfulAt} · herstel ${backup.restoreTested ? "als getest gerapporteerd" : "niet geverifieerd"}` : "Geen geslaagde back-up waargenomen" },
  ];
}
