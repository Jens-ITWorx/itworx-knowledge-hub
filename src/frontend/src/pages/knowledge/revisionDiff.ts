export type DiffLine = { kind: "equal" | "removed" | "added"; text: string };

export function buildLineDiff(previous: string, current: string): DiffLine[] {
  const before = previous.split("\n");
  const after = current.split("\n");
  let prefix = 0;
  while (prefix < before.length && prefix < after.length && before[prefix] === after[prefix]) prefix += 1;
  let suffix = 0;
  while (suffix < before.length - prefix && suffix < after.length - prefix && before[before.length - 1 - suffix] === after[after.length - 1 - suffix]) suffix += 1;
  return [
    ...before.slice(0, prefix).map((text) => ({ kind: "equal" as const, text })),
    ...before.slice(prefix, before.length - suffix).map((text) => ({ kind: "removed" as const, text })),
    ...after.slice(prefix, after.length - suffix).map((text) => ({ kind: "added" as const, text })),
    ...before.slice(before.length - suffix).map((text) => ({ kind: "equal" as const, text }))
  ];
}
