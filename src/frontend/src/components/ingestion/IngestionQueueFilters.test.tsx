import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { describe, expect, it, vi } from "vitest";
import type { IngestionQueueFilters as QueueFilters } from "../../api/intakeTypes";
import { IngestionQueueFilters } from "./IngestionQueueFilters";
import { parseIngestionQueueFilters } from "./ingestionQueueFilterState";

const defaults: QueueFilters = { pageSize: 25 };

describe("IngestionQueueFilters", () => {
  it("bounds and allowlists URL values before they can reach the queue API", () => {
    // Break caught: an offset URL could move a changing review queue between pages.
    expect(parseIngestionQueueFilters("?page=9999&pageSize=0&status=Received&risk=unsafe&minAgeDays=99999&projectId=%20project-1%20")).toEqual({
      pageSize: 1,
      status: "Received",
      projectId: "project-1",
      minAgeDays: 3650,
    });
  });

  it("keeps the cursor-free filter state when filters change and clears all optional values", async () => {
    // Break caught: retaining a cleared value keeps a stale server constraint active.
    const onChange = vi.fn();
    render(<IngestionQueueFilters value={{ ...defaults, status: "Received", projectId: "project-1" }} onChange={onChange} />);
    const user = userEvent.setup();

    await user.selectOptions(screen.getByLabelText("Status filteren"), "ReadyForReview");
    expect(onChange).toHaveBeenLastCalledWith({ ...defaults, status: "ReadyForReview", projectId: "project-1" });

    await user.click(screen.getByRole("button", { name: "Alle filters wissen" }));
    expect(onChange).toHaveBeenLastCalledWith(defaults);
  });
});
