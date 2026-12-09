import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { StatusBadge } from "./ProductPrimitives";

describe("StatusBadge", () => {
  it.each([
    ["Unhealthy", "Ongezond", "critical"],
    ["Healthy", "Gezond", "positive"],
    ["Degraded", "Verminderd", "warning"],
    ["Unknown", "Onbekend", "neutral"],
  ])("matches the displayed severity for %s", (value, label, tone) => {
    render(<StatusBadge value={value} />);
    expect(screen.getByText(label)).toHaveClass(tone);
  });
});
