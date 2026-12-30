import { appIpc } from "./app";
import { catalogIpc } from "./catalog";
import { dataIpc } from "./data";
import { mcpIpc } from "./mcp";
import { opsIpc } from "./ops";
import { settingsIpc } from "./settings";
import type { EventSpec, InvokeSpec } from "./define";

export const IPC_PARTS = { app: appIpc, catalog: catalogIpc, data: dataIpc, ops: opsIpc, settings: settingsIpc, mcp: mcpIpc } as const;
export const IPC = { ...appIpc, ...catalogIpc, ...dataIpc, ...opsIpc, ...settingsIpc, ...mcpIpc } as const;
type Ipc = typeof IPC;
type ChannelsOf<K> = { [C in keyof Ipc]: Ipc[C] extends K ? C : never }[keyof Ipc];
export type InvokeChannel = ChannelsOf<InvokeSpec<any, any>>;
export type EventChannel = ChannelsOf<EventSpec<any>>;
export type ArgsOf<C extends InvokeChannel> = Ipc[C] extends InvokeSpec<infer A, any> ? A : never;
export type ResultOf<C extends InvokeChannel> = Ipc[C] extends InvokeSpec<any, infer R> ? R : never;
export type PayloadOf<E extends EventChannel> = Ipc[E] extends EventSpec<infer P> ? P : never;
export type ChannelKind = Ipc[keyof Ipc]["kind"];
