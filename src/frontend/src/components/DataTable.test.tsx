import type { ColumnDef } from "@tanstack/react-table";
import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it } from "vitest";
import { DataTable } from "./DataTable";

type Row = { name: string; size: number; kind: string };
const columns: ColumnDef<Row>[] = [
  { accessorKey: "name", header: "Naam" },
  { accessorKey: "size", header: "Omvang" },
  { accessorKey: "kind", header: "Klasse" },
];
const data = [
  { name: "PostgreSQL", size: 20, kind: "database" },
  { name: "Attachments", size: 10, kind: "files" },
];

describe("DataTable", () => {
  afterEach(() => window.localStorage.clear());

  it("filters, sorts and persists column visibility", async () => {
    const user = userEvent.setup();
    render(
      <DataTable
        data={data}
        columns={columns}
        label="Testmatrix"
        storageKey="test"
        exportFilename="test.csv"
        emptyMessage="Geen rijen"
      />,
    );

    await user.type(
      screen.getByLabelText("Testmatrix doorzoeken"),
      "PostgreSQL",
    );
    expect(screen.getByText("PostgreSQL")).toBeInTheDocument();
    expect(screen.queryByText("Attachments")).not.toBeInTheDocument();

    await user.clear(screen.getByLabelText("Testmatrix doorzoeken"));
    expect(await screen.findByText("Attachments")).toBeInTheDocument();
    await user.click(screen.getByRole("button", { name: "Omvang" }));
    expect(screen.getByRole("columnheader", { name: "Omvang" })).toHaveAttribute("aria-sort", "descending");
    expect(screen.getAllByRole("row")[1]).toHaveTextContent("PostgreSQL");

    await user.click(screen.getByText("Kolommen"));
    await user.click(screen.getByLabelText("Klasse"));
    expect(
      screen.queryByRole("columnheader", { name: "Klasse" }),
    ).not.toBeInTheDocument();
    expect(
      window.localStorage.getItem("itworx.table.v1.test.columns"),
    ).toContain('"kind":false');
  });

  it("saves, restores and removes named views with table density", async () => {
    const user = userEvent.setup();
    render(<DataTable data={data} columns={columns} label="Testmatrix" storageKey="test" exportFilename="test.csv" emptyMessage="Geen rijen" />);

    await user.type(screen.getByLabelText("Testmatrix doorzoeken"), "PostgreSQL");
    await user.click(screen.getByRole("button", { name: "Tabeldichtheid: comfortabel" }));
    await user.click(screen.getByText("Weergaven"));
    await user.type(screen.getByLabelText("Naam weergave"), "Database compact");
    await user.click(screen.getByRole("button", { name: "Huidige weergave opslaan" }));
    await user.clear(screen.getByLabelText("Testmatrix doorzoeken"));
    await user.click(screen.getByRole("button", { name: "Tabeldichtheid: compact" }));
    await user.click(screen.getByRole("button", { name: "Database compact" }));

    expect(screen.getByLabelText("Testmatrix doorzoeken")).toHaveValue("PostgreSQL");
    expect(screen.getByRole("button", { name: "Tabeldichtheid: compact" })).toBeInTheDocument();
    expect(window.localStorage.getItem("itworx.table.v1.test.views")).toContain("Database compact");
    await user.click(screen.getByRole("button", { name: "Database compact verwijderen" }));
    expect(screen.queryByRole("button", { name: "Database compact" })).not.toBeInTheDocument();
  });

  // V2-M6: "matrices remain usable (sortable/filterable, no horizontal page scroll)
  // at realistic service/project counts" — the existing tests above only ever used a
  // 2-row/3-column fixture. This proves the same real behaviors (filter, sort, column
  // visibility) still hold correctly at a scale closer to a real infrastructure
  // matrix, not just that the component doesn't crash with more rows.
  describe("at a realistic matrix scale (many rows and columns)", () => {
    type MatrixRow = { name: string; host: string; port: number; status: string; owner: string; region: string };
    const matrixColumns: ColumnDef<MatrixRow>[] = [
      { accessorKey: "name", header: "Service" },
      { accessorKey: "host", header: "Host" },
      { accessorKey: "port", header: "Poort" },
      { accessorKey: "status", header: "Status" },
      { accessorKey: "owner", header: "Eigenaar" },
      { accessorKey: "region", header: "Regio" },
    ];
    const rowCount = 240;
    const matrixData: MatrixRow[] = Array.from({ length: rowCount }, (_, index) => ({
      name: `service-${index.toString().padStart(3, "0")}`,
      host: `host-${index % 12}`,
      port: 30000 + index,
      status: index % 7 === 0 ? "Degraded" : "Healthy",
      owner: `team-${index % 5}`,
      region: index % 3 === 0 ? "eu-west" : "eu-central",
    }));

    function renderMatrix() {
      return render(
        <DataTable
          data={matrixData}
          columns={matrixColumns}
          label="Servicematrix"
          storageKey="matrix-scale"
          exportFilename="matrix.csv"
          emptyMessage="Geen services"
        />,
      );
    }

    it("reports the true total row count and every row is reachable, not truncated or paginated away", () => {
      renderMatrix();
      expect(screen.getByText(`${rowCount} van ${rowCount} rijen`)).toBeInTheDocument();
      expect(screen.getAllByRole("row")).toHaveLength(rowCount + 1); // +1 header row
    });

    it("filters correctly to the real matching subset at scale", async () => {
      const user = userEvent.setup();
      renderMatrix();

      await user.type(screen.getByLabelText("Servicematrix doorzoeken"), "Degraded");
      const expectedMatches = matrixData.filter((row) => row.status === "Degraded").length;
      expect(screen.getByText(`${expectedMatches} van ${rowCount} rijen`)).toBeInTheDocument();
      expect(screen.queryByText("service-001")).not.toBeInTheDocument(); // Healthy, filtered out
      expect(screen.getByText("service-000")).toBeInTheDocument(); // index 0 is Degraded
    });

    it("sorts a numeric column correctly across the full row set, not just the first page", async () => {
      const user = userEvent.setup();
      renderMatrix();

      // Matches the pre-existing "Omvang" sort test above: the first click sorts
      // descending, not ascending.
      await user.click(screen.getByRole("button", { name: "Poort" }));
      expect(screen.getByRole("columnheader", { name: "Poort" })).toHaveAttribute("aria-sort", "descending");
      const rows = screen.getAllByRole("row");
      // Row 1 is the header; the highest port (service with the last index) sorts first.
      expect(rows[1]).toHaveTextContent(`service-${(rowCount - 1).toString().padStart(3, "0")}`);
      expect(rows[rows.length - 1]).toHaveTextContent("service-000");
    });

    it("hides a column across all rows when toggled off, without breaking the remaining columns", async () => {
      const user = userEvent.setup();
      renderMatrix();

      await user.click(screen.getByText("Kolommen"));
      await user.click(screen.getByLabelText("Regio"));

      expect(screen.queryByRole("columnheader", { name: "Regio" })).not.toBeInTheDocument();
      expect(screen.getByRole("columnheader", { name: "Service" })).toBeInTheDocument();
      expect(screen.getByRole("columnheader", { name: "Eigenaar" })).toBeInTheDocument();
      expect(screen.getByText(`${rowCount} van ${rowCount} rijen`)).toBeInTheDocument();
    });
  });
});
