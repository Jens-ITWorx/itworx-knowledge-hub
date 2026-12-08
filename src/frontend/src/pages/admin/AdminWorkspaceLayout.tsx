import { NavLink, Outlet, useOutletContext } from "react-router";
import type { SessionResponse } from "../../api/types";

const workspaces = [
  ["/admin", "Overzicht", true],
  ["/admin/users", "Gebruikers"],
  ["/admin/access", "Toegang"],
  ["/admin/integrations", "Integraties"],
  ["/admin/inventory", "Inventaris"],
  ["/admin/knowledge", "Kennis"],
  ["/admin/taxonomies", "Classificaties"],
  ["/admin/jobs", "Achtergrondtaken"],
  ["/admin/backups", "Back-ups"],
  ["/admin/audit", "Audit"],
  ["/admin/system", "Systeem"],
  ["/admin/platform", "Platform"]
] as const;

export default function AdminWorkspaceLayout() {
  const context = useOutletContext<{ session: SessionResponse }>();
  return <div className="admin-workspace-shell">
    <nav aria-label="Beheeronderdelen" className="admin-workspace-nav" style={{ display: "flex", flexWrap: "wrap", gap: "0.5rem" }}>
      {workspaces.map(([to, label, exact]) => <NavLink
        key={to}
        to={to}
        end={exact ?? false}
        className={({ isActive }) => isActive ? "button secondary active" : "button secondary"}
      >{label}</NavLink>)}
    </nav>
    <Outlet context={context} />
  </div>;
}
