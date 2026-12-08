import { useId, useRef, useState } from "react";
import { apiGet, apiUpload, ApiError } from "../../api/client";
import type { AttachmentListResponse, AttachmentSummary } from "../../api/attachmentTypes";
import { copyText } from "../../lib/clipboard";

export type AttachmentsProps = {
  pageId: string;
};

type State =
  | { kind: "idle" }
  | { kind: "loading" }
  | { kind: "error" }
  | { kind: "ready"; items: AttachmentSummary[] };

function formatSize(byteLength: number): string {
  if (byteLength < 1024) {
    return `${byteLength} B`;
  }
  if (byteLength < 1024 * 1024) {
    return `${Math.round(byteLength / 1024)} KiB`;
  }
  return `${(byteLength / (1024 * 1024)).toFixed(1)} MiB`;
}

/** Bijlagen (attachments): list, upload, and a copyable Markdown reference for
 * inserting an attachment into the page's content (docs/13-attachments.md). */
export function Attachments({ pageId }: AttachmentsProps) {
  const headingId = useId();
  const fileInputId = useId();
  const [state, setState] = useState<State>({ kind: "idle" });
  const [uploading, setUploading] = useState(false);
  const [uploadError, setUploadError] = useState<string | null>(null);
  const [copiedId, setCopiedId] = useState<string | null>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);

  async function loadItems() {
    setState({ kind: "loading" });
    try {
      const response = await apiGet<AttachmentListResponse>(`/api/v1/pages/${pageId}/attachments`);
      setState({ kind: "ready", items: response.items });
    } catch {
      setState({ kind: "error" });
    }
  }

  function handleToggle(event: React.SyntheticEvent<HTMLDetailsElement>) {
    if (!event.currentTarget.open || state.kind !== "idle") {
      return;
    }
    void loadItems();
  }

  async function handleUpload(file: File) {
    setUploading(true);
    setUploadError(null);
    try {
      await apiUpload(`/api/v1/pages/${pageId}/attachments`, file);
      await loadItems();
      if (fileInputRef.current) {
        fileInputRef.current.value = "";
      }
    } catch (error) {
      setUploadError(error instanceof ApiError ? error.message : "Uploaden is mislukt.");
    } finally {
      setUploading(false);
    }
  }

  async function handleCopyReference(item: AttachmentSummary) {
    const isImage = item.deliveryPolicy === "InlinePreviewEligible";
    const reference = `${isImage ? "!" : ""}[${item.filename}](/api/v1/attachments/${item.id}/content)`;
    try {
      if (!(await copyText(reference))) return;
      setCopiedId(item.id);
      setTimeout(() => setCopiedId(null), 2000);
    } catch {
      // Clipboard access can be denied by the browser; the reference text remains
      // visible in the list either way, so the user can still select and copy it
      // manually.
    }
  }

  return (
    <details className="attachments" onToggle={handleToggle}>
      <summary id={headingId}>Bijlagen</summary>

      <div className="field">
        <label htmlFor={fileInputId}>Bijlage toevoegen</label>
        <input
          id={fileInputId}
          ref={fileInputRef}
          type="file"
          disabled={uploading}
          onChange={(event) => {
            const file = event.target.files?.[0];
            if (file) {
              void handleUpload(file);
            }
          }}
        />
      </div>

      {uploading && <p role="status">Bezig met uploaden…</p>}
      {uploadError && (
        <div className="form-error-summary" role="alert">
          {uploadError}
        </div>
      )}

      {state.kind === "loading" && <p role="status">Bijlagen worden geladen…</p>}
      {state.kind === "error" && (
        <p role="alert" className="tree-error">
          Bijlagen konden niet worden geladen.
        </p>
      )}
      {state.kind === "ready" && state.items.length === 0 && <p>Nog geen bijlagen.</p>}

      {state.kind === "ready" && state.items.length > 0 && (
        <ul className="attachments-list" aria-labelledby={headingId}>
          {state.items.map((item) => (
            <li key={item.id}>
              <a href={`/api/v1/attachments/${item.id}/content`} target="_blank" rel="noopener noreferrer">
                {item.filename}
              </a>
              <span className="attachment-meta">{formatSize(item.byteLength)}</span>
              <button type="button" className="secondary-action" onClick={() => { void handleCopyReference(item); }}>
                {copiedId === item.id ? "Gekopieerd" : "Kopieer Markdown-verwijzing"}
              </button>
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}
