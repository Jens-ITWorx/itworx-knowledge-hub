import "@testing-library/jest-dom/vitest";

if (typeof window.matchMedia !== "function") {
  Object.defineProperty(window, "matchMedia", {
    configurable: true,
    value: (query: string): MediaQueryList => ({
      matches: false,
      media: query,
      onchange: null,
      addListener: () => undefined,
      removeListener: () => undefined,
      addEventListener: () => undefined,
      removeEventListener: () => undefined,
      dispatchEvent: () => false
    })
  });
}

/**
 * jsdom implements no layout, so it ships no ResizeObserver. Radix's popper-based
 * primitives (tooltip arrow, dropdown positioning) measure their trigger with one and
 * throw without it. A no-op observer is the honest shim: it lets the component mount
 * and behave, while leaving anything genuinely layout-dependent to the Playwright
 * suites that run in a real browser.
 */
if (typeof globalThis.ResizeObserver !== "function") {
  globalThis.ResizeObserver = class {
    observe(): void {}
    unobserve(): void {}
    disconnect(): void {}
  };
}
