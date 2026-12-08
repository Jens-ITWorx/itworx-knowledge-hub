import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { GitBranch } from "lucide-react";
import { useId, useState, type FormEvent } from "react";
import { Link } from "react-router";
import { ApiError } from "../../api/client";
import {
  addGitSource,
  configureGitSource,
  describeGitError,
  getGitIssues,
  getGitSources,
  gitSourcesQueryKey,
  resolveGitDocument,
  syncGitSource,
  type GitDocumentSource,
  type GitSyncSkippedFile,
  type GitSyncSkipReason
} from "../../api/gitSources";
import { StatusBadge } from "../../components/ProductPrimitives";

const statusLabels: Record<GitDocumentSource["lastStatus"], string> = {
  Never: "Nog niet gesynchroniseerd",
  Succeeded: "Gesynchroniseerd",
  Partial: "Gedeeltelijk",
  Failed: "Mislukt"
};
const statusTone: Record<GitDocumentSource["lastStatus"], string> = { Never: "proposed", Succeeded: "healthy", Partial: "degraded", Failed: "failed" };
const dateTime = (value: string) => new Date(value).toLocaleString("nl-BE", { day: "numeric", month: "short", hour: "2-digit", minute: "2-digit" });

function problemText(error: unknown, fallback: string) {
  if (error instanceof ApiError && error.status === 0) return "Geen verbinding met de server.";
  return error instanceof ApiError && error.problem.detail ? error.problem.detail : fallback;
}

/** Gitea repositories mirrored read-only into the knowledge base (M13, ADR-045). */
export function GitSourcesSection() {
  const client = useQueryClient();
  const sources = useQuery({ queryKey: gitSourcesQueryKey, queryFn: ({ signal }) => getGitSources(signal) });
  const [adding, setAdding] = useState(false);
  const [message, setMessage] = useState<{ tone: "success" | "error"; text: string } | null>(null);
  const refresh = () => client.invalidateQueries({ queryKey: gitSourcesQueryKey });

  return <section className="surface-panel admin-section" aria-labelledby="git-sources-title">
    <div className="section-heading">
      <div>
        <p className="eyebrow">Alleen lezen</p>
        <h2 id="git-sources-title"><GitBranch size={18} aria-hidden="true" /> Gitea-documenten</h2>
        <p>Markdown uit je repositories verschijnt als pagina's in de kennisbank. Het brondeel blijft in Gitea beheerd; eigen notities en labels voeg je hier toe.</p>
      </div>
      {sources.data?.configured && <button type="button" className="secondary-action" onClick={() => setAdding((open) => !open)}>{adding ? "Sluiten" : "Repository koppelen"}</button>}
    </div>
    <div role="status" aria-live="polite">{message && <p className={message.tone === "success" ? "form-success" : "form-error-summary"}>{message.text}</p>}</div>
    {sources.isPending && <p>Gitea-bronnen laden…</p>}
    {sources.isError && <p className="form-error-summary" role="alert">De Gitea-bronnen konden niet worden geladen.</p>}
    {sources.data && !sources.data.configured && <p className="context-callout" role="note">
      Gitea is nog niet geconfigureerd op de server. Stel <code>KNOWLEDGE_HUB_GITEA_URL</code> en een alleen-lezen token in (zie de Unraid-handleiding).
    </p>}
    {adding && <AddSourceForm onDone={(text) => { setAdding(false); setMessage({ tone: "success", text }); void refresh(); }} onError={(text) => setMessage({ tone: "error", text })} />}
    {sources.data?.configured && sources.data.items.length === 0 && !adding && <p>Nog geen repositories gekoppeld.</p>}
    {sources.data && sources.data.items.length > 0 && <ul className="git-source-list">
      {sources.data.items.map((source) => <GitSourceRow key={source.id} source={source} intervalHours={sources.data.intervalHours}
        onMessage={(tone, text) => setMessage({ tone, text })} onChanged={() => void refresh()} />)}
    </ul>}
  </section>;
}

function AddSourceForm({ onDone, onError }: { onDone: (text: string) => void; onError: (text: string) => void }) {
  const repositoryId = useId();
  const branchId = useId();
  const pathsId = useId();
  const add = useMutation({
    mutationFn: (input: { repository: string; branch: string | null; paths: string[] | null }) => addGitSource(input.repository, input.branch, input.paths),
    onSuccess: (source) => onDone(`${source.repository} gekoppeld. Kies ‘Nu synchroniseren’ om de documenten op te halen.`),
    onError: (error) => onError(problemText(error, "De repository kon niet worden gekoppeld."))
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const text = (name: string) => (typeof form.get(name) === "string" ? (form.get(name) as string).trim() : "");
    const paths = text("paths").split("\n").map((line) => line.trim()).filter(Boolean);
    add.mutate({ repository: text("repository"), branch: text("branch") || null, paths: paths.length > 0 ? paths : null });
  }

  return <form className="admin-form" onSubmit={submit}>
    <div className="field"><label htmlFor={repositoryId}>Repository (eigenaar/naam)</label><input id={repositoryId} name="repository" required placeholder="Jens/itworx-knowledge-hub" autoCapitalize="none" spellCheck={false} /></div>
    <div className="field"><label htmlFor={branchId}>Branch</label><input id={branchId} name="branch" placeholder="standaardbranch" autoCapitalize="none" spellCheck={false} /><small>Leeg laten volgt de standaardbranch.</small></div>
    <div className="field"><label htmlFor={pathsId}>Paden (één patroon per regel)</label><textarea id={pathsId} name="paths" rows={3} placeholder={"README.md\ndocs/**/*.md"} spellCheck={false} /><small>Leeg laten neemt README.md en alle Markdown onder docs/.</small></div>
    <button type="submit" className="primary-action" disabled={add.isPending}>{add.isPending ? "Controleren…" : "Repository koppelen"}</button>
  </form>;
}

function GitSourceRow({ source, intervalHours, onMessage, onChanged }: {
  source: GitDocumentSource;
  intervalHours: number;
  onMessage: (tone: "success" | "error", text: string) => void;
  onChanged: () => void;
}) {
  const [showIssues, setShowIssues] = useState(false);
  const sync = useMutation({
    mutationFn: () => syncGitSource(source.id),
    onSuccess: (result) => onMessage("success", result.alreadyQueued ? "Er staat al een synchronisatie in de wachtrij." : `Synchronisatie van ${source.repository} gestart. Volg de voortgang onder Taken.`),
    onError: (error) => onMessage("error", problemText(error, "De synchronisatie kon niet worden gestart."))
  });
  const toggle = useMutation({
    mutationFn: () => configureGitSource(source, !source.enabled),
    onSuccess: () => { onMessage("success", `${source.repository} ${source.enabled ? "uitgeschakeld" : "ingeschakeld"}.`); onChanged(); },
    onError: (error) => onMessage("error", problemText(error, "De bron kon niet worden gewijzigd."))
  });
  const counts = source.lastCounts;

  return <li className="git-source">
    <div className="git-source-head">
      <strong>{source.repository}</strong>
      <StatusBadge value={source.enabled ? statusTone[source.lastStatus] : "paused"} label={source.enabled ? statusLabels[source.lastStatus] : "Uitgeschakeld"} />
    </div>
    <p className="git-source-meta">
      <span>Branch: {source.lastBranch ?? source.branch ?? "standaard"}</span>
      <span>Paden: {source.includePaths.join(", ")}</span>
      {source.lastSyncedAt && <span>Laatst: {dateTime(source.lastSyncedAt)}{source.lastCommitSha ? ` · ${source.lastCommitSha.slice(0, 7)}` : ""}</span>}
      {intervalHours > 0 && <span>Automatisch elke {intervalHours} uur</span>}
    </p>
    {source.lastStatus === "Failed" && <p className="form-error-summary">Laatste poging mislukt: {describeGitError(source.lastErrorCode)}.</p>}
    {counts && <p className="field-hint">{counts.created} nieuw · {counts.updated} bijgewerkt · {counts.unchanged} ongewijzigd · {counts.removed} verwijderd · {counts.skipped} overgeslagen</p>}
    {counts && counts.skipped > 0 && <SkippedFiles files={source.lastSkippedFiles ?? []} total={counts.skipped} />}
    <div className="git-source-actions">
      <button type="button" className="secondary-action" disabled={!source.enabled || sync.isPending} onClick={() => sync.mutate()}>Nu synchroniseren</button>
      <button type="button" className="secondary-action" disabled={toggle.isPending} onClick={() => toggle.mutate()}>{source.enabled ? "Uitschakelen" : "Inschakelen"}</button>
      {source.rootPageId && <Link to={`/knowledge/${source.rootPageId}`}>Pagina's bekijken</Link>}
      {source.openIssues > 0 && <button type="button" className="link-button" aria-expanded={showIssues} onClick={() => setShowIssues((open) => !open)}>{source.openIssues} {source.openIssues === 1 ? "conflict" : "conflicten"}</button>}
    </div>
    {showIssues && <IssueList source={source} onMessage={onMessage} onChanged={onChanged} />}
  </li>;
}

const skipReasons: Record<GitSyncSkipReason, string> = {
  too_large: "te groot",
  file_limit: "boven het maximum aantal bestanden per synchronisatie",
  not_found: "niet gevonden in Gitea",
  invalid_response: "niet leesbaar (bijvoorbeeld geen geldige UTF-8-tekst)",
  ambiguous_markers: "bevat een losse beheerregel (managed-source of user-notes) buiten een codeblok"
};

function SkippedFiles({ files, total }: { files: GitSyncSkippedFile[]; total: number }) {
  if (files.length === 0) {
    return <p className="field-hint">Synchroniseer opnieuw om te zien welke bestanden werden overgeslagen.</p>;
  }

  return <details className="git-source-skipped">
    <summary>Overgeslagen bestanden bekijken</summary>
    <ul>
      {files.map((file) => <li key={file.path}><code>{file.path}</code>: {skipReasons[file.reason] ?? file.reason}</li>)}
    </ul>
    {total > files.length && <p className="field-hint">En nog {total - files.length} andere.</p>}
  </details>;
}

function IssueList({ source, onMessage, onChanged }: { source: GitDocumentSource; onMessage: (tone: "success" | "error", text: string) => void; onChanged: () => void }) {
  const issues = useQuery({ queryKey: [...gitSourcesQueryKey, source.id, "issues"], queryFn: ({ signal }) => getGitIssues(source.id, signal) });
  const resolve = useMutation({
    mutationFn: (input: { pageId: string; resolution: "take-source" | "detach" }) => resolveGitDocument(source.id, input.pageId, input.resolution),
    onSuccess: (_, input) => {
      onMessage("success", input.resolution === "take-source"
        ? "De Gitea-versie wordt bij de volgende synchronisatie overgenomen."
        : "De pagina is losgekoppeld en blijft als gewone pagina bestaan.");
      void issues.refetch();
      onChanged();
    },
    onError: (error) => onMessage("error", problemText(error, "Het conflict kon niet worden opgelost."))
  });

  if (issues.isPending) return <p>Conflicten laden…</p>;
  if (issues.isError) return <p className="form-error-summary" role="alert">De conflicten konden niet worden geladen.</p>;
  return <div className="git-issues">
    <p className="field-hint">Het brondeel van deze pagina's werd in de kennisbank gewijzigd. De synchronisatie overschrijft ze niet tot je kiest.</p>
    <ul>{issues.data.map((issue) => <li key={issue.pageId}>
      <span><Link to={`/knowledge/${issue.pageId}`}>{issue.title}</Link> <code>{issue.path}</code>{issue.state === "AcceptSource" && " · wordt overgenomen"}</span>
      {issue.state === "Conflict" && <span className="git-issue-actions">
        <button type="button" className="link-button" disabled={resolve.isPending} onClick={() => resolve.mutate({ pageId: issue.pageId, resolution: "take-source" })}>Gitea-versie overnemen</button>
        <button type="button" className="link-button" disabled={resolve.isPending} onClick={() => resolve.mutate({ pageId: issue.pageId, resolution: "detach" })}>Loskoppelen</button>
      </span>}
    </li>)}</ul>
  </div>;
}
