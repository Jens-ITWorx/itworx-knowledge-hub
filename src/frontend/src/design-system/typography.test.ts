import { readFileSync, readdirSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";

/**
 * The OUX audit found 62 places where operational metadata was rendered at roughly
 * 10px. Raising them once is not enough: the same drift reappears the moment a new
 * rule hard-codes `font-size: .65rem`. This suite is the durable floor.
 *
 * Two floors, both from `docs/operational-ux/ROADMAP.md` (OUX-2):
 *   - 12px for anything a user has to read;
 *   - 14px for anything a user has to click, type into or navigate by.
 */

const DESIGN_SYSTEM = join(__dirname);
const ROOT_FONT_SIZE_PX = 16;
const READ_FLOOR_PX = 12;
const CONTROL_FLOOR_PX = 14;

/**
 * Diagram text lives inside an SVG `viewBox` and is scaled by the SVG's own layout
 * width, so its declared `px` value is not its rendered size. These labels always
 * have a non-diagram equivalent in the same view (a fact list or table), so they are
 * exempt from the floor by design rather than by omission.
 */
const SVG_SCALED = [
  ".map-label",
  ".map-value",
  ".topology-label",
  ".topology-caption",
  ".project-tech-label",
  ".project-core-label",
];

/** `html` establishes the rem basis itself and must stay at the browser default. */
const ROOT_RULES = ["html"];

interface Declaration {
  file: string;
  selector: string;
  value: string;
}

function selectorAt(css: string, index: number): string {
  let depth = 0;
  for (let i = index; i >= 0; i -= 1) {
    const char = css[i];
    if (char === "}") {
      depth += 1;
    } else if (char === "{") {
      if (depth === 0) {
        let start = i - 1;
        while (start >= 0 && css[start] !== "{" && css[start] !== "}") {
          start -= 1;
        }
        return css
          .slice(start + 1, i)
          .replace(/\/\*[\s\S]*?\*\//g, "")
          .trim()
          .replace(/\s+/g, " ");
      }
      depth -= 1;
    }
  }
  return "<root>";
}

function collectDeclarations(): Declaration[] {
  const found: Declaration[] = [];
  for (const file of readdirSync(DESIGN_SYSTEM).filter((name) =>
    name.endsWith(".css"),
  )) {
    const css = readFileSync(join(DESIGN_SYSTEM, file), "utf8");
    const pattern = /font-size:\s*([^;}]+)/g;
    let match = pattern.exec(css);
    while (match !== null) {
      found.push({
        file,
        selector: selectorAt(css, match.index),
        value: (match[1] ?? "").trim(),
      });
      match = pattern.exec(css);
    }
  }
  return found;
}

/** Resolves a token or literal to px, or null when it is intentionally relative. */
function toPx(value: string, tokens: Map<string, string>): number | null {
  const token = /^var\((--[\w-]+)\)/.exec(value);
  if (token) {
    const resolved = token[1] === undefined ? undefined : tokens.get(token[1]);
    return resolved === undefined ? null : toPx(resolved, tokens);
  }
  if (value.startsWith("clamp(")) {
    const first = value.slice("clamp(".length).split(",")[0]?.trim() ?? "";
    return toPx(first, tokens);
  }
  if (value.endsWith("rem"))
    return Number.parseFloat(value) * ROOT_FONT_SIZE_PX;
  if (value.endsWith("px")) return Number.parseFloat(value);
  return null;
}

function readTokens(): Map<string, string> {
  const css = readFileSync(join(DESIGN_SYSTEM, "tokens.css"), "utf8");
  const tokens = new Map<string, string>();
  const pattern = /(--text-[\w-]+|--leading-[\w-]+):\s*([^;]+);/g;
  let match = pattern.exec(css);
  while (match !== null) {
    if (match[1] !== undefined && match[2] !== undefined)
      tokens.set(match[1], match[2].trim());
    match = pattern.exec(css);
  }
  return tokens;
}

/**
 * Only the element that actually receives the click or keystroke has to clear the
 * control floor. Supporting text *inside* a control (a `small` hint under an option,
 * a `kbd` glyph in the command trigger) is caption text and is judged by the 12px
 * floor instead, so the pattern is matched against the last compound selector only.
 */
const CONTROL_PATTERN =
  /^(button|input|select|textarea|summary|a)([:.[]|$)|^\.(button|navigation-item|dropdown-item|tree-item|tree-load-more|settings-reset|password-visibility-toggle)|^label([:.[]|$)|\[role="(option|tab|menuitem)"\]/;

function lastCompound(selector: string): string[] {
  return selector
    .split(",")
    .map(
      (part) =>
        part
          .trim()
          .split(/[\s>+~]+/)
          .filter(Boolean)
          .at(-1) ?? "",
    )
    .filter(Boolean);
}

function isControl(selector: string): boolean {
  return lastCompound(selector).some((compound) =>
    CONTROL_PATTERN.test(compound),
  );
}

function isExempt(selector: string): boolean {
  return (
    SVG_SCALED.some((name) => selector.includes(name)) ||
    ROOT_RULES.includes(selector) ||
    selector === "<root>"
  );
}

describe("design-system typography", () => {
  const tokens = readTokens();
  const declarations = collectDeclarations().filter(
    (entry) => !isExempt(entry.selector),
  );

  it("declares the semantic scale as tokens", () => {
    expect(tokens.get("--text-caption")).toBe("0.75rem");
    expect(tokens.get("--text-label")).toBe("0.875rem");
    expect([...tokens.keys()]).toEqual(
      expect.arrayContaining([
        "--text-caption",
        "--text-meta",
        "--text-label",
        "--text-body",
        "--text-prose",
      ]),
    );
  });

  it("sizes every rule from a token rather than an ad-hoc value", () => {
    const literal = declarations.filter(
      (entry) =>
        !entry.value.startsWith("var(--text") && entry.value !== "inherit",
    );
    expect(
      literal.map((entry) => `${entry.file} ${entry.selector}: ${entry.value}`),
    ).toEqual([]);
  });

  it("keeps all readable text at or above the 12px floor", () => {
    const tooSmall = declarations.filter((entry) => {
      const px = toPx(entry.value, tokens);
      return px !== null && px < READ_FLOOR_PX;
    });
    expect(
      tooSmall.map(
        (entry) => `${entry.file} ${entry.selector}: ${entry.value}`,
      ),
    ).toEqual([]);
  });

  it("keeps all interactive text at or above the 14px control floor", () => {
    const tooSmall = declarations.filter((entry) => {
      if (!isControl(entry.selector)) return false;
      const px = toPx(entry.value, tokens);
      return px !== null && px < CONTROL_FLOOR_PX;
    });
    expect(
      tooSmall.map(
        (entry) => `${entry.file} ${entry.selector}: ${entry.value}`,
      ),
    ).toEqual([]);
  });

  it("never lets compact density shrink type", () => {
    const css = readFileSync(join(DESIGN_SYSTEM, "tokens.css"), "utf8");
    const compact =
      /:root\[data-density="compact"\][^{]*\{([^}]*)\}/.exec(css)?.[1] ?? "";
    expect(compact).not.toMatch(/font-size|--text-/);
  });
});
