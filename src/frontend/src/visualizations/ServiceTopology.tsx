import { motion, useReducedMotion } from "motion/react";
import { Box, Database, Globe2, Network, Server, Waypoints } from "lucide-react";
import type { InfrastructureServiceDetail } from "../api/infrastructureTypes";

function compactLabel(label: string, maximumLength = 18) {
  return label.length > maximumLength ? `${label.slice(0, maximumLength - 1)}…` : label;
}

export function ServiceTopology({ detail }: { detail: InfrastructureServiceDetail }) {
  const reducedMotion = useReducedMotion();
  const nodes = [
    { id: "service", label: detail.service.name, x: 260, y: 110, icon: Server, tone: "primary" },
    ...detail.components.slice(0, 3).map((item, index) => ({ id: item.id, label: item.name, x: 72, y: 48 + index * 64, icon: Box, tone: "component" })),
    ...detail.databases.slice(0, 2).map((item, index) => ({ id: item.id, label: item.name, x: 448, y: 62 + index * 92, icon: Database, tone: "database" })),
    ...detail.endpoints.slice(0, 2).map((item, index) => ({ id: item.id, label: item.publishedPort ? `:${item.publishedPort}` : item.host, x: 260 + index * 118 - 59, y: 214, icon: Globe2, tone: "endpoint" }))
  ];
  const center = nodes[0]!;

  if (nodes.length === 1) {
    return <div className="topology-empty"><Waypoints aria-hidden="true" size={26} /><strong>Nog geen componentrelaties</strong><span>Een volgende inventarisatie kan de topologie aanvullen.</span></div>;
  }

  return <div className="topology-canvas" aria-label={`Topologie van ${detail.service.name}`} role="img">
    <svg viewBox="0 0 520 270" preserveAspectRatio="xMidYMid meet">
      {nodes.slice(1).map((node, index) => <motion.path key={`edge-${node.id}`} d={`M${center.x} ${center.y} C${(center.x + node.x) / 2} ${center.y}, ${(center.x + node.x) / 2} ${node.y}, ${node.x} ${node.y}`} className="topology-edge" initial={reducedMotion ? false : { pathLength: 0 }} animate={{ pathLength: 1 }} transition={{ duration: .55, delay: index * .06 }} />)}
      {nodes.map((node, index) => <motion.g key={node.id} data-topology-node={node.id} transform={`translate(${node.x - 64} ${node.y - 24})`} initial={reducedMotion ? false : { opacity: 0, scale: .9 }} animate={{ opacity: 1, scale: 1 }} transition={{ duration: .3, delay: index * .05 }}>
        {node.label.length > 18 && <title>{node.label}</title>}
        <rect width="128" height="48" rx="12" className={`topology-node ${node.tone}`} />
        <foreignObject x="10" y="10" width="28" height="28"><div className="topology-node-icon"><node.icon size={16} aria-hidden="true" /></div></foreignObject>
        <text x="44" y="29" className="topology-label">{compactLabel(node.label)}</text>
      </motion.g>)}
      {detail.networks.length > 0 && <g className="topology-network-key" transform="translate(12 238)"><Network aria-hidden="true" size={16} /><text x="24" y="13" className="topology-caption">{detail.networks.length} netwerk{detail.networks.length === 1 ? "" : "en"}</text></g>}
    </svg>
  </div>;
}
