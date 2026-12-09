import { lazy } from "react";
import { Navigate, Route, Routes } from "react-router";
import type { SessionResponse } from "../api/types";
import { AppShell } from "../layouts/AppShell";
import { usePreferences } from "../preferences/preferences-context";

const DashboardPage = lazy(() => import("../pages/v2/DashboardPage"));
const InfrastructureOverviewPage = lazy(() => import("../pages/v2/InfrastructureOverviewPage"));
const StoragePage = lazy(() => import("../pages/v2/StoragePage"));
const ServicesCatalogPage = lazy(() => import("../pages/v2/ServicesCatalogPage"));
const ServiceDetailPage = lazy(() => import("../pages/v2/ServiceDetailPage"));
const ProjectsOverviewPage = lazy(() => import("../pages/v2/ProjectsOverviewPage"));
const ProjectWorkspacePage = lazy(() => import("../pages/v2/ProjectWorkspacePage"));
const DecisionWorkspacePage = lazy(() => import("../pages/v2/DecisionWorkspacePage"));
const RunbooksOverviewPage = lazy(() => import("../pages/v2/RunbooksOverviewPage"));
const RunbookWorkspacePage = lazy(() => import("../pages/v2/RunbookWorkspacePage"));
const KnowledgeRoutePage = lazy(() => import("../pages/v2/KnowledgeRoutePage"));
const KnowledgeEditorRoute = lazy(() => import("../pages/v2/KnowledgeEditorRoute"));
const ReviewOverviewPage = lazy(() => import("../pages/v2/ReviewOverviewPage"));
const LabelsPage = lazy(() => import("../pages/v2/LabelsPage"));
const IngestionQueuePage = lazy(() => import("../pages/v2/IngestionQueuePage"));
const IngestionReviewPage = lazy(() => import("../pages/v2/IngestionReviewPage"));
const SearchRoutePage = lazy(() => import("../pages/v2/SearchRoutePage"));
const ActivityPage = lazy(() => import("../pages/v2/ActivityPage"));
const SettingsPage = lazy(() => import("../pages/v2/SettingsPage"));
const AdminWorkspaceLayout = lazy(() => import("../pages/admin/AdminWorkspaceLayout"));
const AdminOverviewPage = lazy(() => import("../pages/admin/AdminOverviewPage"));
const AdminUsersPage = lazy(() => import("../pages/admin/AdminUsersPage"));
const AdminAccessPage = lazy(() => import("../pages/admin/AdminAccessPage"));
const AdminIntegrationsPage = lazy(() => import("../pages/admin/AdminIntegrationsPage"));
const AdminInventoryPage = lazy(() => import("../pages/admin/AdminInventoryPage"));
const AdminKnowledgePage = lazy(() => import("../pages/admin/AdminKnowledgePage"));
const AdminBackupsPage = lazy(() => import("../pages/admin/AdminBackupsPage"));
const AdminSystemPage = lazy(() => import("../pages/admin/AdminSystemPage"));
const AdminPlatformPage = lazy(() => import("../pages/admin/AdminPlatformPage"));
const AdminJobsPage = lazy(() => import("../pages/admin/AdminJobsPage"));
const AdminAuditPage = lazy(() => import("../pages/admin/AdminAuditPage"));
const AdminTaxonomiesPage = lazy(() => import("../pages/admin/AdminTaxonomiesPage"));
const NotFoundPage = lazy(() => import("../pages/v2/NotFoundPage"));

export function AuthenticatedRoutes({ session }: { session: SessionResponse }) {
  const canEditKnowledge = session.role === "Editor" || session.role === "Administrator";
  return (
      <Routes>
        <Route element={<AppShell session={session} />}>
          <Route index element={<LandingRoute />} />
          <Route path="infrastructure" element={<InfrastructureOverviewPage />} />
          <Route path="infrastructure/storage" element={<StoragePage />} />
          <Route path="infrastructure/services" element={<ServicesCatalogPage />} />
          <Route path="infrastructure/services/:serviceId" element={<ServiceDetailPage />} />
          <Route path="projects" element={<ProjectsOverviewPage />} />
          <Route path="projects/:projectId" element={<ProjectWorkspacePage />} />
          <Route path="projects/:projectId/decisions/:decisionId" element={<DecisionWorkspacePage />} />
          <Route path="runbooks" element={<RunbooksOverviewPage />} />
          <Route path="runbooks/:runbookId" element={<RunbookWorkspacePage />} />
          <Route path="knowledge" element={<KnowledgeRoutePage />} />
          <Route path="knowledge/intake" element={session.features?.ingestionProposals ? <IngestionQueuePage /> : <NotFoundPage />} />
          <Route path="knowledge/intake/:proposalId" element={session.features?.ingestionProposals ? <IngestionReviewPage /> : <NotFoundPage />} />
          <Route path="knowledge/review" element={<ReviewOverviewPage />} />
          <Route path="knowledge/labels" element={<LabelsPage />} />
          <Route path="knowledge/new" element={canEditKnowledge ? <KnowledgeEditorRoute mode="create" /> : <Navigate to="/knowledge" replace />} />
          <Route path="knowledge/:pageId/:slug?/edit" element={canEditKnowledge ? <KnowledgeEditorRoute mode="edit" /> : <Navigate to=".." relative="path" replace />} />
          <Route path="knowledge/:pageId/:slug?" element={<KnowledgeRoutePage />} />
          <Route path="search" element={<SearchRoutePage />} />
          <Route path="activity" element={<ActivityPage />} />
          <Route path="settings" element={<SettingsPage />} />
          <Route path="admin" element={session.role === "Administrator" ? <AdminWorkspaceLayout /> : <Navigate to="/" replace />}>
            <Route index element={<AdminOverviewPage />} />
            <Route path="users" element={<AdminUsersPage />} />
            <Route path="access" element={<AdminAccessPage />} />
            <Route path="integrations" element={<AdminIntegrationsPage />} />
            <Route path="inventory" element={<AdminInventoryPage />} />
            <Route path="knowledge" element={<AdminKnowledgePage />} />
            <Route path="backups" element={<AdminBackupsPage />} />
            <Route path="audit" element={<AdminAuditPage />} />
            <Route path="jobs" element={<AdminJobsPage />} />
            <Route path="system" element={<AdminSystemPage />} />
            <Route path="platform" element={<AdminPlatformPage />} />
            <Route path="taxonomies" element={<AdminTaxonomiesPage />} />
          </Route>
          <Route path="*" element={<NotFoundPage />} />
        </Route>
      </Routes>
  );
}

function LandingRoute() {
  const { defaultLandingPage } = usePreferences();
  return defaultLandingPage === "/" ? <DashboardPage /> : <Navigate to={defaultLandingPage} replace />;
}
