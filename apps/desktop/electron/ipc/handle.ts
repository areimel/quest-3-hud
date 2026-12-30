import { ipcMain, type IpcMainInvokeEvent } from "electron";
import { IPC, type ArgsOf, type EventChannel, type InvokeChannel, type PayloadOf, type ResultOf } from "../../shared/ipc";
import { log } from "../features/logger";
import { getWindow } from "../window";
import { IpcArgError } from "./validate";

export type Check<T> = (x: unknown, at: string) => T;            // throws IpcArgError

function assertKind(channel: string, kind: "invoke" | "event"): void {
  const spec = (IPC as Record<string, { kind: string } | undefined>)[channel];
  if (!spec || spec.kind !== kind) throw new Error(`Not a ${kind} channel: ${channel}`);
}

/** Only the main window's top frame may call a handler; a subframe or another page is refused. */
function assertSender(e: IpcMainInvokeEvent, channel: string): void {
  const win = getWindow();
  if (!win || e.sender !== win.webContents || e.senderFrame !== win.webContents.mainFrame) {
    throw new Error(`Refused ${channel}: untrusted sender`);
  }
}

/** Errors cross IPC as plain Error(message). */
function plain(channel: string, e: unknown): Error {
  const message = e instanceof Error ? e.message : String(e);
  log[e instanceof IpcArgError ? "warn" : "error"]("ipc", `${channel}: ${message}`);
  return new Error(message);
}

/** Checks the channel kind and the sender, validates the arguments, logs and re-throws as Error(message). */
export function handle<C extends InvokeChannel>(
  channel: C, validate: (args: unknown[]) => ArgsOf<C>, fn: (...args: ArgsOf<C>) => ResultOf<C> | Promise<ResultOf<C>>): void {
  assertKind(channel, "invoke");
  ipcMain.handle(channel, async (e, ...args: unknown[]) => {
    try {
      assertSender(e, channel);
      return await fn(...validate(args));
    } catch (err) {
      throw plain(channel, err);
    }
  });
}

type Payload<E extends EventChannel> = PayloadOf<E> extends void ? [] : [PayloadOf<E>];

/** Pushes an event to the window, if there is one. */
export function emit<E extends EventChannel>(event: E, ...payload: Payload<E>): void {
  assertKind(event, "event");
  const contents = getWindow()?.webContents;
  if (contents && !contents.isDestroyed()) contents.send(event, ...payload);
}
