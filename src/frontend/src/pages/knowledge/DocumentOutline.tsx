import { ListTree } from "lucide-react";
import { useEffect, useState, type RefObject } from "react";
import type { OutlineHeading } from "./outlineHeadings";

function findHeading(container: HTMLElement | null, id: string): HTMLElement | null {
  if (!container) return null;
  for (const element of container.querySelectorAll<HTMLElement>("h2[id], h3[id]")) {
    if (element.id === id) return element;
  }
  return null;
}

/**
 * Compact reader outline for h2/h3 headings (M10 L06). On wide screens it sits in a
 * sticky column beside the text; on narrower screens it is a collapsed "Op deze
 * pagina" disclosure above the text, so it never takes the reading space. Activating
 * a link scrolls to the heading and moves keyboard focus there. The section being
 * read is marked with aria-current and a visible bar, never with colour alone.
 */
export function DocumentOutline({
  headings,
  contentRef,
}: {
  headings: OutlineHeading[];
  contentRef: RefObject<HTMLElement | null>;
}) {
  const [activeId, setActiveId] = useState<string | null>(null);

  useEffect(() => {
    const container = contentRef.current;
    if (!container || typeof IntersectionObserver === "undefined") return;
    const elements = headings
      .map((heading) => findHeading(container, heading.id))
      .filter((element): element is HTMLElement => element !== null);
    const visible = new Set<string>();
    const observer = new IntersectionObserver((entries) => {
      for (const entry of entries) {
        if (entry.isIntersecting) visible.add(entry.target.id);
        else visible.delete(entry.target.id);
      }
      const first = elements.find((element) => visible.has(element.id));
      if (first) setActiveId(first.id);
    }, { rootMargin: "-72px 0px -60% 0px" });
    for (const element of elements) observer.observe(element);
    return () => observer.disconnect();
  }, [contentRef, headings]);

  if (headings.length < 2) return null;

  function jump(id: string) {
    const target = findHeading(contentRef.current, id);
    if (!target) return;
    if (!target.hasAttribute("tabindex")) target.setAttribute("tabindex", "-1");
    target.scrollIntoView?.({ block: "start" });
    target.focus({ preventScroll: true });
    setActiveId(id);
  }

  const list = (
    <ol>
      {headings.map((heading) => (
        <li key={heading.id} className={heading.level === 3 ? "outline-level-3" : undefined}>
          <a
            href={`#${encodeURIComponent(heading.id)}`}
            aria-current={activeId === heading.id ? "location" : undefined}
            onClick={(event) => {
              event.preventDefault();
              jump(heading.id);
            }}
          >
            {heading.text}
          </a>
        </li>
      ))}
    </ol>
  );

  return (
    <>
      <nav className="document-outline document-outline-wide" aria-label="Op deze pagina">
        <p className="document-outline-title"><ListTree aria-hidden="true" size={15} />Op deze pagina</p>
        {list}
      </nav>
      <details className="document-outline document-outline-compact">
        <summary><ListTree aria-hidden="true" size={15} />Op deze pagina</summary>
        <nav aria-label="Op deze pagina (compact)">{list}</nav>
      </details>
    </>
  );
}
