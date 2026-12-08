import { AlertTriangle, Database, HardDrive, Layers3, Search } from "lucide-react";
import type { ColumnDef } from "@tanstack/react-table";
import { useEffect, useMemo, useState } from "react";
import { Link, useSearchParams } from "react-router";
import { apiGet } from "../../api/client";
import type {
  InfrastructureStorageListResponse,
  InfrastructureStorageRow,
} from "../../api/infrastructureTypes";
import { DataTable } from "../../components/DataTable";
import { MetricCard, PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { ErrorState, LoadingState } from "./RouteStates";

const PAGE_SIZE = 100;

const formatBytes = (value: number | null) =>
  value === null
    ? "Onbekend"
    : new Intl.NumberFormat("nl-BE", {
        style: "unit",
        unit: "megabyte",
        maximumFractionDigits: 1,
      }).format(value / 1024 ** 2);

const storageColumns: ColumnDef<InfrastructureStorageRow>[] = [
  {
    accessorKey: "name",
    header: "Volume",
    cell: ({ row }) => <strong>{row.original.name}</strong>,
  },
  {
    accessorKey: "serviceName",
    header: "Service",
    cell: ({ row }) => (
      <Link to={`/infrastructure/services/${row.original.serviceId}`}>
        {row.original.serviceName}
      </Link>
    ),
  },
  {
    accessorKey: "mountPath",
    header: "Mountpad",
    cell: ({ row }) => <code>{row.original.mountPath || "—"}</code>,
  },
  {
    accessorKey: "storageClass",
    header: "Klasse",
    cell: ({ row }) => row.original.storageClass || "—",
  },
  {
    accessorKey: "readOnly",
    header: "Toegang",
    cell: ({ row }) =>
      row.original.readOnly ? "Alleen-lezen" : "Lezen/schrijven",
  },
  {
    accessorKey: "sizeBytes",
    header: "Omvang",
    cell: ({ row }) => formatBytes(row.original.sizeBytes),
  },
  {
    id: "confidence",
    accessorFn: (row) => row.provenance.confidence,
    header: "Bronzekerheid",
    cell: ({ row }) => (
      <span className="source-chip automated">
        {row.original.provenance.confidence}
      </span>
    ),
  },
];

export default function StoragePage() {
  useDocumentTitle("Opslag en capaciteit");
  const [params, setParams] = useSearchParams();
  const search = params.get("q") ?? "";
  const [state, setState] = useState<
    | { kind: "loading" }
    | { kind: "error" }
    | { kind: "ready"; rows: InfrastructureStorageRow[]; nextCursor: string | null }
  >({ kind: "loading" });
  const [loadingMore, setLoadingMore] = useState(false);
  const [loadMoreError, setLoadMoreError] = useState(false);

  function buildUrl(cursor?: string) {
    const query = new URLSearchParams({ limit: String(PAGE_SIZE) });
    if (search) query.set("search", search);
    if (cursor) query.set("cursor", cursor);
    return `/api/v1/infrastructure/storage?${query.toString()}`;
  }

  function load() {
    setLoadMoreError(false);
    setState({ kind: "loading" });
    apiGet<InfrastructureStorageListResponse>(buildUrl())
      .then((response) =>
        setState({ kind: "ready", rows: response.items, nextCursor: response.nextCursor }),
      )
      .catch(() => setState({ kind: "error" }));
  }

  useEffect(() => {
    let cancelled = false;
    // Debounced: the search box drives a real server-side query, so it must not fire
    // one request per keystroke.
    const timeout = window.setTimeout(() => {
      setLoadMoreError(false);
      setState({ kind: "loading" });
      apiGet<InfrastructureStorageListResponse>(buildUrl())
        .then((response) => {
          if (!cancelled) {
            setState({ kind: "ready", rows: response.items, nextCursor: response.nextCursor });
          }
        })
        .catch(() => {
          if (!cancelled) setState({ kind: "error" });
        });
    }, 300);
    return () => {
      cancelled = true;
      window.clearTimeout(timeout);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- re-runs only when the server-side search term changes
  }, [search]);

  async function loadMore() {
    if (state.kind !== "ready" || !state.nextCursor || loadingMore) return;
    setLoadingMore(true);
    setLoadMoreError(false);
    try {
      const response = await apiGet<InfrastructureStorageListResponse>(buildUrl(state.nextCursor));
      setState((current) =>
        current.kind === "ready"
          ? { kind: "ready", rows: [...current.rows, ...response.items], nextCursor: response.nextCursor }
          : current,
      );
    } catch {
      setLoadMoreError(true);
    } finally {
      setLoadingMore(false);
    }
  }

  const rows = useMemo(() => (state.kind === "ready" ? state.rows : []), [state]);
  const totals = useMemo(
    () => rows.reduce((sum, row) => sum + (row.sizeBytes ?? 0), 0),
    [rows],
  );

  if (state.kind === "loading")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <LoadingState label="Opslagmatrix wordt opgebouwd…" />
      </main>
    );
  if (state.kind === "error")
    return (
      <main id="main-content" tabIndex={-1} className="workspace-page">
        <ErrorState
          title="Opslagfacts konden niet worden geladen."
          onRetry={load}
        />
      </main>
    );
  return (
    <main id="main-content" tabIndex={-1} className="workspace-page matrix-page">
      <PageHeader
        eyebrow="Infrastructuur / Opslag"
        title="Opslag en capaciteit"
        description="Alle bekende servicemounts in een brede operationele matrix."
      />
      <label className="filter-input">
        <Search aria-hidden="true" size={16} />
        <span className="sr-only">Opslag doorzoeken</span>
        <input
          value={search}
          onChange={(event) => {
            const next = new URLSearchParams(params);
            if (event.target.value) next.set("q", event.target.value);
            else next.delete("q");
            void setParams(next, { replace: true });
          }}
          placeholder="Zoek op service, volume of mountpad… (doorzoekt de volledige opslaglijst op de server)"
        />
      </label>
      <section className="metric-grid">
        <MetricCard
          label="Volumes"
          value={rows.length}
          detail={
            state.nextCursor
              ? "Geladen (meer beschikbaar — 'Meer laden')"
              : "Gekoppelde opslagobjecten"
          }
          icon={HardDrive}
        />
        <MetricCard
          label="Gemeten omvang"
          value={formatBytes(totals)}
          detail={state.nextCursor ? "Alleen geladen rijen" : "Alleen bekende waarden"}
          icon={Layers3}
        />
        <MetricCard
          label="Datapaden"
          value={rows.filter((row) => row.mountPath).length}
          detail="Mounts met doelpad"
          icon={Database}
        />
        <MetricCard
          label="Onzeker"
          value={rows.filter((row) => row.sizeBytes === null).length}
          detail="Capaciteit niet vastgesteld"
          icon={AlertTriangle}
          tone="warning"
        />
      </section>
      <DataTable
        data={rows}
        columns={storageColumns}
        label="Volumematrix"
        storageKey="infrastructure-storage"
        exportFilename="itworx-storage.csv"
        emptyMessage={
          search
            ? "Geen volumes gevonden voor deze zoekopdracht."
            : "Nog geen getypeerde volumefacts. Bestaande wikipagina’s blijven behouden."
        }
      />
      {state.nextCursor && (
        <div className="catalog-load-more">
          {loadMoreError && (
            <p role="alert" className="load-more-error">
              Meer opslagobjecten konden niet worden geladen. De reeds geladen rijen blijven zichtbaar.
            </p>
          )}
          <button
            type="button"
            className="secondary-action"
            disabled={loadingMore}
            onClick={() => void loadMore()}
          >
            {loadingMore ? "Meer laden…" : loadMoreError ? "Opnieuw proberen" : "Meer laden"}
          </button>
        </div>
      )}
    </main>
  );
}
