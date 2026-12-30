// `hud dev fake-headset`: pairs, stays connected, prints each event and now and then makes a
// small edit, so that two-way sync can be seen without a headset.
import { DEFAULT_PORT } from "@quest3hud/schema/contract";
import type { NoteList } from "@quest3hud/schema/documents/notes";

import { SAMPLE_SCANS, addSampleContent } from "./fixtures.ts";
import { SimulatedHeadset } from "./headset.ts";
import type { HeadsetOptions } from "./headset.ts";

export interface FakeHeadsetOptions {
  /** The QR payload; or give an address and the code. */
  uri?: string | undefined;
  address?: string | undefined;
  port?: number | undefined;
  code?: string | undefined;
  log: (line: string) => void;
  signal?: AbortSignal | undefined;
  editIntervalMs?: number | undefined;
  headset?: HeadsetOptions | undefined;
}

const EDIT_INTERVAL_MS = 20_000;

/** A tick on a to-do line, and every third time a new scan. */
function makeEdit(headset: SimulatedHeadset, turn: number, log: (line: string) => void): void {
  const list = headset.get("notes/to-do");
  const lines = list && !list.deleted ? (list.body as NoteList).lines : [];
  const index = lines.findIndex((line) => line.isCheckbox);
  if (turn % 3 === 2 || index < 0) {
    const scan = SAMPLE_SCANS[turn % SAMPLE_SCANS.length]!;
    const id = headset.addScan(scan);
    log(`edit: saved a scan (${id})`);
  } else if (headset.tickLine("to-do", index)) {
    log("edit: ticked a line of notes/to-do");
  }
}

/** Runs until the signal aborts or the headset has to stop (for example after `unpair`). */
export async function runFakeHeadset(options: FakeHeadsetOptions): Promise<void> {
  const { uri, address, code, log, signal } = options;
  if (uri === undefined && (address === undefined || code === undefined)) {
    throw new Error("Give the pairing link, or the PC's address and the code.");
  }
  if (signal?.aborted) return;
  const headset = new SimulatedHeadset({ autoReconnect: true, ...options.headset });
  headset.onLog(log);
  headset.onChange((ids) => log(`changed: ${ids.join(", ")}`));
  addSampleContent(headset);
  if (uri !== undefined) await headset.pairWithUri(uri);
  else await headset.pairWithCode(address!, options.port ?? DEFAULT_PORT, code!);

  let turn = 0;
  let timer: NodeJS.Timeout | undefined;
  let watch: NodeJS.Timeout | undefined;
  await new Promise<void>((resolve) => {
    timer = setInterval(() => makeEdit(headset, turn++, log), options.editIntervalMs ?? EDIT_INTERVAL_MS);
    watch = setInterval(() => {
      headset.timerTick();
      if (headset.status === "stopped") resolve();
    }, 500);
    signal?.addEventListener("abort", () => resolve(), { once: true });
    if (signal?.aborted) resolve();
  });
  clearInterval(timer);
  clearInterval(watch);
  await headset.disconnect();
  log("stopped");
}
