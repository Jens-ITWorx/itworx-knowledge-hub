import { LeafWikiImportPanel } from "../../components/LeafWikiImportPanel";
import { PageHeader } from "../../components/ProductPrimitives";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
import { CourseTaggingJobForm } from "./CourseTaggingJobForm";

export default function AdminKnowledgePage() {
  useDocumentTitle("Kennisimport");
  return <main id="main-content" tabIndex={-1} className="workspace-page admin-knowledge-page">
    <PageHeader eyebrow="Beheer · Kennis" title="Kennisimport" description="Voer een gecontroleerde, omkeerbare LeafWiki-migratie uit vanaf een gemounte bronmap." />
    <CourseTaggingJobForm />
    <LeafWikiImportPanel />
  </main>;
}
