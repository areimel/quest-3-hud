// The one server on the local network that the headset talks to (protocol 2).
import { createServer } from "node:http";
import type { IncomingMessage, Server, ServerResponse } from "node:http";
import type { AddressInfo, Socket } from "node:net";
import type { Duplex } from "node:stream";
import { CLOSE_CODES, DEFAULT_PORT, limits, protocol } from "@quest3hud/schema/contract";
import { NonceMemory } from "@quest3hud/schema/link/httpSign";
import { WebSocketServer } from "ws";
import type {
  DocumentStore,
  LinkControl,
  LinkStatus,
  Logger,
  SettingsStore,
} from "../ops/context.ts";
import { readPcSettings } from "../ops/settings.ts";
import type { DeviceStore } from "../store/devices.ts";
import { localAddresses } from "./addresses.ts";
import { serveLink } from "./connection.ts";
import type { ConnectionDeps } from "./connection.ts";
import { createLinkControl } from "./control.ts";
import { serveDescriber } from "./describer.ts";
import { isAllowedRemote, isForbiddenRequest, sendError } from "./http.ts";
import { createHub } from "./hub.ts";
import { createOfferBook } from "./offers.ts";
import { servePicture } from "./pictures.ts";
import { createQueue } from "./queue.ts";
import type { DescriberHandlers, LinkSessionDeps, LinkSyncSession, ScanPictureFiles } from "./seams.ts";

/** The settings key of the port; not one of the general settings. */
export const PORT_SETTING = "linkPort";
/** Protocol 4.1. */
const MAX_UNAUTHENTICATED = 8;
const MAX_CONNECTIONS = 64;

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

function listenProblem(error: NodeJS.ErrnoException, port: number): string {
  if (error.code === "EADDRINUSE") return `Port ${port} is in use by another program.`;
  if (error.code === "EACCES") return `This computer does not allow the app to use port ${port}.`;
  return `The app could not listen on port ${port}.`;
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
    // Above the protocol's limit, so that a long message gets `too-large` rather than a bare close.
    maxPayload: 2 * protocol.maxMessageBytes,
  });
  const lifecycle = createQueue();
  let server: Server | null = null;
  let wantedPort = DEFAULT_PORT;
  let listenAsked = false;
  let problem: string | null = null;
  let unauthenticated = 0;

  const port = () => (server ? (server.address() as AddressInfo).port : wantedPort);
  const hub = createHub<D, P>({ ...options, listener: () => ({ port: port(), problem }) });
  const pcName = async () => (await readPcSettings(settings)).pcName || options.hostName;

  async function configuredPort(): Promise<number> {
    const stored = await settings.get(PORT_SETTING);
    return Number.isInteger(stored) && (stored as number) >= 1 && (stored as number) <= 65535
      ? (stored as number)
      : DEFAULT_PORT;
  }

  function connectionDeps(socket: Socket): ConnectionDeps {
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
      authenticated: hub.activate,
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

  function upgrade(request: IncomingMessage, socket: Duplex, head: Buffer): void {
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
      serveLink(webSocket, connectionDeps(request.socket));
    });
  }

  function listen(wanted: number): Promise<void> {
    listenAsked = true;
    wantedPort = wanted;
    problem = null;
    const next = createServer({ maxHeaderSize: 8192 }, (request, response) => {
      route(request, response).catch((error: unknown) => {
        log.error("A request from the network failed", {
          error: error instanceof Error ? error.name : "unknown",
        });
        sendError(response, 500, "internal", "Something went wrong on the PC.");
      });
    });
    next.maxConnections = MAX_CONNECTIONS;
    next.headersTimeout = 10_000;
    next.requestTimeout = 30_000;
    next.on("connection", (socket) => {
      if (!isAllowedRemote(socket.remoteAddress)) socket.destroy();
    });
    next.on("upgrade", upgrade);
    return new Promise((resolve) => {
      next.once("error", (error: NodeJS.ErrnoException) => {
        problem = listenProblem(error, wanted);
        log.warn("The link server could not listen", { port: wanted });
        hub.changed();
        resolve();
      });
      next.listen(wanted, options.listenHost ?? "0.0.0.0", () => {
        next.removeAllListeners("error");
        next.on("error", () => log.warn("The link server reported an error"));
        server = next;
        log.info("The link server is listening", { port: port() });
        hub.changed();
        resolve();
      });
    });
  }

  async function close(): Promise<void> {
    const closing = server;
    if (!closing) return;
    hub.disconnect();
    for (const webSocket of sockets.clients) webSocket.close(CLOSE_CODES.normal);
    const done = new Promise<void>((resolve) => closing.close(() => resolve()));
    closing.closeAllConnections();
    // An upgraded socket is no longer the HTTP server's to close.
    const drop = setTimeout(() => {
      for (const webSocket of sockets.clients) webSocket.terminate();
    }, 500);
    await done;
    clearTimeout(drop);
    server = null;
    hub.changed();
  }

  // Until the server first listens, status should still name the port the user chose.
  void configuredPort()
    .then((stored) => {
      if (!listenAsked) wantedPort = stored;
    })
    .catch(() => {});

  const start = (wanted?: number) =>
    lifecycle(async () => {
      await close();
      await listen(wanted ?? (await configuredPort()));
    });

  return {
    start,
    stop: () =>
      lifecycle(async () => {
        offers.cancel();
        await close();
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
      listener: {
        port,
        problem: () => problem,
        ensure: async () => {
          if (!server) await start(problem ? wantedPort : undefined); // retry a port that was taken
        },
        async setPort(wanted) {
          await settings.set(PORT_SETTING, wanted);
          // A server that was never started stays off.
          if (server || problem) await start(wanted);
          else {
            listenAsked = true;
            wantedPort = wanted;
          }
        },
      },
    }),
  };
}
