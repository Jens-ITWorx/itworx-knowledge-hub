export type KnowledgeLayer = "source" | "curated" | "study-aid" | "authored";

export type ClassifiedTags = {
  content: string[];
  provenance: string[];
  workflow: string[];
};

const provenancePrefixes = ["source:", "source-id:", "course:", "canvas:", "import-batch:", "visibility:", "derived-from:", "curation-key:"];
const workflowTags = new Set([
  "managed-source",
  "curated",
  "generated-study-aid",
  "source-archive",
  "incomplete-source",
  "needs-review",
  "reviewed",
  "favorite",
  "protected-user-notes"
]);

export function classifyTags(tags: string[]): ClassifiedTags {
  const classified: ClassifiedTags = { content: [], provenance: [], workflow: [] };

  for (const tag of tags) {
    if (provenancePrefixes.some((prefix) => tag.startsWith(prefix))) {
      classified.provenance.push(tag);
    } else if (workflowTags.has(tag)) {
      classified.workflow.push(tag);
    } else {
      classified.content.push(tag);
    }
  }

  return classified;
}

export function knowledgeLayer(tags: string[]): KnowledgeLayer {
  if (tags.includes("generated-study-aid")) return "study-aid";
  if (tags.includes("curated")) return "curated";
  if (tags.includes("source:canvas") || tags.includes("source-archive")) return "source";
  return "authored";
}

export const knowledgeLayerLabels: Record<KnowledgeLayer, string> = {
  source: "Bronarchief",
  curated: "Gecureerde kennis",
  "study-aid": "Studiehulp",
  authored: "Eigen kennis"
};

export function courseContext(tags: string[]): string | null {
  const tag = tags.find((value) => value.startsWith("course:"));
  return tag ? tag.slice("course:".length).toUpperCase() : null;
}
