import { appIpc } from "./app";
import { dataIpc } from "./data";
import { opsIpc } from "./ops";
import { settingsIpc } from "./settings";
import type { EventSpec, InvokeSpec } from "./define";

export const IPC_PARTS = { app: appIpc, data: dataIpc, ops: opsIpc, settings: settingsIpc } as const;
export const IPC = { ...appIpc, ...dataIpc, ...opsIpc, ...settingsIpc } as const;
type Ipc = typeof IPC;
type ChannelsOf<K> = { [C in keyof Ipc]: Ipc[C] extends K ? C : never }[keyof Ipc];
export type InvokeChannel = ChannelsOf<InvokeSpec<any, any>>;
export type EventChannel = ChannelsOf<EventSpec<any>>;
export type ArgsOf<C extends InvokeChannel> = Ipc[C] extends InvokeSpec<infer A, any> ? A : never;
export type ResultOf<C extends InvokeChannel> = Ipc[C] extends InvokeSpec<any, infer R> ? R : never;
export type PayloadOf<E extends EventChannel> = Ipc[E] extends EventSpec<infer P> ? P : never;
export type ChannelKind = Ipc[keyof Ipc]["kind"];
