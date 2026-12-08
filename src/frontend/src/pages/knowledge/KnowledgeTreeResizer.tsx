import type { PointerEvent as ReactPointerEvent } from "react";
import { KnowledgeTreeWidthBounds } from "../../preferences/preferences-context";

const { minimum, maximum } = KnowledgeTreeWidthBounds;
const clampWidth = (width: number) => Math.min(maximum, Math.max(minimum, Math.round(width)));

/**
 * Vertical separator between the knowledge tree and the document (M10 L06). Drag it
 * with a mouse, pen or finger, or focus it and use the arrow keys (20 px per step,
 * 60 px with Shift), Home and End. Desktop only: on mobile the tree is a drawer.
 */
export function KnowledgeTreeResizer({
  width,
  onChange,
  controls,
}: {
  width: number;
  onChange: (width: number) => void;
  controls: string;
}) {
  function beginDrag(event: ReactPointerEvent<HTMLDivElement>) {
    if (event.button !== 0) return;
    event.preventDefault();
    const handle = event.currentTarget;
    handle.setPointerCapture(event.pointerId);
    const startX = event.clientX;
    const startWidth = width;
    const move = (moveEvent: PointerEvent) => onChange(clampWidth(startWidth + moveEvent.clientX - startX));
    const end = () => {
      handle.removeEventListener("pointermove", move);
      handle.removeEventListener("pointerup", end);
      handle.removeEventListener("pointercancel", end);
    };
    handle.addEventListener("pointermove", move);
    handle.addEventListener("pointerup", end);
    handle.addEventListener("pointercancel", end);
  }

  return (
    <div
      className="knowledge-tree-resizer"
      role="separator"
      aria-orientation="vertical"
      aria-label="Breedte kennisboom"
      aria-controls={controls}
      aria-valuemin={minimum}
      aria-valuemax={maximum}
      aria-valuenow={width}
      aria-valuetext={`${width} pixels`}
      tabIndex={0}
      onPointerDown={beginDrag}
      onKeyDown={(event) => {
        const step = event.shiftKey ? 60 : 20;
        let next: number | null = null;
        if (event.key === "ArrowLeft") next = width - step;
        if (event.key === "ArrowRight") next = width + step;
        if (event.key === "Home") next = minimum;
        if (event.key === "End") next = maximum;
        if (next === null) return;
        event.preventDefault();
        onChange(clampWidth(next));
      }}
    />
  );
}
