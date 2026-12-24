type Reply = { id?: number; result?: unknown; error?: string; event?: string; data?: unknown };
type WebView = { postMessage(message: unknown): void; addEventListener(type: "message", listener: (event: { data: Reply }) => void): void };

const webview = (window as unknown as { chrome?: { webview?: WebView } }).chrome?.webview;
const waiting = new Map<number, { resolve(value: unknown): void; reject(error: Error): void }>();
const listeners = new Map<string, Set<(data: never) => void>>();
let nextId = 1;

export const hosted = Boolean(webview);

webview?.addEventListener("message", ({ data: reply }) => {
  if (reply.event) {
    listeners.get(reply.event)?.forEach((listener) => listener(reply.data as never));
    return;
  }
  const request = waiting.get(reply.id!);
  if (!request) return;
  waiting.delete(reply.id!);
  if (reply.error) request.reject(new Error(reply.error));
  else request.resolve(reply.result);
});

export function call<T = void>(method: string, params: object = {}): Promise<T> {
  if (!webview) return Promise.reject(new Error("Open Gamut.exe to use this."));
  const id = nextId++;
  return new Promise<T>((resolve, reject) => {
    waiting.set(id, { resolve: resolve as (value: unknown) => void, reject });
    webview.postMessage({ id, method, params });
  });
}

export function listen<T>(event: string, listener: (data: T) => void): () => void {
  const group = listeners.get(event) ?? new Set();
  listeners.set(event, group);
  group.add(listener as (data: never) => void);
  return () => group.delete(listener as (data: never) => void);
}
