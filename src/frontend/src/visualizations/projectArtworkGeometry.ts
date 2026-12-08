/** Stable hash used to create a project-specific graphic from its persisted ID. */
export function projectArtSeed(identity: string): number {
  let hash = 2166136261;
  for (const character of identity) {
    hash ^= character.codePointAt(0) ?? 0;
    hash = Math.imul(hash, 16777619);
  }
  return hash >>> 0;
}

/** Creates a repeatable, non-text project mark; no initials are used as a logo. */
export function projectArtPolygonPoints(
  identity: string,
  centerX: number,
  centerY: number,
  radius: number,
  vertexCount = 7,
): string {
  const seed = projectArtSeed(identity);
  return Array.from({ length: vertexCount }, (_, index) => {
    const angle = (Math.PI * 2 * index) / vertexCount - Math.PI / 2 + (seed % 31) / 100;
    const variation = 0.7 + ((seed >>> ((index * 4) % 28)) & 7) / 25;
    const x = centerX + Math.cos(angle) * radius * variation;
    const y = centerY + Math.sin(angle) * radius * variation;
    return `${x.toFixed(2)},${y.toFixed(2)}`;
  }).join(" ");
}
