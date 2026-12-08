import {
  ExternalLink,
  FileText,
  Box,
  GitBranch,
  Milestone,
  Radio,
  ShieldAlert,
} from "lucide-react";
import { useMemo } from "react";
import { Link, useNavigate, useOutletContext, useParams } from "react-router";
import { useQueryClient } from "@tanstack/react-query";
import { queryKeys, useProject, useServices } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import { projectPriorityLabels, projectStatusLabels, type ProjectDetail } from "../../api/projectTypes";
import type { InfrastructureServiceSummary } from "../../api/infrastructureTypes";
import type { SessionResponse } from "../../api/types";
import { MarkdownContent } from "../../components/MarkdownContent";
import { ProjectEditDialog } from "../../components/ProjectDialogs";
import { MilestoneStateControl, ProjectDecisionDialog, ProjectDocumentDialog, ProjectDocumentUnlinkButton, ProjectMilestoneDialog, ProjectStatusControl, ProjectUpdateDialog } from "../../components/ProjectWorkspaceActions";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { usePublishActiveEntity, type ActiveEntitySummary } from "../../layouts/active-entity-context";
import { ProjectSignature } from "../../visualizations/ProjectSignature";
import { ErrorState, LoadingState } from "./RouteStates";

export default function ProjectWorkspacePage() {
  const { projectId } = useParams();
  const navigate = useNavigate();
  const { session } = useOutletContext<{ session: SessionResponse }>();
  const query = useProject(projectId);
  const client = useQueryClient();
  const servicesQuery = useServices(`includeHidden=true&projectId=${projectId}&limit=200`, !!projectId);
  const state: { kind: "ready"; project: ProjectDetail; services: InfrastructureServiceSummary[] } | { kind: "error" } | { kind: "loading" } =
    query.data && servicesQuery.data ? { kind: "ready", project: query.data, services: servicesQuery.data.items }
      : query.isError || servicesQuery.isError ? { kind: "error" } : { kind: "loading" };
  const project = query.data;
  useDocumentTitle(project?.name ?? "Project");
  // Context inspector (V2-R3): see ServiceDetailPage's identical note. Called
  // unconditionally, before any early return, so the rules of hooks are respected.
  const entitySummary = useMemo<ActiveEntitySummary | null>(() => {
    if (!project) return null;
    return {
      kind: "Project",
      title: project.name,
      badges: (
        <>
          <StatusBadge value={project.status} label={projectStatusLabels[project.status] ?? project.status} />
          <span className="source-chip automated">{projectPriorityLabels[project.priority] ?? project.priority}</span>
        </>
      ),
      facts: [
        { label: "Startdatum", value: project.startDate ? new Date(project.startDate).toLocaleDateString("nl-BE") : "Niet ingesteld" },
        { label: "Doeldatum", value: project.targetDate ? new Date(project.targetDate).toLocaleDateString("nl-BE") : "Niet ingesteld" },
        { label: "Laatst gewijzigd", value: new Date(project.updatedAt).toLocaleString("nl-BE") }
      ],
      tags: project.technologies,
      links: [
        project.repositoryUrl ? { label: "Repository", href: project.repositoryUrl } : null,
        project.liveUrl ? { label: "Live openen", href: project.liveUrl } : null,
        project.documentationUrl ? { label: "Documentatie", href: project.documentationUrl } : null,
        project.issueTrackerUrl ? { label: "Issue tracker", href: project.issueTrackerUrl } : null
      ].filter((link): link is { label: string; href: string } => link !== null)
    };
  }, [project]);
  usePublishActiveEntity(entitySummary);

  function load() {
    void client.invalidateQueries({ queryKey: queryKeys.projects });
    void servicesQuery.refetch();
  }
  if (state.kind === "loading")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState label="Projectworkspace wordt geladen…" />
      </main>
    );
  if (state.kind === "error")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState title="Project kon niet worden geladen." onRetry={load} />
      </main>
    );
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page project-workspace">
      <CachedDataNotice failed={query.isError || servicesQuery.isError} onRetry={load} />
      <nav className="breadcrumb-line">
        <Link to="/projects">Projecten</Link>
        <span>/</span>
        <span>{state.project.name}</span>
      </nav>
      <div className="project-hero">
        <div className="project-hero-copy">
          <div className="service-status-row">
            <StatusBadge value={state.project.status} label={projectStatusLabels[state.project.status] ?? state.project.status} />
            <span className="priority-badge">
              {projectPriorityLabels[state.project.priority] ?? state.project.priority} prioriteit
            </span>
          </div>
          <PageHeader
            eyebrow="Project workspace"
            title={state.project.name}
            description={
              state.project.summary || "Voeg een projectsamenvatting toe."
            }
            actions={
              <>
                {session.role !== "Reader" && (
                  <ProjectEditDialog
                    project={state.project}
                    onSaved={(updated: ProjectDetail) => { client.setQueryData([...queryKeys.projects, "detail", projectId], updated); void client.invalidateQueries({ queryKey: queryKeys.projects }); }}
                  />
                )}
                {state.project.repositoryUrl && (
                  <a
                    className="button secondary"
                    href={state.project.repositoryUrl}
                    target="_blank"
                    rel="noreferrer"
                  >
                    <GitBranch size={15} />
                    Repository
                  </a>
                )}
                {state.project.liveUrl && (
                  <a
                    className="button primary"
                    href={state.project.liveUrl}
                    target="_blank"
                    rel="noreferrer"
                  >
                    Live openen
                    <ExternalLink size={15} />
                  </a>
                )}
              </>
            }
          />
          <dl className="project-operational-summary" aria-label="Operationele projectkern">
            <div><dt>Gekoppelde services</dt><dd>{state.services.length}</dd></div>
            <div><dt>Vragen aandacht</dt><dd>{state.services.filter((service) => service.presence === "Missing" || ["Unhealthy", "Degraded"].includes(service.health)).length}</dd></div>
            <div><dt>Laatst gewijzigd</dt><dd>{new Date(state.project.updatedAt).toLocaleDateString("nl-BE")}</dd></div>
          </dl>
          {session.role !== "Reader" && <ProjectStatusControl project={state.project} onChanged={load} />}
        </div>
        <ProjectSignature project={state.project} />
      </div>
      <section className="project-kpi-strip">
        <div>
          <Radio size={16} />
          <span>Status</span>
          <strong>{projectStatusLabels[state.project.status] ?? state.project.status}</strong>
        </div>
        <div>
          <Milestone size={16} />
          <span>Mijlpalen</span>
          <strong>{state.project.milestones.length}</strong>
        </div>
        <div>
          <FileText size={16} />
          <span>Documenten</span>
          <strong>{state.project.documents.length}</strong>
        </div>
        <div>
          <ShieldAlert size={16} />
          <span>Beslissingen</span>
          <strong>{state.project.decisions.length}</strong>
        </div>
      </section>
      <div className="project-workspace-grid">
        <section className="surface-panel">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Huidige stand</p>
              <h2>Projectstatus</h2>
            </div>
          </div>
          <div className="prose-compact">
            <MarkdownContent
              markdown={state.project.currentStateMarkdown}
              emptyMessage="De huidige stand is nog niet beschreven."
            />
          </div>
          <h3>Technologie</h3>
          <div className="tag-row">
            {state.project.technologies.map((technology) => (
              <span key={technology}>{technology}</span>
            ))}
          </div>
        </section>
        <section className="surface-panel">
          <div className="section-heading"><div><p className="eyebrow">Runtimekoppelingen</p><h2>Services</h2></div><span>{state.services.length}</span></div>
          {state.services.length === 0 ? <div className="empty-inline">Nog geen services aan dit project gekoppeld.</div> : <ul className="entity-list">{state.services.map((service) => <li key={service.id}><span className="entity-icon"><Box size={16} /></span><Link to={`/infrastructure/services/${service.id}`}><strong>{service.name}</strong><small>{service.runtimeKind} · {service.imageReference}</small></Link><StatusBadge value={service.health} /></li>)}</ul>}
        </section>
        <section className="surface-panel">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Tijdlijn</p>
              <h2>Recente updates</h2>
            </div>{session.role !== "Reader" && <ProjectUpdateDialog projectId={state.project.id} onCreated={load} />}
          </div>
          {state.project.recentUpdates.length === 0 ? (
            <div className="empty-inline">Nog geen projectupdates.</div>
          ) : (
            <ol className="timeline-list">
              {state.project.recentUpdates.map((update) => (
                <li key={update.id}>
                  <span />
                  <div>
                    <strong>{update.title}</strong>
                    <MarkdownContent
                      markdown={update.summaryMarkdown}
                      emptyMessage="Geen samenvatting."
                      className="page-content prose-compact"
                    />
                    <small>
                      {new Date(update.occurredAt).toLocaleString("nl-BE")}
                    </small>
                  </div>
                </li>
              ))}
            </ol>
          )}
        </section>
        <section className="surface-panel">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Roadmap</p>
              <h2>Mijlpalen</h2>
            </div>{session.role !== "Reader" && <ProjectMilestoneDialog projectId={state.project.id} onCreated={load} />}
          </div>
          {state.project.milestones.length === 0 ? (
            <div className="empty-inline">Nog geen mijlpalen.</div>
          ) : (
            <ul className="entity-list">
              {state.project.milestones.map((milestone) => (
                <li key={milestone.id}>
                  <span className="entity-icon">
                    <Milestone size={16} />
                  </span>
                  <div>
                    <strong>{milestone.name}</strong>
                    <small>{milestone.targetDate ?? "Geen doeldatum"}</small>
                  </div>
                  {session.role === "Reader" ? <StatusBadge value={milestone.state} /> : <MilestoneStateControl milestone={milestone} onChanged={load} />}
                </li>
              ))}
            </ul>
          )}
        </section>
        <section className="surface-panel">
          <div className="section-heading">
            <div>
              <p className="eyebrow">Kennis</p>
              <h2>Documentatie</h2>
            </div>{session.role !== "Reader" && <ProjectDocumentDialog projectId={state.project.id} linkedPageIds={state.project.documents.map((document) => document.pageId)} onLinked={load} />}
          </div>
          {state.project.documents.length === 0 ? (
            <div className="empty-inline">
              Nog geen gekoppelde documentatie.
            </div>
          ) : (
            <ul className="entity-list">
              {state.project.documents.map((document) => (
                <li key={document.id}>
                  <span className="entity-icon">
                    <FileText size={16} />
                  </span>
                  <Link
                    to={`/knowledge/${document.pageId}/${document.pageSlug}`}
                  >
                    <strong>{document.pageTitle}</strong>
                    <small>{document.role}</small>
                  </Link>
                  {session.role !== "Reader" && <ProjectDocumentUnlinkButton document={document} onUnlinked={load} />}
                </li>
              ))}
            </ul>
          )}
        </section>
        <section className="surface-panel">
          <div className="section-heading">
            <div><p className="eyebrow">Architectuur</p><h2>Beslissingen</h2></div>
            {session.role !== "Reader" && <ProjectDecisionDialog projectId={state.project.id} existingDecisions={state.project.decisions} onCreated={(decision) => { load(); void navigate(`/projects/${state.project.id}/decisions/${decision.id}`); }} />}
          </div>
          {state.project.decisions.length === 0 ? <div className="empty-inline">Nog geen architectuurbeslissingen.</div> : <ul className="entity-list">{state.project.decisions.map((decision) => <li key={decision.id}><span className="entity-icon"><ShieldAlert size={16} /></span><Link to={`/projects/${state.project.id}/decisions/${decision.id}`}><strong>ADR-{decision.decisionNumber}</strong><small>{decision.summary}</small></Link><StatusBadge value={decision.status} /></li>)}</ul>}
        </section>
      </div>
    </main>
  );
}
