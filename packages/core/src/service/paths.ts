// Where the service keeps its socket, lock, data and log. Pure: everything comes from `system`.
import { homedir, tmpdir } from "node:os";
import { posix } from "node:path";

export interface ServicePaths {
  data: string;
  log: string;
  /** The folder of the socket. Must be private to the user. */
  runtime: string;
  socket: string;
  /** Held by the host. In the data folder, so there is one host per database. */
  lock: string;
  /** Written by the host: the socket it listens on, for a process with another environment. */
  hostFile: string;
}

export interface SystemInfo {
  env: Record<string, string | undefined>;
  platform: NodeJS.Platform;
  home: string;
  tmp: string;
  uid: number;
}

export function currentSystem(): SystemInfo {
  return {
    env: process.env,
    platform: process.platform,
    home: homedir(),
    tmp: tmpdir(),
    uid: process.getuid?.() ?? 0,
  };
}

/** The longest path a Unix socket takes on Linux; macOS allows 103. */
const maxSocketPath = 107;

/** `HUD_HOME` moves everything under one folder, for tests and the simulated headset. */
export function resolvePaths(system: SystemInfo = currentSystem()): ServicePaths {
  const { env, platform, home, tmp, uid } = system;
  if (platform === "win32") {
    // Windows will use a named pipe (\\.\pipe\quest3hud-<user>) as `socket`, with data under
    // %LOCALAPPDATA%. Not implemented.
    throw new Error("The HUD service does not run on Windows yet.");
  }
  // The XDG rules say to ignore relative values.
  const xdg = (name: string) => (env[name]?.startsWith("/") ? env[name] : undefined);
  const override = env["HUD_HOME"] ? posix.resolve(env["HUD_HOME"]) : undefined;
  // macOS will need ~/Library/Application Support here.
  const data = override
    ? posix.join(override, "data")
    : posix.join(xdg("XDG_DATA_HOME") ?? posix.join(home, ".local/share"), "quest3hud");
  const session = xdg("XDG_RUNTIME_DIR");
  const runtime = override
    ? posix.join(override, "run")
    : session
      ? posix.join(session, "quest3hud")
      : posix.join(tmp, `quest3hud-${uid}`);
  const socket = posix.join(runtime, "service.sock");
  if (Buffer.byteLength(socket) > maxSocketPath) {
    throw new Error(`The socket path is too long for the system: ${socket}`);
  }
  return {
    data,
    log: posix.join(data, "service.log"),
    runtime,
    socket,
    lock: posix.join(data, "host.lock"),
    hostFile: posix.join(data, "host.json"),
  };
}
