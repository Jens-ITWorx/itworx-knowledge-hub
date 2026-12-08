export type AttachmentSummary = {
  id: string;
  filename: string;
  mediaType: string;
  deliveryPolicy: string;
  byteLength: number;
  description: string | null;
  altText: string | null;
  createdAt: string;
};

export type AttachmentListResponse = {
  items: AttachmentSummary[];
};
