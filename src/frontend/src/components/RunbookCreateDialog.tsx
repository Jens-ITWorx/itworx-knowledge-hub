import * as Dialog from "@radix-ui/react-dialog";
import { Plus, X } from "lucide-react";
import { useState, type FormEvent } from "react";
import { apiPost } from "../api/client";
import type { CreateRunbookRequest, RunbookDetail } from "../api/projectTypes";
import { runbookRiskLabels } from "../api/projectTypes";

export function RunbookCreateDialog({
  onCreated,
}: {
  onCreated: (runbook: RunbookDetail) => void;
}) {
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError(null);
    const form = new FormData(event.currentTarget);
    const value = (name: string) => {
      const entry = form.get(name);
      return typeof entry === "string" ? entry.trim() : "";
    };
    const duration = value("estimatedDurationMinutes");
    const request: CreateRunbookRequest = {
      parentPageId: null,
      title: value("title"),
      markdown: value("markdown"),
      templateKey: null,
      riskLevel: value("riskLevel"),
      requiresMaintenanceWindow: form.get("requiresMaintenanceWindow") === "on",
      estimatedDurationMinutes: duration ? Number(duration) : null,
    };
    try {
      const created = await apiPost<RunbookDetail>("/api/v1/runbooks", request);
      setOpen(false);
      onCreated(created);
    } catch (caught) {
      setError(
        caught instanceof Error
          ? caught.message
          : "Runbook aanmaken is mislukt.",
      );
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog.Root open={open} onOpenChange={setOpen}>
      <Dialog.Trigger asChild>
        <button className="button primary" type="button">
          <Plus aria-hidden="true" size={16} />
          Nieuw runbook
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="dialog-overlay" />
        <Dialog.Content className="editorial-dialog">
          <div className="dialog-heading">
            <div>
              <p className="eyebrow">Operations</p>
              <Dialog.Title>Nieuw runbook</Dialog.Title>
              <Dialog.Description>
                Leg prerequisites, procedure, verificatie en rollback als
                uitvoerbare documentatie vast.
              </Dialog.Description>
            </div>
            <Dialog.Close className="icon-button" aria-label="Sluiten">
              <X aria-hidden="true" size={18} />
            </Dialog.Close>
          </div>
          {error && (
            <div className="form-error-summary" role="alert">
              {error}
            </div>
          )}
          <form
            onSubmit={(event) => {
              void submit(event);
            }}
          >
            <div className="form-grid">
              <label className="full">
                Titel
                <input name="title" required autoFocus />
              </label>
              <label>
                Risiconiveau
                <select name="riskLevel" defaultValue="Medium">
                  {Object.entries(runbookRiskLabels).map(([value, label]) => (
                    <option key={value} value={value}>
                      {label}
                    </option>
                  ))}
                </select>
              </label>
              <label>
                Geschatte duur (minuten)
                <input
                  name="estimatedDurationMinutes"
                  type="number"
                  min="1"
                  max="10080"
                />
              </label>
              <label className="full">
                Procedure (Markdown)
                <textarea
                  name="markdown"
                  required
                  rows={12}
                  defaultValue={
                    "## Voorwaarden\n\n## Stappen\n\n1. \n\n## Verificatie\n\n## Rollback\n"
                  }
                />
              </label>
              <label className="checkbox-label full">
                <input type="checkbox" name="requiresMaintenanceWindow" />
                Onderhoudsvenster vereist
              </label>
            </div>
            <div className="dialog-actions">
              <Dialog.Close className="button secondary" type="button">
                Annuleren
              </Dialog.Close>
              <button
                className="button primary"
                type="submit"
                disabled={saving}
              >
                {saving ? "Aanmaken…" : "Runbook aanmaken"}
              </button>
            </div>
          </form>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}
