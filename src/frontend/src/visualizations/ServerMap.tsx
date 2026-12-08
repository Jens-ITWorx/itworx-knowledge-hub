import { motion, useReducedMotion } from "motion/react";
import { Link } from "react-router";
import type { InfrastructureOverview } from "../api/infrastructureTypes";
import { shortHostLabel } from "./hostLabel";

// The node box is a fixed 88px wide SVG rect — a real hostname (e.g. "Unraid —
// 192.0.2.10", a legitimately long, human-readable identifier a host can
// carry) can easily exceed what fits, and SVG <text> never wraps or clips itself the
// way HTML text does, so an untruncated long label visibly spills out past the node's
// own box edge. Truncating here (and exposing the full value via <title>, a native
// tooltip, and the existing aria-label) keeps the diagram legible for any real label
// length instead of only the short synthetic ones ("Unraid", "web-01") this was
// originally designed and tested against.
function truncateLabel(label: string, max = 16): string {
  return label.length > max ? `${label.slice(0, max - 1)}…` : label;
}

export function ServerMap({ overview }: { overview: InfrastructureOverview }) {
  const reducedMotion = useReducedMotion();
  const host = overview.hosts[0];
  const hasInventory = overview.latestSnapshot != null;
  const hostState = !host ? "neutral" : host.presence === "Present" ? "healthy" : "attention";
  const nodes = [
    { id: "host", to: "/infrastructure", x: 80, y: 94, label: host?.hostname ? shortHostLabel(host.hostname) : "Unraid", type: "host", value: host?.operatingSystem || "Host", status: hostState },
    { id: "services", to: "/infrastructure/services", x: 260, y: 54, label: "Services", type: "service", value: `${overview.serviceCount} geregistreerd`, status: !hasInventory ? "neutral" : overview.unhealthyServiceCount > 0 || overview.missingServiceCount > 0 ? "attention" : "healthy" },
    { id: "storage", to: "/infrastructure/storage", x: 260, y: 134, label: "Opslag", type: "storage", value: "Capaciteit", status: "neutral" },
    { id: "backup", to: "/runbooks", x: 438, y: 54, label: "Back-ups", type: "backup", value: `${overview.unprotectedServiceCount} open`, status: !hasInventory ? "neutral" : overview.unprotectedServiceCount > 0 ? "attention" : "healthy" },
    { id: "health", to: "/infrastructure/services?status=attention", x: 438, y: 134, label: "Health", type: "health", value: `${overview.unhealthyServiceCount} aandacht`, status: !hasInventory ? "neutral" : overview.unhealthyServiceCount > 0 ? "attention" : "healthy" }
  ];
  const edges = [
    { from: nodes[0]!, to: nodes[1]! }, { from: nodes[0]!, to: nodes[2]! },
    { from: nodes[1]!, to: nodes[3]! }, { from: nodes[1]!, to: nodes[4]! },
    { from: nodes[2]!, to: nodes[3]! }
  ];

  const hostDescription = !host
    ? "hoststatus onbekend"
    : host.presence === "Present"
      ? `host ${shortHostLabel(host.hostname)} is aanwezig`
      : `host ${shortHostLabel(host.hostname)} is niet aangetroffen`;

  return <div className="server-map" role="group" aria-label={`Serverkaart: ${hostDescription}, ${overview.serviceCount} services geregistreerd, ${overview.missingServiceCount} niet aangetroffen en ${overview.unhealthyServiceCount} ongezond.`}>
    <svg viewBox="0 0 520 190" preserveAspectRatio="xMidYMid meet">
      <defs><linearGradient id="edge-gradient" x1="0" x2="1"><stop offset="0" stopColor="var(--viz-line)" stopOpacity=".25" /><stop offset="1" stopColor="var(--viz-accent)" stopOpacity=".7" /></linearGradient></defs>
      {edges.map(({ from, to }, index) => <motion.path key={`${from.id}-${to.id}`} d={`M${from.x + 42} ${from.y} C${from.x + 92} ${from.y}, ${to.x - 92} ${to.y}, ${to.x - 42} ${to.y}`} fill="none" stroke="url(#edge-gradient)" strokeWidth="1.5" initial={reducedMotion ? false : { pathLength: 0, opacity: 0 }} animate={{ pathLength: 1, opacity: 1 }} transition={{ duration: .7, delay: index * .08 }} />)}
      {nodes.map((node, index) => <motion.g key={node.id} initial={reducedMotion ? false : { opacity: 0, scale: .92 }} animate={{ opacity: 1, scale: 1 }} transition={{ duration: .35, delay: index * .07 }}>
        {/* Only rendered when actually truncated — otherwise this would duplicate the
            visible label's own text content, tripping up any exact-text query
            (testing-library, browser find-in-page) that doesn't expect two matching
            nodes for one short, untruncated label. */}
        {node.label.length > 16 && <title>{node.label}</title>}
        <Link to={node.to} className="map-link" aria-label={`${node.label}: ${node.value} openen`}>
          <rect x={node.x - 44} y={node.y - 27} width="88" height="54" rx="12" className={`map-node ${node.type} ${node.status}`} />
          <circle cx={node.x - 29} cy={node.y - 11} r="3" className={`map-status ${node.status}`} />
          <text x={node.x - 20} y={node.y - 7} className="map-label">{truncateLabel(node.label)}</text>
          <text x={node.x} y={node.y + 12} textAnchor="middle" className="map-value">{node.value}</text>
        </Link>
      </motion.g>)}
    </svg>
  </div>;
}
