import { Compass, Home } from "lucide-react";
import { Link } from "react-router";
import { useDocumentTitle } from "../../hooks/useDocumentTitle";
export default function NotFoundPage() { useDocumentTitle("Niet gevonden"); return <main id="main-content" tabIndex={-1} className="workspace-page"><div className="large-empty"><Compass size={40} /><p className="eyebrow">404</p><h1>Deze werkruimte bestaat niet</h1><p>Controleer de URL of ga terug naar het operationele overzicht.</p><Link className="button primary" to="/"><Home size={16} />Naar home</Link></div></main>; }
