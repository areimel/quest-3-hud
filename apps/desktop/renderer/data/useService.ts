// The service's state and the headset link, pushed by main.
import { useSyncExternalStore } from "react";
import type { OpsStatus, ServiceState } from "../../shared/ipc/ops";

let current: OpsStatus = {
  service: { state: "starting", serviceRole: null, canStoreKeys: false, reason: null },
  link: null,
};
const listeners = new Set<() => void>();
let started = false;

function publish(patch: Partial<OpsStatus>): void {
  current = { ...current, ...patch };
  for (const listener of [...listeners]) listener();
}

function start(): void {
  if (started) return;
  started = true;
  let pushed = false;   // a push is newer than the first answer
  window.app.on("ops:service", (service) => {
    pushed = true;
    publish(service.state === "ready" ? { service } : { service, link: null });
  });
  window.app.on("ops:link-status", (link) => publish({ link }));
  window.app.invoke("ops:status").then(
    (status) => publish({ service: pushed ? current.service : status.service, link: current.link ?? status.link }),
    (e: unknown) => console.warn("ops:status failed:", e),
  );
}

function subscribe(listener: () => void): () => void {
  start();
  listeners.add(listener);
  return () => void listeners.delete(listener);
}

export function useOpsStatus(): OpsStatus {
  return useSyncExternalStore(subscribe, () => current);
}

const retry = (): void => {
  window.app.invoke("ops:retry").catch((e: unknown) => console.warn("ops:retry failed:", e));
};

/** `{ state, serviceRole, canStoreKeys, reason, retry }`. */
export function useService(): ServiceState & { retry(): void } {
  return { ...useOpsStatus().service, retry };
}
