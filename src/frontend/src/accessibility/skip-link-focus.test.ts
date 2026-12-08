import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { installSkipLinkFocusHandler } from "./skip-link-focus";

describe("skip-link focus handling", () => {
  let cleanup: (() => void) | undefined;
  let originalScrollIntoView: PropertyDescriptor | undefined;
  let scrollIntoViewMock: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    window.history.replaceState(null, "", "/infrastructure");
    document.body.innerHTML = `
      <a class="skip-link" href="#main-content">Ga naar de inhoud</a>
      <div id="root">
        <main id="main-content" tabindex="-1">Laden</main>
      </div>
      <button type="button">Andere bediening</button>
    `;
    originalScrollIntoView = Object.getOwnPropertyDescriptor(HTMLElement.prototype, "scrollIntoView");
    scrollIntoViewMock = vi.fn();
    Object.defineProperty(HTMLElement.prototype, "scrollIntoView", {
      configurable: true,
      value: scrollIntoViewMock
    });
    cleanup = installSkipLinkFocusHandler(document);
  });

  afterEach(() => {
    vi.useRealTimers();
    cleanup?.();
    cleanup = undefined;
    if (originalScrollIntoView) {
      Object.defineProperty(HTMLElement.prototype, "scrollIntoView", originalScrollIntoView);
    } else {
      Reflect.deleteProperty(HTMLElement.prototype, "scrollIntoView");
    }
    vi.restoreAllMocks();
    document.body.replaceChildren();
    window.history.replaceState(null, "", "/");
  });

  it("keeps fragment, focus and scrolling behavior for a skip-link activation", () => {
    const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
    const main = document.getElementById("main-content")!;
    const click = new MouseEvent("click", { bubbles: true, cancelable: true });

    link.dispatchEvent(click);

    expect(click.defaultPrevented).toBe(true);
    expect(window.location.hash).toBe("#main-content");
    expect(main).toHaveFocus();
    expect(scrollIntoViewMock).toHaveBeenCalledWith({ block: "start" });
  });

  it("follows focus from the session loading main through the route skeleton to loaded content", async () => {
    const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
    const loadingMain = document.getElementById("main-content")!;
    const loadingWrapper = document.createElement("div");
    loadingMain.replaceWith(loadingWrapper);
    loadingWrapper.append(loadingMain);
    link.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    expect(loadingMain).toHaveFocus();

    const routeSkeleton = document.createElement("main");
    routeSkeleton.id = "main-content";
    routeSkeleton.tabIndex = -1;
    routeSkeleton.setAttribute("aria-busy", "true");
    routeSkeleton.textContent = "Werkruimte wordt geladen";
    const loadedRouteWrapper = document.createElement("div");
    loadedRouteWrapper.className = "route-workspace";
    loadedRouteWrapper.append(routeSkeleton);
    loadingWrapper.replaceWith(loadedRouteWrapper);
    await new Promise<void>((resolve) => window.setTimeout(resolve, 0));
    expect(routeSkeleton).toHaveFocus();

    const loadedMain = document.createElement("main");
    loadedMain.id = "main-content";
    loadedMain.tabIndex = -1;
    loadedMain.textContent = "Operationeel overzicht";
    routeSkeleton.replaceWith(loadedMain);

    await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

    expect(loadedMain).toHaveFocus();
  });

  it.each([
    [
      "tabs away",
      () => document.dispatchEvent(new KeyboardEvent("keydown", { key: "Tab", bubbles: true }))
    ],
    [
      "presses elsewhere",
      () => document.querySelector("button")!.dispatchEvent(new Event("pointerdown", { bubbles: true }))
    ],
    ["focuses another control", () => document.querySelector("button")!.focus()]
  ])(
    "does not restore focus after the user %s before later main replacements",
    async (_interaction, interact) => {
      const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
      const loadingMain = document.getElementById("main-content")!;
      link.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
      interact();

      const routeSkeleton = document.createElement("main");
      routeSkeleton.id = "main-content";
      routeSkeleton.tabIndex = -1;
      loadingMain.replaceWith(routeSkeleton);
      await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

      const loadedMain = document.createElement("main");
      loadedMain.id = "main-content";
      loadedMain.tabIndex = -1;
      routeSkeleton.replaceWith(loadedMain);

      await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

      expect(loadedMain).not.toHaveFocus();
    }
  );

  it("does not focus main content before a skip link is activated", async () => {
    const readyMain = document.getElementById("main-content")!;
    readyMain.remove();

    const replacement = document.createElement("main");
    replacement.id = "main-content";
    replacement.tabIndex = -1;
    document.getElementById("root")!.append(replacement);
    await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

    expect(replacement).not.toHaveFocus();
  });

  it("stops the replacement watcher when its bounded focus intent expires", async () => {
    vi.useFakeTimers();
    const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
    const loadingMain = document.getElementById("main-content")!;
    link.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));

    await vi.advanceTimersByTimeAsync(31_000);

    const loadedMain = document.createElement("main");
    loadedMain.id = "main-content";
    loadedMain.tabIndex = -1;
    loadingMain.replaceWith(loadedMain);
    await Promise.resolve();

    expect(loadedMain).not.toHaveFocus();
  });

  it("does not restore focus after the route or fragment changes", async () => {
    const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
    const loadingMain = document.getElementById("main-content")!;
    link.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));
    window.history.pushState(null, "", "/projects#other");

    const loadedMain = document.createElement("main");
    loadedMain.id = "main-content";
    loadedMain.tabIndex = -1;
    loadingMain.replaceWith(loadedMain);
    await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

    expect(loadedMain).not.toHaveFocus();
  });

  it("disconnects the pending observer when the handler is disposed", async () => {
    const link = document.querySelector<HTMLAnchorElement>("a.skip-link")!;
    const loadingMain = document.getElementById("main-content")!;
    link.dispatchEvent(new MouseEvent("click", { bubbles: true, cancelable: true }));

    cleanup?.();
    cleanup = undefined;

    const loadedMain = document.createElement("main");
    loadedMain.id = "main-content";
    loadedMain.tabIndex = -1;
    loadingMain.replaceWith(loadedMain);
    await new Promise<void>((resolve) => window.setTimeout(resolve, 0));

    expect(loadedMain).not.toHaveFocus();
  });
});
