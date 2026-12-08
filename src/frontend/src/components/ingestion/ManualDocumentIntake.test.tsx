import { fireEvent, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router";
import { afterEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "../../api/client";
import type { CreateManualProposal } from "../../api/intake";
import type { IngestionProposalDetail } from "../../api/intakeTypes";
import { ManualDocumentIntake } from "./ManualDocumentIntake";

const { create, upload, submit, get } = vi.hoisted(() => ({
  create: vi.fn<(body: CreateManualProposal, key: string) => Promise<IngestionProposalDetail>>(),
  upload: vi.fn<(id: string, file: File, etag: string, key: string) => Promise<IngestionProposalDetail>>(),
  submit: vi.fn<(id: string, etag: string) => Promise<IngestionProposalDetail>>(),
  get: vi.fn<(id: string) => Promise<IngestionProposalDetail>>(),
}));
vi.mock("../../api/intake", () => ({
  problemMessage: () => ({ title: "Intake tijdelijk vertraagd", action: "retry" }),
  createManualProposal: create,
  uploadProposalSource: upload,
  submitManualProposal: submit,
  getIngestionProposal: get,
}));

const detail = (sources: number, status = "Received") => ({
  id: "proposal-1", etag: sources ? "etag-uploaded" : "etag-created", status,
  sources: Array.from({ length: sources }, () => ({ id: "source-1" })),
}) as IngestionProposalDetail;

describe("ManualDocumentIntake", () => {
  afterEach(() => { vi.clearAllMocks(); });

  it("creates, uploads and explicitly submits one document for review", async () => {
    create.mockResolvedValue(detail(0)); upload.mockResolvedValue(detail(1)); submit.mockResolvedValue(detail(1, "ReadyForReview"));
    const onSubmitted = vi.fn();
    const user = userEvent.setup();
    render(<MemoryRouter><ManualDocumentIntake onSubmitted={onSubmitted} /></MemoryRouter>);
    await user.type(screen.getByRole("textbox", { name: "Documenttitel" }), "Routerhandleiding");
    await user.selectOptions(screen.getByRole("combobox", { name: "Documenttype" }), "Runbook");
    await user.type(screen.getByRole("textbox", { name: "Inhoud of toelichting" }), "Samenvatting");
    await user.upload(screen.getByLabelText("Bestand"), new File(["original"], "router.pdf", { type: "application/pdf" }));
    fireEvent.submit(screen.getByRole("button", { name: "Document toevoegen" }).closest("form")!);

    await screen.findByText("Document staat klaar voor beoordeling.");
    expect(create.mock.calls[0]?.[0].publication).toMatchObject({ title: "Routerhandleiding", markdown: "Samenvatting", documentType: "Runbook", mutationKind: "CreatePage" });
    expect(typeof create.mock.calls[0]?.[1]).toBe("string");
    expect(upload.mock.calls[0]?.[0]).toBe("proposal-1");
    expect(upload.mock.calls[0]?.[1]).toBeInstanceOf(File);
    expect(upload.mock.calls[0]?.[2]).toBe("etag-created");
    expect(submit).toHaveBeenCalledWith("proposal-1", "etag-uploaded");
    expect(onSubmitted).toHaveBeenCalledOnce();
    expect(screen.getByRole("link", { name: "Bekijk voorstel" })).toHaveAttribute("href", "/knowledge/intake/proposal-1");
  });

  it("resumes a failed upload without creating a duplicate proposal", async () => {
    create.mockResolvedValue(detail(0)); get.mockResolvedValue(detail(0)); upload.mockRejectedValueOnce(new ApiError(429, { status: 429 })).mockResolvedValueOnce(detail(1)); submit.mockResolvedValue(detail(1, "ReadyForReview"));
    const user = userEvent.setup();
    render(<MemoryRouter><ManualDocumentIntake onSubmitted={vi.fn()} /></MemoryRouter>);
    await user.type(screen.getByRole("textbox", { name: "Documenttitel" }), "Herstelplan");
    await user.type(screen.getByRole("textbox", { name: "Inhoud of toelichting" }), "Herstelstappen");
    await user.upload(screen.getByLabelText("Bestand"), new File(["plan"], "plan.txt", { type: "text/plain" }));
    fireEvent.submit(screen.getByRole("button", { name: "Document toevoegen" }).closest("form")!);
    await screen.findByRole("alert");
    await user.click(screen.getByRole("button", { name: "Indienen hervatten" }));
    await waitFor(() => expect(submit).toHaveBeenCalledOnce());
    expect(create).toHaveBeenCalledOnce();
  });

  it("reconciles a committed upload and submit after their responses are lost", async () => {
    create.mockResolvedValue(detail(0));
    get.mockResolvedValueOnce(detail(1)).mockResolvedValueOnce(detail(1, "ReadyForReview"));
    upload.mockRejectedValueOnce(new Error("connection lost"));
    submit.mockRejectedValueOnce(new Error("connection lost"));
    const user = userEvent.setup();
    render(<MemoryRouter><ManualDocumentIntake onSubmitted={vi.fn()} /></MemoryRouter>);
    await user.type(screen.getByRole("textbox", { name: "Documenttitel" }), "Herstelplan");
    await user.type(screen.getByRole("textbox", { name: "Inhoud of toelichting" }), "Herstelstappen");
    await user.upload(screen.getByLabelText("Bestand"), new File(["plan"], "plan.txt", { type: "text/plain" }));
    fireEvent.submit(screen.getByRole("button", { name: "Document toevoegen" }).closest("form")!);
    await screen.findByRole("alert");
    await user.click(screen.getByRole("button", { name: "Indienen hervatten" }));
    await screen.findByRole("alert");
    await user.click(screen.getByRole("button", { name: "Indienen hervatten" }));
    await screen.findByText("Document staat klaar voor beoordeling.");
    expect(create).toHaveBeenCalledOnce();
    expect(upload).toHaveBeenCalledOnce();
    expect(submit).toHaveBeenCalledOnce();
  });
});
