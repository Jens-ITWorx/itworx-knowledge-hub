import * as RadixTooltip from "@radix-ui/react-tooltip";
import type { ReactElement, ReactNode } from "react";

/**
 * The audit found that between 761px and 1024px the primary navigation collapses to
 * bare icons whose only explanation was a native `title` attribute. A `title` is not a
 * real answer: it never appears for keyboard users, it is unreliable for touch, and its
 * delay is not controllable. This wraps Radix's tooltip, which renders on hover *and*
 * on keyboard focus, so an icon-only control explains itself the same way regardless of
 * input device.
 *
 * The trigger keeps its own `aria-label`; the tooltip is presentational
 * (`aria-hidden` via Radix's own behaviour once the trigger is already labelled), so
 * screen-reader users hear the name once rather than twice.
 */
export function TooltipProvider({ children }: { children: ReactNode }) {
  return (
    <RadixTooltip.Provider delayDuration={250} skipDelayDuration={400}>
      {children}
    </RadixTooltip.Provider>
  );
}

export function Tooltip({
  label,
  side = "right",
  enabled = true,
  children,
}: {
  label: string;
  side?: "top" | "right" | "bottom" | "left";
  /** When the control already shows its own visible text, a tooltip is just noise. */
  enabled?: boolean;
  children: ReactElement;
}) {
  if (!enabled) return children;
  return (
    <RadixTooltip.Root>
      <RadixTooltip.Trigger asChild>{children}</RadixTooltip.Trigger>
      <RadixTooltip.Portal>
        <RadixTooltip.Content
          className="tooltip-content"
          side={side}
          sideOffset={8}
        >
          {label}
          <RadixTooltip.Arrow className="tooltip-arrow" width={10} height={5} />
        </RadixTooltip.Content>
      </RadixTooltip.Portal>
    </RadixTooltip.Root>
  );
}
