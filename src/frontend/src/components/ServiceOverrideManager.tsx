import * as Dialog from "@radix-ui/react-dialog";
import { RotateCcw, SlidersHorizontal, X } from "lucide-react";
import { useEffect, useState, type FormEvent } from "react";
import { apiDelete, apiGet, apiPost } from "../api/client";
import type { ManualOverride, ManualOverrideFieldCatalogEntry } from "../api/infrastructureTypes";
import { factConfidenceLabels, infrastructureHealthLabels } from "./statusLabels";
import { overrideDisplayValue } from "./infrastructureFormat";

/** Labels for known enum-typed override fields' allowed values — the catalog itself
 * only carries the raw allowed value tokens (server-authoritative); this is purely
 * cosmetic Dutch presentation on top of it. */
const enumValueLabelsByField: Record<string, Record<string, string>> = {
  health: infrastructureHealthLabels,
  confidence: factConfidenceLabels,
};

export function ServiceOverrideManager({
  serviceId,
  overrides,
  onChanged,
}: {
  serviceId: string;
  overrides: ManualOverride[];
  onChanged: () => void;
}) {
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Fetched, not hardcoded (docs/adr/ADR-025-v2-r1-data-integrity-remediation.md,
  // audit finding H3 — "Houd de catalogus centraal"): this is the same catalog the
  // server itself validates against, so the UI can never offer a field or value shape
  // the backend would then reject.
  const [catalog, setCatalog] = useState<ManualOverrideFieldCatalogEntry[]>([]);
  const [selectedField, setSelectedField] = useState<string>("");

  useEffect(() => {
    let cancelled = false;
    apiGet<{ targetKind: string; fields: ManualOverrideFieldCatalogEntry[] }>(
      "/api/v1/infrastructure/overrides/catalog?targetKind=Service"
    )
      .then((response) => {
        if (cancelled) return;
        setCatalog(response.fields);
        setSelectedField((current) => current || response.fields[0]?.fieldName || "");
      })
      .catch(() => undefined);
    return () => { cancelled = true; };
  }, []);

  const fieldLabel = (fieldName: string) => catalog.find((field) => field.fieldName === fieldName)?.displayLabel ?? fieldName;
  const selectedDefinition = catalog.find((field) => field.fieldName === selectedField);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError(null);
    const form = new FormData(event.currentTarget);
    const value = (name: string) => {
      const entry = form.get(name);
      return typeof entry === "string" ? entry.trim() : "";
    };
    try {
      await apiPost(`/api/v1/infrastructure/services/${serviceId}/overrides`, {
        fieldName: value("fieldName"),
        value: value("value"),
        reason: value("reason") || null,
      });
      setOpen(false);
      onChanged();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Override opslaan is mislukt.");
    } finally {
      setSaving(false);
    }
  }

  async function remove(overrideId: string) {
    setSaving(true);
    setError(null);
    try {
      await apiDelete(`/api/v1/infrastructure/overrides/${overrideId}`);
      onChanged();
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Override verwijderen is mislukt.");
    } finally {
      setSaving(false);
    }
  }

  return (
    <section className="surface-panel override-manager">
      <div className="section-heading">
        <div>
          <p className="eyebrow">Handmatige correcties</p>
          <h2>Overrides</h2>
        </div>
        <Dialog.Root open={open} onOpenChange={setOpen}>
          <Dialog.Trigger asChild>
            <button className="button secondary" type="button" disabled={catalog.length === 0}>
              <SlidersHorizontal aria-hidden="true" size={15} /> Override toevoegen
            </button>
          </Dialog.Trigger>
          <Dialog.Portal>
            <Dialog.Overlay className="dialog-overlay" />
            <Dialog.Content className="editorial-dialog">
              <div className="dialog-heading">
                <div>
                  <p className="eyebrow">Bronfact corrigeren</p>
                  <Dialog.Title>Handmatige override</Dialog.Title>
                  <Dialog.Description>
                    De originele inventariswaarde blijft herleidbaar en een volgende synchronisatie bewaart deze correctie.
                  </Dialog.Description>
                </div>
                <Dialog.Close className="icon-button" aria-label="Sluiten"><X size={18} /></Dialog.Close>
              </div>
              {error && <div className="form-error-summary" role="alert">{error}</div>}
              <form onSubmit={(event) => { void submit(event); }}>
                <div className="form-grid">
                  <label>
                    Fact
                    <select name="fieldName" required value={selectedField} onChange={(event) => setSelectedField(event.target.value)}>
                      {catalog.map((field) => <option key={field.fieldName} value={field.fieldName}>{field.displayLabel}</option>)}
                    </select>
                  </label>
                  {selectedDefinition?.valueKind === "Enum" ? (
                    <label>
                      Gecorrigeerde waarde
                      <select name="value" required>
                        {(selectedDefinition.allowedEnumValues ?? []).map((value) => (
                          <option key={value} value={value}>{enumValueLabelsByField[selectedDefinition.fieldName]?.[value] ?? value}</option>
                        ))}
                      </select>
                    </label>
                  ) : (
                    <label>
                      Gecorrigeerde waarde
                      <input name="value" required maxLength={selectedDefinition?.maxStringLength || undefined} />
                    </label>
                  )}
                  <label className="full">Reden<textarea name="reason" rows={3} required /></label>
                </div>
                <div className="dialog-actions">
                  <Dialog.Close className="button secondary" type="button">Annuleren</Dialog.Close>
                  <button className="button primary" type="submit" disabled={saving}>{saving ? "Opslaan…" : "Override opslaan"}</button>
                </div>
              </form>
            </Dialog.Content>
          </Dialog.Portal>
        </Dialog.Root>
      </div>
      {error && !open && <div className="form-error-summary" role="alert">{error}</div>}
      {overrides.length === 0 ? <div className="empty-inline">Geen actieve overrides. Alle getoonde facts volgen de inventarisbron.</div> : <ul className="override-list">{overrides.map((override) => <li key={override.id}><div><strong>{fieldLabel(override.fieldName)}</strong><span>{overrideDisplayValue(override.value)}</span><small>{override.reason || "Geen reden vastgelegd"}</small></div><button type="button" className="icon-button" disabled={saving} aria-label={`Override voor ${override.fieldName} verwijderen`} onClick={() => { void remove(override.id); }}><RotateCcw aria-hidden="true" size={16} /></button></li>)}</ul>}
    </section>
  );
}
