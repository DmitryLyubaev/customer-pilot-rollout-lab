export async function request<T>(path: string, body?: object, headers?: Record<string, string>): Promise<T> {
  const response = await fetch(path, body === undefined ? { cache: "no-store" } : {
    method: "POST",
    headers: { "Content-Type": "application/json", ...headers },
    body: JSON.stringify(body),
  });
  if (!response.ok) {
    const result = await response.json().catch(() => null);
    throw new Error(typeof result?.error === "string" ? result.error : `Request failed (${response.status}).`);
  }
  return await response.json() as T;
}

export const errorMessage = (error: unknown) => error instanceof Error ? error.message : "The request failed.";
export const dateTime = new Intl.DateTimeFormat("en-AU", { dateStyle: "medium", timeStyle: "medium", timeZone: "UTC" });
