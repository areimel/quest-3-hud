import { contextBridge, ipcRenderer } from "electron";
import { IPC } from "../shared/ipc";
import type { AppBridge } from "../shared/ipc/bridge";

/** The channel exists and has this kind. Main checks the sender and arguments again; this fails early. */
function spec(channel: unknown, kind: "invoke" | "event"): void {
  const s = typeof channel === "string" ? (IPC as Record<string, { kind: string } | undefined>)[channel] : undefined;
  if (!s || s.kind !== kind) throw new Error(`Not a ${kind} channel: ${String(channel)}`);
}

const PREFIX = /^Error invoking remote method '[^']*': (?:Error: )?/;
const rethrow = (e: unknown): never => { throw new Error((e instanceof Error ? e.message : String(e)).replace(PREFIX, "")); };

const bridge: AppBridge = {
  invoke: (channel, ...args) => { spec(channel, "invoke"); return ipcRenderer.invoke(channel, ...args).catch(rethrow); },
  on: (event, cb) => {
    spec(event, "event");
    const handler = (_e: unknown, payload: unknown) => (cb as (p: unknown) => void)(payload);
    ipcRenderer.on(event, handler);
    return () => { ipcRenderer.removeListener(event, handler); };
  },
  platform: process.platform as AppBridge["platform"],
  initialMode: process.argv.includes("--app-mode=light") ? "light" : "dark",
};

contextBridge.exposeInMainWorld("app", bridge);
