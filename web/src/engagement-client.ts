import type { Schedule, ScheduleComparison } from "../../review-worker/comparison";

export type EvidenceRef = { schedule:string; revision:string; digest:string };
export type Task = { id:string; label:string; state:string; version:number; dependencies:string[]; assignee?:string|null };
type Document = Schedule & { digest:string; uploader:string; reason:string };
type Decision = { id:string; action:string; task?:string; actor:string; at:string; reason:string };
export type Engagement = { id:string; source:string; owner:string; due:string; legacyStatus:string; tasks:Task[];
  revision:number; documents:Document[]; history:Decision[]; signOffs:{id:string;revision:number}[];
  comparison?:ScheduleComparison|null; receipts:ReleaseReceipt[]; pendingReceiptOperation?:string;
  unsentRelease?: {operation:string;revision:number;signOff:string;attempts:number} };
export type ReleaseReceipt = { id:string; operation:string; revision:number; signOff:string; actor:string; at:string };
export type Workspace = { cases:Engagement[]; now:string; activated:boolean; paused:boolean;
  uat?: {id:string;team:string;checks:string[]}|null;
  enterprise?: {receiptVerifications?:Record<string,string>}; };
export type ImportResult = { input:number; accepted:number; created:number; unchanged:number;
  held:{row:number;source:string;reason:string}[]; dryRun:boolean };

export class EngagementRequestError extends Error {
  readonly status: number;
  constructor(message:string,status:number,readonly code?:string) { super(message); this.status=status; }
}

export async function engagementRequest<T>(team: string, path = "", body?: object, actor?: string): Promise<T> {
  const response = await fetch("/review-gateway/teams/" + encodeURIComponent(team) + path, {
    method:body ? "POST" : "GET", cache:"no-store",
    body:body ? JSON.stringify(body) : undefined,
    headers: { ...(body ? { "Content-Type":"application/json" } : {}), "X-Review-Actor":actor ?? team + "-preparer" },
  });
  const value = await response.json().catch(() => null);
  if (!response.ok) throw new EngagementRequestError(value?.error ?? "Review workspace unavailable. Keep report release on hold.",response.status,value?.code);
  return value as T;
}
