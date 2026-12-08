import { describe, expect, it } from "vitest";
import { classifyTags, courseContext, knowledgeLayer } from "./knowledgeMetadata";

describe("knowledge metadata", () => {
  it("keeps content labels visible and separates provenance and workflow metadata", () => {
    expect(classifyTags([
      "netwerk",
      "source:canvas",
      "course:zc0026",
      "visibility:private",
      "managed-source"
    ])).toEqual({
      content: ["netwerk"],
      provenance: ["source:canvas", "course:zc0026", "visibility:private"],
      workflow: ["managed-source"]
    });
  });

  it("classifies the three managed layers and extracts course context", () => {
    expect(knowledgeLayer(["source:canvas"])).toBe("source");
    expect(knowledgeLayer(["curated", "course:zc0026"])).toBe("curated");
    expect(knowledgeLayer(["curated", "generated-study-aid"])).toBe("study-aid");
    expect(courseContext(["course:zc0026"])).toBe("ZC0026");
  });
});
