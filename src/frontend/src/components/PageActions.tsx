import * as Dialog from "@radix-ui/react-dialog";
import * as DropdownMenu from "@radix-ui/react-dropdown-menu";
import { Archive, ChevronDown, Copy, FilePlus2, FolderInput, Link2, MoreHorizontal, Pencil, Star, Trash2, X } from "lucide-react";
import { useEffect, useState, type FormEvent } from "react";
import { apiGet, apiPost, apiPut, ifMatchHeader } from "../api/client";
import type { PageChildrenResponse, PageDetail } from "../api/knowledgeTypes";
import { documentStatusLabels, documentTypeLabels } from "../api/knowledgeTypes";
import { copyText } from "../lib/clipboard";

type PageActionsProps = {
  page: PageDetail;
  onEdit: () => void;
  onCreateChild: () => void;
  onNavigate: (pageId: string) => void;
  onUpdated: (page: PageDetail) => void;
  onTrash: () => void;
};

export function PageActions({ page, onEdit, onCreateChild, onNavigate, onUpdated, onTrash }: PageActionsProps) {
  const [busy, setBusy] = useState(false);
  const [copied, setCopied] = useState(false);
  const [error, setError] = useState<string | null>(null);

  async function update(status: string, tags = page.tags) {
    setBusy(true); setError(null);
    try {
      const updated = await apiPut<PageDetail>(`/api/v1/pages/${page.id}`, {
        title: page.title, markdown: page.markdown, documentType: page.documentType,
        documentStatus: status, changeSummary: "Snelle pagina-actie.", tags
      }, ifMatchHeader(page.eTag));
      onUpdated(updated);
    } catch (caught) { setError(caught instanceof Error ? caught.message : "De pagina-actie is mislukt."); } finally { setBusy(false); }
  }

  async function duplicate() {
    setBusy(true); setError(null);
    try {
      const created = await apiPost<PageDetail>("/api/v1/pages", {
        parentPageId: page.parentPageId, title: `${page.title} — kopie`, documentType: page.documentType,
        markdown: page.markdown, templateKey: null, tags: page.tags
      });
      onNavigate(created.id);
    } catch (caught) { setError(caught instanceof Error ? caught.message : "Dupliceren is mislukt."); } finally { setBusy(false); }
  }

  async function copyPermalink() {
    setError(null);
    try {
      if (!(await copyText(window.location.href))) {
        throw new Error("Het klembord is niet beschikbaar in deze browser.");
      }
      setCopied(true);
      window.setTimeout(() => setCopied(false), 1800);
    } catch (caught) {
      setError(caught instanceof Error ? caught.message : "Permalink kopiëren is mislukt.");
    }
  }

  const favorite = page.tags.includes("favorite");
  return <><div className="document-action-bar">
    <button type="button" className="button primary" onClick={onEdit}><Pencil aria-hidden="true" size={15} />Bewerken<kbd aria-hidden="true">Ctrl/⌘ E</kbd></button>
    <button type="button" className="button secondary" onClick={onCreateChild}><FilePlus2 aria-hidden="true" size={15} />Subpagina</button>
    <PageMetadataDialog key={page.eTag} page={page} onUpdated={onUpdated} />
    <DropdownMenu.Root><DropdownMenu.Trigger className="button secondary" disabled={busy} aria-label="Meer pagina-acties"><MoreHorizontal aria-hidden="true" size={16} /><ChevronDown aria-hidden="true" size={13} /></DropdownMenu.Trigger><DropdownMenu.Portal><DropdownMenu.Content className="dropdown-content" align="end" sideOffset={6}>
      <DropdownMenu.Item className="dropdown-item" onSelect={() => { void update(page.documentStatus, favorite ? page.tags.filter((tag) => tag !== "favorite") : [...page.tags, "favorite"]); }}><Star aria-hidden="true" size={15} />{favorite ? "Uit favorieten" : "Favoriet maken"}</DropdownMenu.Item>
      <DropdownMenu.Item className="dropdown-item" onSelect={() => { void duplicate(); }}><Copy aria-hidden="true" size={15} />Dupliceren</DropdownMenu.Item>
      <DropdownMenu.Item className="dropdown-item" onSelect={() => { void copyPermalink(); }}><Link2 aria-hidden="true" size={15} />{copied ? "Permalink gekopieerd" : "Permalink kopiëren"}</DropdownMenu.Item>
      <PageMoveItem page={page} onUpdated={onUpdated} />
      <DropdownMenu.Separator className="dropdown-separator" />
      {page.documentStatus !== "Archived" && <DropdownMenu.Item className="dropdown-item" onSelect={() => { void update("Archived"); }}><Archive aria-hidden="true" size={15} />Archiveren</DropdownMenu.Item>}
      {!page.trashedAt && <DropdownMenu.Item className="dropdown-item danger" onSelect={onTrash}><Trash2 aria-hidden="true" size={15} />Naar prullenbak</DropdownMenu.Item>}
    </DropdownMenu.Content></DropdownMenu.Portal></DropdownMenu.Root>
  </div>{error && <div className="form-error-summary" role="alert">{error}</div>}</>;
}

function PageMetadataDialog({ page, onUpdated }: { page: PageDetail; onUpdated: (page: PageDetail) => void }) {
  const [open, setOpen] = useState(false); const [saving, setSaving] = useState(false); const [error, setError] = useState<string | null>(null);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setSaving(true); setError(null); const form = new FormData(event.currentTarget); const value = (name: string) => { const entry = form.get(name); return typeof entry === "string" ? entry.trim() : ""; };
    try {
      const updated = await apiPut<PageDetail>(`/api/v1/pages/${page.id}`, { title: value("title"), markdown: page.markdown, documentType: value("documentType"), documentStatus: value("documentStatus"), changeSummary: "Paginametadata bijgewerkt.", tags: value("tags").split(",").map((tag) => tag.trim()).filter(Boolean) }, ifMatchHeader(page.eTag));
      onUpdated(updated); setOpen(false);
    } catch (caught) { setError(caught instanceof Error ? caught.message : "Metadata opslaan is mislukt."); } finally { setSaving(false); }
  }
  return <Dialog.Root open={open} onOpenChange={setOpen}><Dialog.Trigger asChild><button type="button" className="button secondary">Metadata</button></Dialog.Trigger><Dialog.Portal><Dialog.Overlay className="dialog-overlay" /><Dialog.Content className="editorial-dialog"><div className="dialog-heading"><div><p className="eyebrow">Kennisdocument</p><Dialog.Title>Paginametadata</Dialog.Title><Dialog.Description>Wijzig titel, type, status en labels met behoud van inhoud en revisiehistorie.</Dialog.Description></div><Dialog.Close className="icon-button" aria-label="Sluiten"><X size={18} /></Dialog.Close></div>{error && <div className="form-error-summary" role="alert">{error}</div>}<form onSubmit={(event) => { void submit(event); }}><div className="form-grid"><label className="full">Titel<input name="title" required defaultValue={page.title} /></label><label>Documenttype<select name="documentType" defaultValue={page.documentType}>{Object.entries(documentTypeLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label><label>Status<select name="documentStatus" defaultValue={page.documentStatus}>{Object.entries(documentStatusLabels).map(([value, label]) => <option key={value} value={value}>{label}</option>)}</select></label><label className="full">Labels<input name="tags" defaultValue={page.tags.join(", ")} /></label></div><div className="dialog-actions"><Dialog.Close className="button secondary" type="button">Annuleren</Dialog.Close><button className="button primary" type="submit" disabled={saving}>{saving ? "Opslaan…" : "Metadata opslaan"}</button></div></form></Dialog.Content></Dialog.Portal></Dialog.Root>;
}

function PageMoveItem({ page, onUpdated }: { page: PageDetail; onUpdated: (page: PageDetail) => void }) {
  const [open, setOpen] = useState(false); const [roots, setRoots] = useState<PageChildrenResponse["items"]>([]); const [saving, setSaving] = useState(false); const [error, setError] = useState<string | null>(null);
  useEffect(() => { if (open) void apiGet<PageChildrenResponse>("/api/v1/pages/roots?limit=100").then((response) => setRoots(response.items.filter((item) => item.id !== page.id))).catch(() => setError("Bestemmingen konden niet worden geladen.")); }, [open, page.id]);
  async function submit(event: FormEvent<HTMLFormElement>) { event.preventDefault(); setSaving(true); setError(null); const form = new FormData(event.currentTarget); const entry = form.get("parentPageId"); const parentPageId = typeof entry === "string" && entry ? entry : null; try { const moved = await apiPost<PageDetail>(`/api/v1/pages/${page.id}/move`, { newParentPageId: parentPageId, afterSiblingId: null }, ifMatchHeader(page.eTag)); onUpdated(moved); setOpen(false); } catch (caught) { setError(caught instanceof Error ? caught.message : "Verplaatsen is mislukt."); } finally { setSaving(false); } }
  return <Dialog.Root open={open} onOpenChange={setOpen}><Dialog.Trigger asChild><DropdownMenu.Item className="dropdown-item" onSelect={(event) => event.preventDefault()}><FolderInput aria-hidden="true" size={15} />Verplaatsen</DropdownMenu.Item></Dialog.Trigger><Dialog.Portal><Dialog.Overlay className="dialog-overlay" /><Dialog.Content className="editorial-dialog"><div className="dialog-heading"><div><p className="eyebrow">Documentstructuur</p><Dialog.Title>Pagina verplaatsen</Dialog.Title><Dialog.Description>Kies de kennisbankroot of een hoofdpagina. Drag-and-drop is niet vereist.</Dialog.Description></div><Dialog.Close className="icon-button" aria-label="Sluiten"><X size={18} /></Dialog.Close></div>{error && <div className="form-error-summary" role="alert">{error}</div>}<form onSubmit={(event) => { void submit(event); }}><div className="form-grid"><label className="full">Bestemming<select name="parentPageId" defaultValue={page.parentPageId ?? ""}><option value="">Kennisbankroot</option>{roots.map((root) => <option key={root.id} value={root.id}>{root.title}</option>)}</select></label></div><div className="dialog-actions"><Dialog.Close className="button secondary" type="button">Annuleren</Dialog.Close><button className="button primary" type="submit" disabled={saving}>{saving ? "Verplaatsen…" : "Pagina verplaatsen"}</button></div></form></Dialog.Content></Dialog.Portal></Dialog.Root>;
}
