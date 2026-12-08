import * as Dialog from "@radix-ui/react-dialog";
import { Pencil, Plus, X } from "lucide-react";
import { useState, type FormEvent } from "react";
import { apiPost, apiPut, apiUpload, ifMatchHeader } from "../api/client";
import type {
  CreateProjectRequest,
  ProjectDetail,
  UpdateProjectRequest,
} from "../api/projectTypes";
import { projectPriorityLabels } from "../api/projectTypes";

type ProjectCreateDialogProps = {
  currentUserId: string;
  onCreated: (project: ProjectDetail) => void;
};

export function ProjectCreateDialog({
  currentUserId,
  onCreated,
}: ProjectCreateDialogProps) {
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError(null);
    const form = new FormData(event.currentTarget);
    const request: CreateProjectRequest = {
      name: text(form, "name"),
      summary: text(form, "summary"),
      priority: text(form, "priority"),
      currentStateMarkdown: text(form, "currentStateMarkdown"),
      ownerId: currentUserId,
    };
    try {
      const created = await apiPost<ProjectDetail>("/api/v1/projects", request);
      setOpen(false);
      onCreated(created);
    } catch (caught) {
      setError(
        caught instanceof Error
          ? caught.message
          : "Project aanmaken is mislukt.",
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
          Nieuw project
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="dialog-overlay" />
        <Dialog.Content className="editorial-dialog">
          <DialogHeading
            eyebrow="Portfolio"
            title="Nieuw project"
            description="Maak een ontworpen projectworkspace; details blijven later volledig bewerkbaar."
          />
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
                Naam
                <input name="name" required autoFocus />
              </label>
              <label className="full">
                Samenvatting
                <textarea name="summary" rows={3} />
              </label>
              <label>
                Prioriteit
                <select name="priority" defaultValue="Medium">
                  {Object.entries(projectPriorityLabels).map(
                    ([value, label]) => (
                      <option key={value} value={value}>
                        {label}
                      </option>
                    ),
                  )}
                </select>
              </label>
              <label className="full">
                Huidige stand
                <textarea
                  name="currentStateMarkdown"
                  rows={5}
                  placeholder="Beschrijf doel, actuele status en eerstvolgende stap."
                />
              </label>
            </div>
            <DialogActions saving={saving} submitLabel="Project aanmaken" />
          </form>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

export function ProjectEditDialog({
  project,
  onSaved,
}: {
  project: ProjectDetail;
  onSaved: (project: ProjectDetail) => void;
}) {
  const [open, setOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSaving(true);
    setError(null);
    const form = new FormData(event.currentTarget);
    const icon = form.get("projectIcon");
    const iconFile = icon instanceof File && icon.size > 0 ? icon : null;
    if (iconFile && iconFile.size > 2 * 1024 * 1024) {
      setError("Het projecticoon mag maximaal 2 MiB groot zijn.");
      setSaving(false);
      return;
    }
    const request: UpdateProjectRequest = {
      name: text(form, "name"),
      summary: text(form, "summary"),
      priority: text(form, "priority"),
      currentStateMarkdown: text(form, "currentStateMarkdown"),
      ownerId: project.ownerId,
      startDate: nullable(form, "startDate"),
      targetDate: nullable(form, "targetDate"),
      completionDate: nullable(form, "completionDate"),
      repositoryUrl: nullable(form, "repositoryUrl"),
      liveUrl: nullable(form, "liveUrl"),
      documentationUrl: nullable(form, "documentationUrl"),
      issueTrackerUrl: nullable(form, "issueTrackerUrl"),
      technologies: text(form, "technologies")
        .split(",")
        .map((value) => value.trim())
        .filter(Boolean),
    };
    try {
      const updated = await apiPut<ProjectDetail>(
        `/api/v1/projects/${project.id}`,
        request,
        ifMatchHeader(project.eTag),
      );
      // Keep the form's next If-Match current even when the separate image upload
      // fails after the rest of the project details have already been saved.
      onSaved(updated);
      let saved = updated;
      if (iconFile) {
        const iconResult = await apiUpload<{ iconAttachmentId: string; eTag: string }>(
          `/api/v1/projects/${project.id}/icon`,
          iconFile,
          ifMatchHeader(updated.eTag),
        );
        saved = { ...updated, iconAttachmentId: iconResult.iconAttachmentId, eTag: iconResult.eTag };
        onSaved(saved);
      }
      setOpen(false);
    } catch (caught) {
      setError(
        caught instanceof Error
          ? caught.message
          : "Project opslaan is mislukt.",
      );
    } finally {
      setSaving(false);
    }
  }

  return (
    <Dialog.Root open={open} onOpenChange={setOpen}>
      <Dialog.Trigger asChild>
        <button className="button secondary" type="button">
          <Pencil aria-hidden="true" size={15} />
          Project bewerken
        </button>
      </Dialog.Trigger>
      <Dialog.Portal>
        <Dialog.Overlay className="dialog-overlay" />
        <Dialog.Content className="editorial-dialog">
          <DialogHeading
            eyebrow="Redactionele projectlaag"
            title="Project bewerken"
            description="Werk context, links en planning bij zonder deploymentfacts te wijzigen."
          />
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
              <label>
                Naam
                <input name="name" required defaultValue={project.name} />
              </label>
              <label>
                Prioriteit
                <select name="priority" defaultValue={project.priority}>
                  {Object.entries(projectPriorityLabels).map(
                    ([value, label]) => (
                      <option key={value} value={value}>
                        {label}
                      </option>
                    ),
                  )}
                </select>
              </label>
              <label className="full">
                Projectlogo
                <input
                  name="projectIcon"
                  type="file"
                  accept="image/png,image/jpeg,image/gif,image/webp"
                />
                <small>PNG, JPEG, GIF of WebP · maximaal 2 MiB. Een geüpload logo vervangt het huidige logo.</small>
              </label>
              <label className="full">
                Samenvatting
                <textarea
                  name="summary"
                  rows={3}
                  defaultValue={project.summary}
                />
              </label>
              <label className="full">
                Huidige stand
                <textarea
                  name="currentStateMarkdown"
                  rows={5}
                  defaultValue={project.currentStateMarkdown}
                />
              </label>
              <label>
                Repository
                <input
                  name="repositoryUrl"
                  type="url"
                  defaultValue={project.repositoryUrl ?? ""}
                />
              </label>
              <label>
                Live URL
                <input
                  name="liveUrl"
                  type="url"
                  defaultValue={project.liveUrl ?? ""}
                />
              </label>
              <label>
                Documentatie-URL
                <input
                  name="documentationUrl"
                  type="url"
                  defaultValue={project.documentationUrl ?? ""}
                />
              </label>
              <label>
                Issue tracker
                <input
                  name="issueTrackerUrl"
                  type="url"
                  defaultValue={project.issueTrackerUrl ?? ""}
                />
              </label>
              <label>
                Startdatum
                <input
                  name="startDate"
                  type="date"
                  defaultValue={project.startDate ?? ""}
                />
              </label>
              <label>
                Doeldatum
                <input
                  name="targetDate"
                  type="date"
                  defaultValue={project.targetDate ?? ""}
                />
              </label>
              <label>
                Einddatum
                <input
                  name="completionDate"
                  type="date"
                  defaultValue={project.completionDate ?? ""}
                />
              </label>
              <label className="full">
                Technologieën
                <input
                  name="technologies"
                  defaultValue={project.technologies.join(", ")}
                  placeholder="React, ASP.NET Core, PostgreSQL"
                />
              </label>
            </div>
            <DialogActions saving={saving} submitLabel="Wijzigingen opslaan" />
          </form>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

function DialogHeading({
  eyebrow,
  title,
  description,
}: {
  eyebrow: string;
  title: string;
  description: string;
}) {
  return (
    <div className="dialog-heading">
      <div>
        <p className="eyebrow">{eyebrow}</p>
        <Dialog.Title>{title}</Dialog.Title>
        <Dialog.Description>{description}</Dialog.Description>
      </div>
      <Dialog.Close className="icon-button" aria-label="Sluiten">
        <X aria-hidden="true" size={18} />
      </Dialog.Close>
    </div>
  );
}

function DialogActions({
  saving,
  submitLabel,
}: {
  saving: boolean;
  submitLabel: string;
}) {
  return (
    <div className="dialog-actions">
      <Dialog.Close className="button secondary" type="button">
        Annuleren
      </Dialog.Close>
      <button className="button primary" type="submit" disabled={saving}>
        {saving ? "Opslaan…" : submitLabel}
      </button>
    </div>
  );
}

function text(form: FormData, name: string) {
  const value = form.get(name);
  return typeof value === "string" ? value.trim() : "";
}

function nullable(form: FormData, name: string) {
  return text(form, name) || null;
}
