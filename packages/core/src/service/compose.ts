// Builds the one real OpContext a host runs with: store, link server, sync and AI wired together.
// Every program that can host (the desktop app, `hud service`) passes the result to connectOrHost.
import { hostname } from "node:os";
import { setTimeout as sleep } from "node:timers/promises";

import packageJson from "../../package.json" with { type: "json" };
import { createChatControl } from "../ai/chat.ts";
import { appRegistry } from "../ai/chatTools.ts";
import type { ToolRegistry } from "../ai/chatTools.ts";
import { createDescriberRoute } from "../ai/describerRoute.ts";
import type { ModelDeps } from "../ai/models.ts";
import { createAiControl } from "../ai/scan.ts";
import { createLinkServer } from "../link/server.ts";
import { withStoreLock } from "../ops/context.ts";
import type { ChangeEvent, ChatControl, DocumentId, OpContext } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import { readPcSettings } from "../ops/settings.ts";
import { openStore } from "../store/open.ts";
import type { Store } from "../store/open.ts";
import type { SecretCipher } from "../store/secrets.ts";
import { createSyncSession } from "../sync/session.ts";
import { createListeners } from "./client.ts";
import type { CreateContext, HostParts } from "./host.ts";
import { createFileLogger } from "./log.ts";
import type { ServicePaths } from "./paths.ts";

/** How long `dispose` waits for replies and received messages still being worked on. */
const DRAIN_MS = 5000;

export interface CompanionOptions {
  /** Encrypts AI provider keys at rest. Null on a headless host, which reads keys from the environment. */
  cipher: SecretCipher | null;
  /** Shown to the headset when pairing if the pcName setting is empty. */
  hostName?: string;
  /** Where provider keys are looked up; the process's environment unless a test says otherwise. */
  env?: Readonly<Record<string, string | undefined>>;
  /** Replaced by tests. */
  createModel?: ModelDeps["createModel"];
  /** For tests: where to listen at launch, and which addresses to offer. */
  link?: { listenHost?: string; port?: number; addresses?: () => string[] };
}

/** Work under way that `dispose` has to see finished before the database closes. */
function createInFlight() {
  const running = new Set<Promise<unknown>>();
  return {
    track<T>(work: Promise<T>): Promise<T> {
      const done = work.then(
        () => void running.delete(done),
        () => void running.delete(done),
      );
      running.add(done);
      return work;
    },
    settled: () => Promise.all(running),
  };
}

async function compose(
  options: CompanionOptions,
  paths: ServicePaths,
  store: Store,
): Promise<HostParts> {
  const now = Date.now;
  const log = createFileLogger(paths.log, now);
  const env = options.env ?? process.env;
  if (store.movedAside) log.warn("The database was damaged and has been replaced");

  const inFlight = createInFlight();
  const pictureArrived = createListeners<ChangeEvent>();
  const chatMutated = createListeners<string>();

  // One object for every part: `withStoreLock` goes by identity. A picture that arrives is a
  // change of its scan for whoever is looking, but not one to send back to the headset.
  const documents: Store["documents"] = {
    ...store.documents,
    onChange(listener) {
      const stop = store.documents.onChange(listener);
      const stopPictures = pictureArrived.add(listener);
      return () => {
        stop();
        stopPictures();
      };
    },
  };

  const models: ModelDeps = {
    settings: store.settings,
    keys: store.secrets,
    env,
    ...(options.createModel ? { createModel: options.createModel } : {}),
  };
  const clock = { now };

  const listenHost = options.link?.listenHost;
  const addresses = options.link?.addresses;
  const link = createLinkServer({
    deviceId: store.deviceId,
    appVersion: packageJson.version,
    hostName: options.hostName || hostname(),
    devices: store.devices,
    documents,
    pictures: store.pictures,
    settings: store.settings,
    now,
    log,
    createSession(deps) {
      const session = createSyncSession(deps);
      return {
        start: () => session.start(),
        receive: (message) => inFlight.track(session.receive(message)),
        dispose: () => session.dispose(),
      };
    },
    describer: createDescriberRoute({ ...models, log, clock }),
    onPictureStored: (scanId) =>
      pictureArrived.send({ ids: [`scan/${scanId}` as DocumentId], origin: "remote" }),
    ...(listenHost ? { listenHost } : {}),
    ...(addresses ? { listAddresses: addresses } : {}),
  });

  // The assistant runs operations itself, so their changes to what is not a document would
  // otherwise go unannounced.
  const registry: ToolRegistry = {
    ...appRegistry,
    async invoke(ctx, name, input) {
      const result = await appRegistry.invoke(ctx, name, input);
      if (result.mutated) chatMutated.send(name);
      return result;
    },
  };
  const assistant = createChatControl({ ...models, persistence: store.chat, registry });
  const replying = new Set<string>();
  let quiescing = false;
  const stopReplies = async () => {
    for (const threadId of replying) await assistant.stop(threadId);
  };
  const chat: ChatControl = {
    ...assistant,
    async send(ctx, threadId, text) {
      // One that was on its way here when closing began would not be stopped.
      if (quiescing) throw new OpError("unavailable", "The HUD service is closing.");
      const first = !replying.has(threadId);
      replying.add(threadId);
      try {
        return await inFlight.track(assistant.send(ctx, threadId, text));
      } finally {
        // A second message for a busy thread is refused and must not forget the first.
        if (first) replying.delete(threadId);
      }
    },
  };

  const context: OpContext = {
    store: documents,
    pictures: store.pictures,
    link: link.control,
    settings: store.settings,
    secrets: store.secrets,
    ai: createAiControl({ ...models, store: documents, pictures: store.pictures, log }),
    chat,
    clock,
    log,
    deviceId: store.deviceId,
    paths: { data: paths.data, log: paths.log, socket: paths.socket },
    fetch: globalThis.fetch,
    emit: () => {},
  };

  // A paired headset expects to find the PC, whatever the setting says. A taken port is
  // reported by the link status, not thrown.
  if ((await readPcSettings(store.settings)).startLinkAtLaunch || (await store.devices.get())) {
    await link.start(options.link?.port);
  }

  return {
    context,
    canHandOver: options.cipher === null,
    onLinkStatus: (listener) => link.onStatus(listener),
    onMutation: chatMutated.add,
    async quiesce() {
      quiescing = true;
      await stopReplies();
    },
    async dispose() {
      await stopReplies();
      await link.stop();
      await Promise.race([inFlight.settled(), sleep(DRAIN_MS, undefined, { ref: false })]);
      // Changes already waiting for their turn.
      await withStoreLock(documents, async () => {});
      await store.close();
    },
  };
}

export function createCompanionContext(options: CompanionOptions): CreateContext {
  return async ({ paths }) => {
    const store = await openStore({
      dataDir: paths.data,
      cipher: options.cipher,
      now: Date.now,
      env: options.env ?? process.env,
    });
    try {
      return await compose(options, paths, store);
    } catch (error) {
      await store.close();
      throw error;
    }
  };
}
