import { createElement, type PropsWithChildren } from "react";
import { vi } from "vitest";

/**
 * A deterministic stand-in for the `motion` package, used by every visualization
 * component test (ServerMap/ServiceTopology/ProjectSignature).
 *
 * Rationale: `motion/react`'s real animation engine schedules style updates outside
 * React's synchronous render pass (rAF/layout-effect driven), so a real render in
 * jsdom does not synchronously reflect `initial`/`animate` as inline styles —
 * verified directly (opacity stayed `""` immediately after render in both the
 * reduced-motion and non-reduced-motion case, an apples-to-apples empty result that
 * would make an assertion on it vacuously true either way). Asserting on rendered
 * style is therefore not a meaningful way to test
 * docs/design/v2/motion-specification.md's "reduced motion renders the final state"
 * requirement in this test environment.
 *
 * Instead, this mock renders each `motion.<tag>` as its plain SVG/HTML tag and
 * exposes the exact `initial` prop it was given as a serialized `data-motion-initial`
 * attribute. This tests the actual code path every visualization is responsible for —
 * `initial={reducedMotion ? false : {...}}` — deterministically and without relying
 * on the animation library's internal scheduling, while still failing if that
 * ternary is ever removed, inverted, or a new animated element forgets it.
 */
export const mockUseReducedMotion = vi.fn();

export const motionMockProxy = new Proxy(
  {},
  {
    get: (_target, tag: string) =>
      function MotionMock({ initial, children, ...rest }: PropsWithChildren<Record<string, unknown>>) {
        // `animate`/`transition` are motion-only props with no DOM equivalent; strip
        // them (rather than spreading onto the plain tag) so this mock never produces
        // an "unrecognized attribute" warning that would drown out real test output.
        const { animate, transition, ...domProps } = rest;
        void animate;
        void transition;
        return createElement(tag, { ...domProps, "data-motion-initial": JSON.stringify(initial ?? null) }, children);
      }
  }
);
