import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { useStableHtml } from "./useStableHtml";

function Content({ html, tick }: { html: string; tick: number }) {
  const content = useStableHtml(html);
  return <article data-tick={tick} dangerouslySetInnerHTML={content} />;
}

function InlineContent({ html, tick }: { html: string; tick: number }) {
  return <article data-tick={tick} dangerouslySetInnerHTML={{ __html: html }} />;
}

/** Re-rendering with a new `tick` changes nothing in the HTML, only forces a render. */
function Harness({ Component, html, tick }: { Component: typeof Content; html: string; tick: number }) {
  return <Component html={html} tick={tick} />;
}

describe("useStableHtml", () => {
  it("keeps the rendered DOM and its added attributes across re-renders with the same HTML", () => {
    const { container, rerender } = render(<Harness Component={Content} html="<p>Tekst</p>" tick={1} />);
    const paragraph = container.querySelector("p")!;
    paragraph.setAttribute("tabindex", "0");

    rerender(<Harness Component={Content} html="<p>Tekst</p>" tick={2} />);

    expect(container.querySelector("p")).toBe(paragraph);
    expect(container.querySelector("p")).toHaveAttribute("tabindex", "0");
  });

  it("replaces the DOM when the HTML itself changes", () => {
    const { container, rerender } = render(<Harness Component={Content} html="<p>Eerste</p>" tick={1} />);
    rerender(<Harness Component={Content} html="<p>Tweede</p>" tick={2} />);
    expect(container.querySelector("p")).toHaveTextContent("Tweede");
  });

  it("treats missing HTML as empty", () => {
    const { container } = render(<Harness Component={Content as never} html={undefined as never} tick={1} />);
    expect(container.querySelector("article")).toBeEmptyDOMElement();
  });

  it("documents the React version in use: since 19.3 an inline object with the same HTML also keeps the DOM", () => {
    // React 19.2 re-assigned innerHTML whenever the object changed identity, the defect
    // useStableHtml was written for. React 19.3 compares the HTML string instead. The hook
    // keeps the behaviour independent of that; if this assertion flips after an upgrade,
    // the hook is what still protects focus and added attributes.
    const { container, rerender } = render(<Harness Component={InlineContent} html="<p>Tekst</p>" tick={1} />);
    const paragraph = container.querySelector("p")!;
    rerender(<Harness Component={InlineContent} html="<p>Tekst</p>" tick={2} />);
    expect(container.querySelector("p")).toBe(paragraph);
  });
});
