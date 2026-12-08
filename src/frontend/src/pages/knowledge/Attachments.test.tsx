import { render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { Attachments } from "./Attachments";

const pageId = "11111111-1111-1111-1111-111111111111";

function jsonResponse(body: unknown, status = 200) {
  return Promise.resolve({
    ok: status < 400,
    status,
    headers: new Headers({ "content-type": "application/json" }),
    json: () => Promise.resolve(body),
    text: () => Promise.resolve(JSON.stringify(body))
  });
}

describe("Attachments", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.restoreAllMocks();
  });

  it("lists uploaded attachments once expanded", async () => {
    vi.stubGlobal(
      "fetch",
      vi.fn().mockImplementation(() =>
        jsonResponse({
          items: [
            {
              id: "22222222-2222-2222-2222-222222222222",
              filename: "foto.png",
              mediaType: "image/png",
              deliveryPolicy: "InlinePreviewEligible",
              byteLength: 2048,
              description: null,
              altText: null,
              createdAt: "2026-01-01T00:00:00Z"
            }
          ]
        })
      )
    );

    const user = userEvent.setup();
    render(<Attachments pageId={pageId} />);

    await user.click(screen.getByText("Bijlagen"));

    expect(await screen.findByRole("link", { name: "foto.png" })).toHaveAttribute(
      "href",
      "/api/v1/attachments/22222222-2222-2222-2222-222222222222/content"
    );
    expect(screen.getByText("2 KiB")).toBeInTheDocument();
  });

  it("uploads a file and refreshes the list, and copies a Markdown image reference", async () => {
    const uploadedFile = { name: "foto.png" };
    let listCallCount = 0;

    const fetchMock = vi.fn().mockImplementation((input: string, init?: RequestInit) => {
      if (input.includes("/auth/csrf")) {
        return jsonResponse({ token: "test-token", headerName: "X-CSRF-Token" });
      }
      if (init?.method === "POST") {
        return jsonResponse({
          id: "22222222-2222-2222-2222-222222222222",
          filename: "foto.png",
          mediaType: "image/png",
          deliveryPolicy: "InlinePreviewEligible",
          byteLength: 2048,
          description: null,
          altText: null,
          createdAt: "2026-01-01T00:00:00Z"
        });
      }

      listCallCount += 1;
      return jsonResponse({
        items:
          listCallCount === 1
            ? []
            : [
                {
                  id: "22222222-2222-2222-2222-222222222222",
                  filename: "foto.png",
                  mediaType: "image/png",
                  deliveryPolicy: "InlinePreviewEligible",
                  byteLength: 2048,
                  description: null,
                  altText: null,
                  createdAt: "2026-01-01T00:00:00Z"
                }
              ]
      });
    });
    vi.stubGlobal("fetch", fetchMock);

    const writeText = vi.spyOn(navigator.clipboard, "writeText").mockResolvedValue(undefined);

    const user = userEvent.setup();
    render(<Attachments pageId={pageId} />);

    await user.click(screen.getByText("Bijlagen"));
    expect(await screen.findByText("Nog geen bijlagen.")).toBeInTheDocument();

    const file = new File(["inhoud"], uploadedFile.name, { type: "image/png" });
    const input = screen.getByLabelText("Bijlage toevoegen");
    await user.upload(input, file);

    expect(await screen.findByRole("link", { name: "foto.png" })).toBeInTheDocument();

    await user.click(screen.getByRole("button", { name: "Kopieer Markdown-verwijzing" }));

    // The button's own label flips to "Gekopieerd" only after the clipboard write's
    // promise resolves and state updates — waiting for that also guarantees the
    // writeText assertion below runs after the async call actually happened.
    expect(await screen.findByRole("button", { name: "Gekopieerd" })).toBeInTheDocument();
    expect(writeText).toHaveBeenCalledWith(
      "![foto.png](/api/v1/attachments/22222222-2222-2222-2222-222222222222/content)"
    );
  });
});
