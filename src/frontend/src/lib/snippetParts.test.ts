import { describe, expect, it } from "vitest";
import { snippetParts } from "./snippetParts";

describe("snippetParts", () => {
  it("splits on highlight markers and keeps everything else as plain text", () => {
    expect(snippetParts("a **b** c **<i>d</i>**")).toEqual([
      { text: "a ", highlighted: false },
      { text: "b", highlighted: true },
      { text: " c ", highlighted: false },
      { text: "<i>d</i>", highlighted: true },
    ]);
  });

  it("leaves unmatched or empty markers as text", () => {
    expect(snippetParts("geen markering")).toEqual([{ text: "geen markering", highlighted: false }]);
    expect(snippetParts("half **open")).toEqual([{ text: "half **open", highlighted: false }]);
    expect(snippetParts("leeg **** blijft")).toEqual([{ text: "leeg **** blijft", highlighted: false }]);
  });
});
