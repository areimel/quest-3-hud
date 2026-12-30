// The one server on the local network that the headset talks to (protocol 2).
import type { IncomingMessage, ServerResponse } from "node:http";
import type { Socket } from "node:net";
import type { Duplex } from "node:stream";
import { DEFAULT_PORT, limits, protocol } from "@quest3hud/schema/contract";
import { NonceMemory } from "@quest3hud/schema/link/httpSign";
import { WebSocketServer } from "ws";
import type { WebSocket } from "ws";
import type {
  DocumentStore,
  LinkControl,
  LinkStatus,
  Logger,
  SettingsStore,
} from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import { readPcSettings } from "../ops/settings.ts";
import type { DeviceStore } from "../store/devices.ts";
import { localAddresses } from "./addresses.ts";
import { serveLink } from "./connection.ts";
import type { ConnectionDeps } from "./connection.ts";
import { createLinkControl } from "./control.ts";
import { serveDescriber } from "./describer.ts";
import { isForbiddenRequest, sendError } from "./http.ts";
import { createHub } from "./hub.ts";
import {
  allowFullMessages,
  createRetry,
  listenProblem,
  openListener,
  PAYLOAD_BEFORE_AUTH,
} from "./listener.ts";
import type { Listener, RetryDelays } from "./listener.ts";
import { createOfferBook } from "./offers.ts";
import { servePicture } from "./pictures.ts";
import { createQueue } from "./queue.ts";
import type { DescriberHandlers, LinkSessionDeps, LinkSyncSession, ScanPictureFiles } from "./seams.ts";

/** The settings key of the port; not one of the general settings. */
export const PORT_SETTING = "linkPort";
/** Protocol 4.1. */
const MAX_UNAUTHENTICATED = 8;

export interface LinkServerOptions<D extends DocumentStore, P extends ScanPictureFiles> {
  deviceId: string;
  appVersion: string;
  /** Shown by the headset when the `pcName` setting is empty. */
  hostName: string;
  devices: DeviceStore;
  documents: D;
  pictures: P;
  settings: SettingsStore;
  now(): number;
  log: Logger;
  createSession(deps: LinkSessionDeps<D, P>): LinkSyncSession;
  describer: DescriberHandlers;
  onPictureStored?(scanId: string): void;
  /** All IPv4 interfaces unless a test says otherwise. */
  listenHost?: string;
  /** This computer's addresses, best first. */
  listAddresses?: () => string[];
  describerDeadlineMs?: number;
  /** How often a taken port is tried again: after `first`, doubling up to `max`. */
  retryDelayMs?: RetryDelays;
}

export interface LinkServer {
  /** Listens on `port`, or the configured one. A taken port is reported by `status`, not thrown. */
  start(port?: number): Promise<void>;
  stop(): Promise<void>;
  /** The port listened on, or the one wanted when not listening. */
  port(): number;
  addresses(): string[];
  control: LinkControl;
  onStatus(listener: (status: LinkStatus) => void): () => void;
}

export function createLinkServer<D extends DocumentStore, P extends ScanPictureFiles>(
  options: LinkServerOptions<D, P>,
): LinkServer {
  const { devices, settings, log, now } = options;
  const listAddresses = options.listAddresses ?? localAddresses;
  const offers = createOfferBook(now);
  const nonces = new NonceMemory();
  const sockets = new WebSocketServer({
    noServer: true,
    perMessageDeflate: false,
    // Each listener keeps track of its own.
    clientTracking: false,
    maxPayload: PAYLOAD_BEFORE_AUTH,
  });
  const lifecycle = createQueue();
  const retry = createRetry(
    () =>
      void lifecycle(async () => {
        if (wanted && !current) await listen(wantedPort);
      }),
    options.retryDelayMs,
  );
  let current: Listener | null = null;
  /** Whether there should be a listener, and whether only pairing asked for it. */
  let wanted = false;
  let forPairing = false;
  let wantedPort = DEFAULT_PORT;
  let listenAsked = false;
  let problem: string | null = null;
  let unauthenticated = 0;

  const port = () => current?.port ?? wantedPort;
  const hub = createHub<D, P>({ ...options, listener: () => ({ port: port(), problem }) });
  const pcName = async () => (await readPcSettings(settings)).pcName || options.hostName;

  async function configuredPort(): Promise<number> {
    const stored = await settings.get(PORT_SETTING);
    return Number.isInteger(stored) && (stored as number) >= 1 && (stored as number) <= 65535
      ? (stored as number)
      : DEFAULT_PORT;
  }

  function connectionDeps(socket: Socket, webSocket: WebSocket): ConnectionDeps {
    return {
      pcId: options.deviceId,
      pcName,
      appVersion: options.appVersion,
      offers,
      log,
      async deviceSecret(deviceId) {
        return devices.revealDeviceSecret(deviceId);
      },
      welcomeAddress() {
        const found = listAddresses().slice(0, limits.maxPcAddresses);
        // At least the address this headset reached us on.
        const reached = (socket.localAddress ?? "127.0.0.1").replace(/^::ffff:/, "");
        return { addresses: found.length ? found : [reached], port: port() };
      },
      authenticated: (peer, connection, sendWelcome) =>
        hub.activate(peer, connection, () => {
          allowFullMessages(webSocket);
          sendWelcome();
        }),
      settled: () => void unauthenticated--,
    };
  }

  async function route(request: IncomingMessage, response: ServerResponse): Promise<void> {
    if (isForbiddenRequest(request)) {
      return sendError(response, 403, "forbidden", "This request is not allowed.");
    }
    const path = request.url ?? "";
    const only = (...methods: string[]) => {
      if (methods.includes(request.method ?? "")) return true;
      response.setHeader("allow", methods.join(", "));
      sendError(response, 405, "method-not-allowed", "That method is not allowed here.");
      return false;
    };
    const describer = { devices, describer: options.describer, deadlineMs: options.describerDeadlineMs };
    if (path === "/v1/models") {
      if (only("GET")) await serveDescriber(describer, "models", request, response);
      return;
    }
    if (path === "/v1/chat/completions") {
      if (only("POST")) await serveDescriber(describer, "chat", request, response);
      return;
    }
    const picture = /^\/v1\/scans\/([^/?]+)\/picture$/.exec(path);
    if (picture) {
      const deps = { ...options, nonces };
      if (only("GET", "PUT")) await servePicture(deps, picture[1] ?? "", request, response);
      return;
    }
    if (path === protocol.linkPath) {
      if (only("GET")) sendError(response, 426, "upgrade-required", "This address is a WebSocket.");
      return;
    }
    sendError(response, 404, "not-found", "There is nothing here.");
  }

  function upgrade(
    request: IncomingMessage,
    socket: Duplex,
    head: Buffer,
    adopt: (webSocket: WebSocket) => void,
  ): void {
    socket.on("error", () => {});
    const refusal = isForbiddenRequest(request)
      ? "403 Forbidden"
      : request.url !== protocol.linkPath
        ? "404 Not Found"
        : unauthenticated >= MAX_UNAUTHENTICATED
          ? "503 Service Unavailable"
          : null;
    if (refusal) {
      // Destroyed once written: a half-open socket would keep the server from closing.
      socket.end(`HTTP/1.1 ${refusal}\r\nConnection: close\r\nContent-Length: 0\r\n\r\n`, () =>
        socket.destroy(),
      );
      return;
    }
    sockets.handleUpgrade(request, socket, head, (webSocket) => {
      unauthenticated++;
      adopt(webSocket);
      serveLink(webSocket, connectionDeps(request.socket, webSocket));
    });
  }

  const bind = (at: number) =>
    openListener({ host: options.listenHost ?? "0.0.0.0", port: at, route, upgrade, log });

  function adoptListener(next: Listener): void {
    current = next;
    wantedPort = next.port;
    problem = null;
    retry.cancel();
    log.info("The link server is listening", { port: next.port });
  }

  /** A port that cannot be had is reported by `status` and tried again. */
  async function listen(at: number): Promise<void> {
    listenAsked = true;
    wantedPort = at;
    try {
      adoptListener(await bind(at));
    } catch (error) {
      problem = listenProblem(error, at);
      log.warn("The link server could not listen", { port: at });
      retry.schedule();
    }
    hub.changed();
  }

  async function shutDown(): Promise<void> {
    const closing = current;
    if (!closing) return;
    // Gone before it closes, so that nothing asks a closing server for anything.
    current = null;
    hub.disconnect();
    await closing.close();
    hub.changed();
  }

  /** Stops listening and trying to. */
  async function unwant(): Promise<void> {
    wanted = false;
    forPairing = false;
    retry.cancel();
    await shutDown();
  }

  // Until the server first listens, status should still name the port the user chose.
  void configuredPort()
    .then((stored) => {
      if (!listenAsked) wantedPort = stored;
    })
    .catch(() => {});

  const start = (at?: number) =>
    lifecycle(async () => {
      retry.cancel();
      await shutDown();
      wanted = true;
      forPairing = false;
      await listen(at ?? (await configuredPort()));
    });

  const ensure = () =>
    lifecycle(async () => {
      if (current) return;
      forPairing ||= !wanted;
      wanted = true;
      retry.cancel();
      // A port that was taken is tried again.
      await listen(problem ? wantedPort : await configuredPort());
    });

  const release = () =>
    lifecycle(async () => {
      if (!forPairing || offers.current()) return;
      if ((await devices.get()) || (await readPcSettings(settings)).startLinkAtLaunch) return;
      await unwant();
    });

  /** The new port is bound before anything is given up: on failure nothing changes. */
  const setPort = (at: number) =>
    lifecycle(async () => {
      if (current?.port === at) return settings.set(PORT_SETTING, at);
      // A server that is off stays off.
      if (!wanted) {
        await settings.set(PORT_SETTING, at);
        listenAsked = true;
        wantedPort = at;
        problem = null;
        return;
      }
      const next = await bind(at).catch((error: unknown) => {
        throw new OpError("unavailable", listenProblem(error, at));
      });
      try {
        await settings.set(PORT_SETTING, at);
      } catch (error) {
        await next.close();
        throw error;
      }
      const old = current;
      adoptListener(next);
      if (old) {
        hub.disconnect();
        await old.close();
      }
      hub.changed();
    });

  return {
    start,
    stop: () =>
      lifecycle(async () => {
        offers.cancel();
        await unwant();
      }),
    port,
    addresses: listAddresses,
    onStatus: hub.onStatus,
    control: createLinkControl({
      offers,
      hub,
      deviceId: options.deviceId,
      pcName,
      addresses: listAddresses,
      listener: { port, problem: () => problem, ensure, release, setPort },
    }),
  };
}
