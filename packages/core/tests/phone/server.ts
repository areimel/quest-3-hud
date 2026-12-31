// The real Kotlin phone server (apps/android/link) as a child process, spoken to over its
// standard input and output: `READY <port>`, then one answer line for each command line.
import { execFile, spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { createInterface } from "node:readline";
import { fileURLToPath } from "node:url";
import { promisify } from "node:util";

import type { Revision } from "@quest3hud/schema/link/revisions";

const ANDROID = fileURLToPath(new URL("../../../../apps/android/", import.meta.url));
const LAUNCHER = join(ANDROID, "link/build/install/link/bin/link");
const CODE = "7K3M9QXT";
const ANSWER_MS = 5000;
const STOP_MS = 5000;
const ANSWER = /^(READY|OK|ERR|DOC|NONE) /;

export interface PhoneDocument {
  rev: Revision;
  deleted: boolean;
  body?: unknown;
}

export interface PhoneServer {
  port: number;
  code: string;
  /** A local edit on the phone; resolves with the revision it was stamped with. */
  put(id: string, body: unknown): Promise<Revision>;
  /** Undefined if the phone holds nothing under that id. */
  get(id: string): Promise<PhoneDocument | undefined>;
  align(): Promise<void>;
  stop(): Promise<void>;
}

/** `PHONE_LINK_SERVER`, or the installed distribution, which is built first if it is missing. */
async function launcher(): Promise<string> {
  const named = process.env["PHONE_LINK_SERVER"];
  if (named) return named;
  if (existsSync(LAUNCHER)) return LAUNCHER;
  const gradlew = join(ANDROID, "gradlew");
  if (!existsSync(gradlew)) throw new Error(`There is no ${gradlew}: the phone server cannot be built.`);
  await promisify(execFile)(gradlew, ["--offline", "-q", "--console=plain", ":link:installDist"], {
    cwd: ANDROID,
    maxBuffer: 16 * 1024 * 1024,
  });
  return LAUNCHER;
}

export async function startPhoneServer(): Promise<PhoneServer> {
  const command = await launcher();
  const dataDir = await mkdtemp(join(tmpdir(), "phone-link-"));
  // Its own process group, so that stopping it takes anything it started with it.
  const child = spawn(command, ["--port", "0", "--code", CODE, "--data-dir", dataDir], { detached: true });
  const stderr: string[] = [];
  createInterface({ input: child.stderr }).on("line", (line) => {
    stderr.push(line);
    if (stderr.length > 20) stderr.shift();
  });

  let waiting: { answer: (line: string) => void; fail: (error: Error) => void } | undefined;
  let gone: Error | undefined;
  const exited = new Promise<void>((resolve) => {
    const over = (why: string) => {
      gone ??= new Error(`The phone server ${why}.\n${stderr.join("\n")}`);
      waiting?.fail(gone);
      resolve();
    };
    child.on("error", (error) => over(`could not start (${error.message})`));
    child.on("close", (code, signal) => over(`exited (${code ?? signal})`));
  });
  child.stdin.on("error", () => {}); // a write after its death; `close` reports it
  createInterface({ input: child.stdout }).on("line", (line) => {
    if (ANSWER.test(line)) waiting?.answer(line);
  });

  /** The next answer line. `what` names the command without its body. */
  function answer(what: string, timeoutMs = ANSWER_MS): Promise<string> {
    return new Promise((resolve, reject) => {
      if (gone) return reject(gone);
      const timer = setTimeout(() => {
        waiting = undefined;
        reject(new Error(`The phone server did not answer ${what} within ${timeoutMs} ms.`));
      }, timeoutMs);
      const settle = () => {
        clearTimeout(timer);
        waiting = undefined;
      };
      waiting = {
        answer: (line) => (settle(), resolve(line)),
        fail: (error) => (settle(), reject(error)),
      };
    });
  }

  let queue: Promise<unknown> = Promise.resolve();
  /** One command at a time, so each answer belongs to it. */
  function ask(what: string, line: string): Promise<string> {
    const next = queue.then(() => {
      const reply = answer(what);
      child.stdin.write(`${line}\n`);
      return reply;
    });
    queue = next.catch(() => {});
    return next;
  }

  async function stop(): Promise<void> {
    child.stdin.end();
    const kill = setTimeout(() => {
      try {
        process.kill(-child.pid!, "SIGKILL");
      } catch {
        // already gone
      }
    }, STOP_MS);
    await exited;
    clearTimeout(kill);
    await rm(dataDir, { recursive: true, force: true });
  }

  let port: number;
  try {
    const ready = await answer("its start", 30_000);
    port = Number(/^READY (\d+)$/.exec(ready)?.[1]);
    if (!port) throw new Error(`The phone server began with "${ready}".`);
  } catch (error) {
    await stop();
    throw error;
  }

  return {
    port,
    code: CODE,
    async put(id, body) {
      const line = await ask(`put ${id}`, `put ${id} ${JSON.stringify(body)}`);
      const [word, answered, t, d] = line.split(" ");
      if (word !== "OK" || answered !== id || !t || d === undefined) throw new Error(`put ${id}: "${line}"`);
      return { t: Number(t), d };
    },
    async get(id) {
      const line = await ask(`get ${id}`, `get ${id}`);
      if (line === `NONE ${id}`) return undefined;
      const prefix = `DOC ${id} `;
      if (!line.startsWith(prefix)) throw new Error(`get ${id}: an unexpected answer.`);
      return JSON.parse(line.slice(prefix.length)) as PhoneDocument;
    },
    async align() {
      const line = await ask("align", "align");
      if (line !== "OK align") throw new Error(`align: "${line}"`);
    },
    stop,
  };
}
