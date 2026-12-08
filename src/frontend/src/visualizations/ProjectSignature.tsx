import { motion, useReducedMotion } from "motion/react";
import type { ProjectDetail } from "../api/projectTypes";
import { projectArtPolygonPoints } from "./projectArtworkGeometry";
import { projectLogoSource } from "./projectLogoSource";

export function ProjectSignature({ project }: { project: Pick<ProjectDetail, "id" | "name" | "technologies" | "status"> & Partial<Pick<ProjectDetail, "slug" | "iconAttachmentId">> }) {
  const reducedMotion = useReducedMotion();
  const logoSource = projectLogoSource(project.slug ?? project.id, project.iconAttachmentId);
  const seed = [...project.id].reduce((sum, character) => sum + character.charCodeAt(0), 0);
  const rings = Math.max(3, Math.min(6, project.technologies.length + 2));
  const corePoints = projectArtPolygonPoints(project.id, 180, 90, 30, 7);
  return <div className="project-signature" role="img" aria-label={`${logoSource ? "Logo en projectillustratie" : "Projectillustratie"} voor ${project.name}, status ${project.status}.`}><svg viewBox="0 0 360 180"><defs><linearGradient id={`project-gradient-${seed}`} x1="0" y1="0" x2="1" y2="1"><stop stopColor="var(--viz-accent)" /><stop offset="1" stopColor="var(--viz-secondary)" /></linearGradient></defs>{Array.from({ length: rings }, (_, index) => { const radius = 24 + index * 17; return <motion.circle key={radius} cx="180" cy="90" r={radius} fill="none" stroke={`url(#project-gradient-${seed})`} strokeWidth={index === 0 ? 2.5 : 1} opacity={.72 - index * .08} initial={reducedMotion ? false : { pathLength: 0, rotate: -8 }} animate={{ pathLength: 1, rotate: 0 }} transition={{ duration: .7 + index * .12, delay: index * .05 }} />; })}{project.technologies.slice(0, 6).map((technology, index) => { const angle = ((seed % 40) + index * (360 / Math.max(1, project.technologies.length))) * Math.PI / 180; const radius = 42 + (index % 3) * 24; const x = 180 + Math.cos(angle) * radius; const y = 90 + Math.sin(angle) * radius; return <g key={technology}><circle cx={x} cy={y} r="7" className="project-tech-node" /><text x={x} y={y + 22} textAnchor="middle" className="project-tech-label">{technology.slice(0, 12)}</text></g>; })}<motion.polygon points={corePoints} className="project-core" initial={reducedMotion ? false : { opacity: 0, scale: .8 }} animate={{ opacity: 1, scale: 1 }} transition={{ duration: .45 }} /><circle cx="180" cy="90" r="7" className="project-core-center" /></svg>{logoSource && <img className="project-signature-logo" src={logoSource} alt="" aria-hidden="true" onError={(event) => { event.currentTarget.hidden = true; }} />}</div>;
}
