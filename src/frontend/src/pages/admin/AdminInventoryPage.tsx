import { useState, type FormEvent } from "react";
import { apiPost } from "../../api/client";
import type { ImportCuratedInventoryResponse } from "../../api/infrastructureTypes";
import { InventoryReviewPanel } from "../../components/InventoryReviewPanel";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";

export default function AdminInventoryPage() {
  useDocumentTitle("Inventarisbeheer");
  const [file, setFile] = useState<File | null>(null);
  const [importing, setImporting] = useState(false);
  const [refreshVersion, setRefreshVersion] = useState(0);
  const [message, setMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function importPackage() {
    if (!file) return;
    setImporting(true);
    setMessage(null);
    setError(null);
    try {
      const parsed: unknown = JSON.parse(await readTextFile(file));
      if (typeof parsed !== "object" || parsed === null || !("inventory" in parsed) || !("services" in parsed)) throw new Error("Het bestand is geen geldig gecureerd inventarispakket.");
      const inventory = (parsed as { inventory?: unknown }).inventory;
      const hash = typeof inventory === "object" && inventory !== null && "sourceHash" in inventory && typeof (inventory as { sourceHash?: unknown }).sourceHash === "string" ? (inventory as { sourceHash: string }).sourceHash : "";
      const result = await apiPost<ImportCuratedInventoryResponse>("/api/v1/infrastructure/inventory/curated-package", parsed, hash ? { "Idempotency-Key": `curated-inventory-${hash}` } : undefined);
      setMessage(`Inventaris verwerkt: ${result.inventory.addedServices} nieuwe services, ${result.createdEditorialProfiles} profielen en ${result.confirmedServices} bevestigingen.`);
      setFile(null);
      setRefreshVersion((version) => version + 1);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "De gecureerde inventaris kon niet worden verwerkt.");
    } finally {
      setImporting(false);
    }
  }

  function submit(event: FormEvent<HTMLFormElement>) { event.preventDefault(); void importPackage(); }

  return <main id="main-content" tabIndex={-1} className="workspace-page admin-inventory-page">
    <PageHeader eyebrow="Beheer · Inventaris" title="Inventaris" description="Importeer een gecureerd, secret-vrij pakket en beoordeel gevonden wijzigingen." />
    {message && <p role="status" className="form-success">{message}</p>}{error && <p role="alert" className="form-error-summary">{error}</p>}
    <section className="status-card admin-section" aria-labelledby="inventory-import-title">
      <div className="section-heading"><div><p className="eyebrow">Gestructureerde infrastructuur</p><h2 id="inventory-import-title">Gecureerd inventarispakket</h2><p>Alleen secret-vrije JSON uit de gecontroleerde generator. Bestaande menselijke tekst en overrides blijven behouden.</p></div></div>
      <form className="inventory-import-form" onSubmit={submit}>
        <label htmlFor="inventory-package">JSON-pakket</label>
        <input id="inventory-package" type="file" accept="application/json,.json" disabled={importing} onChange={(event) => setFile(event.target.files?.[0] ?? null)} />
        <button className="button primary" type="submit" disabled={!file || importing}>{importing ? "Inventaris verwerken…" : "Pakket controleren en importeren"}</button>
      </form>
    </section>
    <InventoryReviewPanel key={refreshVersion} />
  </main>;
}

function readTextFile(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(typeof reader.result === "string" ? reader.result : "");
    reader.onerror = () => reject(reader.error ?? new Error("Het bestand kon niet worden gelezen."));
    reader.readAsText(file);
  });
}
