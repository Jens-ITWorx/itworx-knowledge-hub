import { act, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it } from "vitest";
import { OfflineBanner } from "./OfflineBanner";

// V2-R3 (docs/adr/ADR-027-v2-r3-context-inspector-and-daily-ux-completeness.md): the
// app previously had no offline signal at all — a mutation attempted while offline
// just failed with an unlabeled generic error and nothing told the user *why*.
describe("OfflineBanner", () => {
  afterEach(() => {
    Object.defineProperty(navigator, "onLine", { configurable: true, value: true });
  });

  it("shows nothing while the browser reports it is online", () => {
    Object.defineProperty(navigator, "onLine", { configurable: true, value: true });
    render(<OfflineBanner />);
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("shows a clear, accessible banner as soon as the browser goes offline, and hides it again once back online", () => {
    Object.defineProperty(navigator, "onLine", { configurable: true, value: true });
    render(<OfflineBanner />);
    expect(screen.queryByRole("status")).not.toBeInTheDocument();

    act(() => {
      Object.defineProperty(navigator, "onLine", { configurable: true, value: false });
      window.dispatchEvent(new Event("offline"));
    });
    expect(screen.getByRole("status")).toHaveTextContent("Offline modus");

    act(() => {
      Object.defineProperty(navigator, "onLine", { configurable: true, value: true });
      window.dispatchEvent(new Event("online"));
    });
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
  });

  it("starts already showing the banner if the browser was already offline at mount", () => {
    Object.defineProperty(navigator, "onLine", { configurable: true, value: false });
    render(<OfflineBanner />);
    expect(screen.getByRole("status")).toHaveTextContent("Offline modus");
  });
});
