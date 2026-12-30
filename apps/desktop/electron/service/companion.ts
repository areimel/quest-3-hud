// The real service behind serviceCore: host it in this process, or join the one already running.
import { hostname } from "node:os";
import { allOps, createRegistry } from "@quest3hud/core/ops/registry";
import { createCompanionContext } from "@quest3hud/core/service/compose";
import { connectOrHost } from "@quest3hud/core/service/connect";
import type { CreateContext } from "@quest3hud/core/service/host";
import type { SecretCipher } from "@quest3hud/core/store/secrets";
import { emit } from "../ipc/handle";
import { log } from "../features/logger";
import { safeStorageCipher } from "./cipher";
import { createService } from "./serviceCore";

let cipher: SecretCipher | null | undefined;
const keyring = (): SecretCipher | null => (cipher === undefined ? (cipher = safeStorageCipher()) : cipher);

/** The app is never asked to stop hosting (`hud service stop`), with or without a keyring. */
const appHosted = (create: CreateContext): CreateContext => async (env) => ({ ...(await create(env)), canHandOver: false });

const readyListeners = new Set<() => void>();

/** Runs after every successful connection to the service: the first, a reconnect and a Retry. */
export function onServiceReady(listener: () => void): () => void {
  readyListeners.add(listener);
  return () => readyListeners.delete(listener);
}

export const service = createService({
  connect: async (signal) => {
    const client = await connectOrHost({
      signal,
      createContext: appHosted(createCompanionContext({ cipher: keyring(), hostName: hostname() })),
      registry: createRegistry(allOps),
      handleSignals: false,   // main.ts closes the service on a signal
      // A `hud service` started from a terminal cannot read keys this app encrypts, so take over from it.
      preferHost: keyring() !== null,
    });
    log.info("service", `Companion service ready as ${client.role}`);
    return client;
  },
  canEncrypt: () => keyring() !== null,
  sinks: {
    state: (s) => {
      if (s.state === "unavailable") log.error("service", `Companion service unavailable: ${s.reason}`);
      emit("ops:service", s);
      if (s.state === "ready") for (const listener of readyListeners) listener();
    },
    changed: (e) => emit("ops:changed", e),
    mutated: (name) => emit("ops:mutated", { name }),
    link: (status) => emit("ops:link-status", status),
  },
});

export async function findPicture(scanId: string): Promise<string | null> {
  const client = await service.client();
  const { output } = await client.invoke("catalog.picture", { id: scanId });
  return output.path;
}
