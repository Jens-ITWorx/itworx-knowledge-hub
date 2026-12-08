import {
  BookOpenText,
  GitCommitHorizontal,
  RefreshCw,
  Rocket,
  UserRound,
} from "lucide-react";
import { useState } from "react";
import { useActivity } from "../../api/domainQueries";
import { CachedDataNotice } from "../../components/CachedDataNotice";
import type {
  ActivityItem,
} from "../../api/activityTypes";
import { PageHeader, StatusBadge } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

type Filter = "all" | "deployment" | "documentation" | "inventory";

export default function ActivityPage() {
  useDocumentTitle("Activiteit");
  const [filter, setFilter] = useState<Filter>("all");
  const query = useActivity();
  const state = query.data ? { kind: "ready" as const, items: query.data.items } : { kind: query.isError ? "error" as const : "loading" as const };
  function load() { void query.refetch(); }

  const visibleItems = state.kind === "ready"
    ? state.items.filter((item) => filter === "all" || classify(item) === filter)
    : [];

  if (state.kind === "loading")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState label="Activiteit wordt geladen…" />
      </main>
    );
  if (state.kind === "error")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState
          title="Activiteit kon niet worden geladen."
          onRetry={load}
        />
      </main>
    );

  return (
    <main id="main-content" tabIndex={-1} className="workspace-page">
      <PageHeader
        eyebrow="Operationele wijzigingen"
        title="Activiteit"
        description="Werkelijk geregistreerde wijzigingen aan inventaris, deployments, projecten en documentatie."
      />
      <CachedDataNotice failed={query.isError} onRetry={load} />
      <section className="surface-panel activity-surface">
        <div
          className="activity-filter"
          role="group"
          aria-label="Activiteit filteren"
        >
          {(["all", "deployment", "documentation", "inventory"] as const).map(
            (value) => (
              <button
                key={value}
                className={filter === value ? "active" : ""}
                type="button"
                aria-pressed={filter === value}
                onClick={() => setFilter(value)}
              >
                {filterLabels[value]}
              </button>
            ),
          )}
        </div>
        {visibleItems.length === 0 ? (
          <div className="large-empty">
            <GitCommitHorizontal size={30} />
            <h2>Geen activiteit in deze weergave</h2>
            <p>
              Nieuwe operationele wijzigingen verschijnen hier
              automatisch.
            </p>
          </div>
        ) : (
          <ol className="activity-timeline">
            {visibleItems.map((item) => {
              const Icon = iconFor(item);
              return (
                <li key={item.id}>
                  <span className="activity-icon">
                    <Icon aria-hidden="true" size={16} />
                  </span>
                  <div>
                    <strong>{item.summary}</strong>
                    <p>
                      {item.targetType
                        ? `${item.targetType} · ${item.action}`
                        : item.action}
                    </p>
                    <small>
                      {new Date(item.occurredAt).toLocaleString("nl-BE")} ·{" "}
                      {item.source}
                    </small>
                  </div>
                  <StatusBadge value={item.actorKind} />
                </li>
              );
            })}
          </ol>
        )}
        <div className="context-callout">
          <GitCommitHorizontal size={18} />
          <div>
            <strong>Server-side auditbron</strong>
            <p>
              Deze tijdlijn leest append-only auditrecords en verzint geen
              voorbeeldgebeurtenissen.
            </p>
          </div>
        </div>
      </section>
    </main>
  );
}

const filterLabels: Record<Filter, string> = {
  all: "Alles",
  deployment: "Deployments",
  documentation: "Documentatie",
  inventory: "Inventaris",
};

function classify(item: ActivityItem): Exclude<Filter, "all"> {
  const value = `${item.action} ${item.targetType ?? ""}`.toLowerCase();
  if (/inventory|infrastructure|snapshot|service/.test(value))
    return "inventory";
  if (/deployment|release|backup|restore/.test(value)) return "deployment";
  return "documentation";
}

function iconFor(item: ActivityItem) {
  const category = classify(item);
  if (category === "inventory") return RefreshCw;
  if (category === "deployment") return Rocket;
  if (/page|document|runbook|decision/i.test(item.targetType ?? ""))
    return BookOpenText;
  return UserRound;
}
