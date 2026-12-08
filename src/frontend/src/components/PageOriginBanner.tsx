import { GitBranch } from "lucide-react";
import type { PageOriginInfo } from "../api/knowledgeTypes";

/** Shows where a mirrored page comes from (M13, ADR-045) and what can be edited here. */
export function PageOriginBanner({ origin, editing = false }: { origin: PageOriginInfo; editing?: boolean }) {
  return <aside className={origin.state === "Conflict" ? "page-origin conflict" : "page-origin"} aria-label="Herkomst van deze pagina">
    <GitBranch size={16} aria-hidden="true" />
    <p>
      <strong>Uit Gitea</strong> · {origin.repository}/<code>{origin.path}</code> · versie <code>{origin.commitSha.slice(0, 7)}</code>
      {origin.webUrl && <> · <a href={origin.webUrl} target="_blank" rel="noreferrer noopener">Bekijk in Gitea</a></>}
      <br />
      {origin.state === "Conflict"
        ? "Het brondeel werd hier gewijzigd en wordt niet meer bijgewerkt tot een beheerder het conflict oplost."
        : editing
          ? "Titel en brondeel beheer je in Gitea; hier kan je alleen de eigen notities, labels, type en status aanpassen."
          : "Titel en brondeel worden automatisch bijgewerkt vanuit Gitea. Eigen notities en labels kan je hier toevoegen."}
    </p>
  </aside>;
}
