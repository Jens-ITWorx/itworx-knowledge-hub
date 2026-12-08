export type ActivityItem = {
  id: number;
  actorKind: string;
  actorId: string | null;
  source: string;
  action: string;
  targetType: string | null;
  targetId: string | null;
  summary: string;
  occurredAt: string;
};

export type ActivityListResponse = { items: ActivityItem[] };
