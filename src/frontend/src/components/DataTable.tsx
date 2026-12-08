import { BookmarkPlus, Download, Rows3, Search, SlidersHorizontal, Trash2 } from "lucide-react";
import { useDeferredValue, useEffect, useState } from "react";
import {
  flexRender,
  getCoreRowModel,
  getFilteredRowModel,
  getSortedRowModel,
  useReactTable,
  type ColumnDef,
  type SortingState,
  type VisibilityState,
} from "@tanstack/react-table";

type DataTableProps<TData> = {
  data: TData[];
  columns: ColumnDef<TData>[];
  label: string;
  storageKey: string;
  exportFilename: string;
  emptyMessage: string;
};

type TableDensity = "comfortable" | "compact";
type SavedView = { name: string; query: string; sorting: SortingState; columnVisibility: VisibilityState; density: TableDensity };

function readJson<T>(key: string, fallback: T): T {
  try { return JSON.parse(window.localStorage.getItem(key) ?? "null") as T ?? fallback; } catch { return fallback; }
}

export function DataTable<TData>({
  data,
  columns,
  label,
  storageKey,
  exportFilename,
  emptyMessage,
}: DataTableProps<TData>) {
  const [query, setQuery] = useState("");
  const deferredQuery = useDeferredValue(query);
  const [sorting, setSorting] = useState<SortingState>([]);
  const [density, setDensity] = useState<TableDensity>(() => readJson(`itworx.table.v1.${storageKey}.density`, "comfortable"));
  const [viewName, setViewName] = useState("");
  const [savedViews, setSavedViews] = useState<SavedView[]>(() => readJson(`itworx.table.v1.${storageKey}.views`, []));
  const [columnVisibility, setColumnVisibility] = useState<VisibilityState>(
    () => {
      try {
        return JSON.parse(
          window.localStorage.getItem(
            `itworx.table.v1.${storageKey}.columns`,
          ) ?? "{}",
        ) as VisibilityState;
      } catch {
        return {};
      }
    },
  );
  // TanStack Table intentionally returns an imperative table instance; React Compiler
  // skips this component, while the explicit state inputs below keep rendering correct.
  // eslint-disable-next-line react-hooks/incompatible-library
  const table = useReactTable({
    data,
    columns,
    state: { sorting, globalFilter: deferredQuery, columnVisibility },
    onSortingChange: setSorting,
    onColumnVisibilityChange: setColumnVisibility,
    getCoreRowModel: getCoreRowModel(),
    getFilteredRowModel: getFilteredRowModel(),
    getSortedRowModel: getSortedRowModel(),
  });

  useEffect(() => {
    window.localStorage.setItem(
      `itworx.table.v1.${storageKey}.columns`,
      JSON.stringify(columnVisibility),
    );
  }, [columnVisibility, storageKey]);

  useEffect(() => {
    window.localStorage.setItem(`itworx.table.v1.${storageKey}.density`, JSON.stringify(density));
    window.localStorage.setItem(`itworx.table.v1.${storageKey}.views`, JSON.stringify(savedViews));
  }, [density, savedViews, storageKey]);

  function saveView() {
    const name = viewName.trim();
    if (!name) return;
    const view = { name, query, sorting, columnVisibility, density };
    setSavedViews((current) => [...current.filter((item) => item.name !== name), view]);
    setViewName("");
  }

  function applyView(view: SavedView) {
    setQuery(view.query); setSorting(view.sorting); setColumnVisibility(view.columnVisibility); setDensity(view.density);
  }

  function exportCsv() {
    const visibleColumns = table.getVisibleLeafColumns();
    const rows = table.getRowModel().rows;
    const csv = [
      visibleColumns
        .map((column) =>
          csvValue(columnLabel(column.columnDef.header, column.id)),
        )
        .join(","),
      ...rows.map((row) =>
        visibleColumns
          .map((column) => csvValue(row.getValue(column.id)))
          .join(","),
      ),
    ].join("\r\n");
    const url = URL.createObjectURL(
      new Blob([csv], { type: "text/csv;charset=utf-8" }),
    );
    const anchor = document.createElement("a");
    anchor.href = url;
    anchor.download = exportFilename;
    anchor.click();
    URL.revokeObjectURL(url);
  }

  return (
    <section className={`data-surface table-density-${density}`} aria-label={label}>
      <div className="table-toolbar">
        <label className="filter-input table-search">
          <Search aria-hidden="true" size={15} />
          <span className="sr-only">{label} doorzoeken</span>
          <input
            value={query}
            onChange={(event) => setQuery(event.target.value)}
            placeholder="Doorzoek de matrix…"
          />
        </label>
        <span>
          {table.getRowModel().rows.length} van {data.length} rijen
        </span>
        <details className="column-picker">
          <summary className="button secondary">
            <SlidersHorizontal aria-hidden="true" size={15} />
            Kolommen
          </summary>
          <div>
            {table
              .getAllLeafColumns()
              .filter((column) => column.getCanHide())
              .map((column) => (
                <label key={column.id}>
                  <input
                    type="checkbox"
                    checked={column.getIsVisible()}
                    onChange={column.getToggleVisibilityHandler()}
                  />
                  {columnLabel(column.columnDef.header, column.id)}
                </label>
              ))}
          </div>
        </details>
        <details className="saved-view-picker">
          <summary className="button secondary"><BookmarkPlus aria-hidden="true" size={15} />Weergaven</summary>
          <div><label>Naam weergave<input value={viewName} onChange={(event) => setViewName(event.target.value)} /></label><button className="button primary" type="button" disabled={!viewName.trim()} onClick={saveView}>Huidige weergave opslaan</button>{savedViews.length === 0 && <span>Nog geen opgeslagen weergaven.</span>}{savedViews.map((view) => <div className="saved-view-row" key={view.name}><button type="button" onClick={() => applyView(view)}>{view.name}</button><button className="icon-button" type="button" aria-label={`${view.name} verwijderen`} onClick={() => setSavedViews((current) => current.filter((item) => item.name !== view.name))}><Trash2 aria-hidden="true" size={14} /></button></div>)}</div>
        </details>
        <button className="button secondary" type="button" aria-label={`Tabeldichtheid: ${density === "compact" ? "compact" : "comfortabel"}`} onClick={() => setDensity((value) => value === "compact" ? "comfortable" : "compact")}><Rows3 aria-hidden="true" size={15} />{density === "compact" ? "Compact" : "Comfortabel"}</button>
        <button className="button secondary" type="button" onClick={exportCsv}>
          <Download aria-hidden="true" size={15} />
          CSV exporteren
        </button>
      </div>
      {/* tabIndex={0}: a horizontally scrollable container with no other focusable
          content is otherwise unreachable by keyboard — a real axe
          "scrollable-region-focusable" (WCAG 2.1.1/2.1.3) violation found on a narrow
          viewport during the V2-M4 audit, not by inspection. No extra role/aria-label
          here: the enclosing <section aria-label={label}> above already names this
          area, and adding a second identically-named "region" would just create a
          confusing duplicate landmark for screen reader users. */}
      <div className="table-scroll" tabIndex={0}>
        <table className="data-table">
          <thead>
            {table.getHeaderGroups().map((group) => (
              <tr key={group.id}>
                {group.headers.map((header) => (
                  <th
                    key={header.id}
                    aria-sort={
                      header.column.getIsSorted() === "asc"
                        ? "ascending"
                        : header.column.getIsSorted() === "desc"
                          ? "descending"
                          : "none"
                    }
                  >
                    {header.isPlaceholder ? null : header.column.getCanSort() ? (
                      <button
                        type="button"
                        onClick={header.column.getToggleSortingHandler()}
                      >
                        {flexRender(
                          header.column.columnDef.header,
                          header.getContext(),
                        )}
                        <span aria-hidden="true">
                          {header.column.getIsSorted() === "asc"
                            ? " ↑"
                            : header.column.getIsSorted() === "desc"
                              ? " ↓"
                              : ""}
                        </span>
                      </button>
                    ) : (
                      flexRender(
                        header.column.columnDef.header,
                        header.getContext(),
                      )
                    )}
                  </th>
                ))}
              </tr>
            ))}
          </thead>
          <tbody>
            {table.getRowModel().rows.map((row) => (
              <tr key={row.id}>
                {row.getVisibleCells().map((cell) => (
                  <td key={cell.id}>
                    {flexRender(cell.column.columnDef.cell, cell.getContext())}
                  </td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
      {table.getRowModel().rows.length === 0 && (
        <div className="empty-inline">{emptyMessage}</div>
      )}
    </section>
  );
}

function csvValue(value: unknown): string {
  const raw =
    value === null || value === undefined
      ? ""
      : typeof value === "string" ||
          typeof value === "number" ||
          typeof value === "boolean"
        ? `${value}`
        : (JSON.stringify(value) ?? "");
  return `"${raw.replaceAll('"', '""')}"`;
}

function columnLabel(header: unknown, fallback: string) {
  return typeof header === "string" || typeof header === "number"
    ? `${header}`
    : fallback;
}
