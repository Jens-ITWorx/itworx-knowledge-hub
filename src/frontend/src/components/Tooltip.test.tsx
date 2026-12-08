import { render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it } from "vitest";
import { Tooltip, TooltipProvider } from "./Tooltip";

function renderTooltip(enabled = true) {
  return render(
    <TooltipProvider>
      <button type="button">Eerste</button>
      <Tooltip label="Contextpaneel sluiten" enabled={enabled}>
        <button type="button" aria-label="Contextpaneel sluiten">
          <span aria-hidden="true">i</span>
        </button>
      </Tooltip>
    </TooltipProvider>,
  );
}

async function focusTheIconButton() {
  const user = userEvent.setup();
  await user.tab();
  await user.tab();
  return user;
}

describe("Tooltip", () => {
  it("reveals the label on keyboard focus, which a native title attribute never does", async () => {
    renderTooltip();
    expect(screen.queryByRole("tooltip")).toBeNull();

    await focusTheIconButton();

    expect(screen.getByRole("button", { name: "Contextpaneel sluiten" })).toHaveFocus();
    await waitFor(() =>
      expect(screen.getByRole("tooltip")).toHaveTextContent("Contextpaneel sluiten"),
    );
  });

  it("never doubles up the trigger's own accessible name", async () => {
    renderTooltip();
    await focusTheIconButton();
    await waitFor(() => expect(screen.getByRole("tooltip")).toBeInTheDocument());

    expect(screen.getAllByRole("button", { name: "Contextpaneel sluiten" })).toHaveLength(1);
  });

  it("stays out of the way when the control already shows its own visible text", async () => {
    renderTooltip(false);
    await focusTheIconButton();

    expect(screen.getByRole("button", { name: "Contextpaneel sluiten" })).toHaveFocus();
    expect(screen.queryByRole("tooltip")).toBeNull();
  });
});
