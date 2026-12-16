export type Task = { id:string; label:string; state:string; version:number };
export type Engagement = { id:string; source:string; owner:string; due:string; legacyStatus:string; tasks:Task[] };
export type Workspace = { cases:Engagement[] };
export type ImportResult = { input:number; accepted:number; created:number; unchanged:number;
  held:{row:number;source:string;reason:string}[]; dryRun:boolean };

export async function engagementRequest<T>(team: string, path = "", body?: object, actor?: string): Promise<T> {
  const response = await fetch("/review-gateway/teams/" + encodeURIComponent(team) + path, {
    method:body ? "POST" : "GET", cache:"no-store",
    body:body ? JSON.stringify(body) : undefined,
    headers: { ...(body ? { "Content-Type":"application/json" } : {}), ...(actor ? { "X-Review-Actor":actor } : {}) },
  });
  const value = await response.json().catch(() => null);
  if (!response.ok) throw new Error(value?.error ?? "Review workspace unavailable. Keep report release on hold.");
  return value as T;
}
