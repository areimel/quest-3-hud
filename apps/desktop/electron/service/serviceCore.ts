// Holds the one client of the companion service: joins or hosts it, follows it, and joins again
// when it goes away. No electron import, so tests can run it with a fake client.
import type { ChangeEvent, LinkStatus } from "@quest3hud/core/ops/context";
import { OpError } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";
import type { ServiceClient } from "@quest3hud/core/service/client";
import type { OpsStatus, ServiceState } from "../../shared/ipc/ops";

export interface ServiceSinks {
  state(state: ServiceState): void;
  changed(event: ChangeEvent): void;
  mutated(name: string): void;
  link(status: LinkStatus): void;
}

export interface ServiceOptions {
  /** The signal aborts when the app closes. */
  connect(signal: AbortSignal): Promise<ServiceClient>;
  /** Whether this process can encrypt AI keys. */
  canEncrypt(): boolean;
  sinks: ServiceSinks;
}

export function createService({ connect, canEncrypt, sinks }: ServiceOptions) {
  let state: ServiceState = { state: "starting", serviceRole: null, canStoreKeys: false, reason: null };
  let link: LinkStatus | null = null;
  let connecting: Promise<ServiceClient> | null = null;
  let operations: Promise<OpDescription[]> | null = null;
  const closing = new AbortController();
  let closed = false;

  function publish(next: ServiceState): void {
    state = next;
    sinks.state(next);
  }

  function setLink(status: LinkStatus): void {
    link = status;
    sinks.link(status);
  }

  /** `link.status` is asked for rather than waited for: the host only pushes changes. */
  function refreshLink(client: ServiceClient): void {
    client.invoke("link.status").then(({ output }) => setLink(output as LinkStatus), () => {});   // ids are plain strings there
  }

  function follow(client: ServiceClient): void {
    client.onChange(sinks.changed);
    client.onLinkStatus(setLink);
    client.onMutation((name) => {
      sinks.mutated(name);
      if (name.startsWith("pair.") || name.startsWith("link.")) refreshLink(client);
    });
    client.onClose(() => {
      if (closed) return;
      connecting = operations = link = null;
      void start();
    });
    refreshLink(client);
  }

  function attempt(): Promise<ServiceClient> {
    publish({ state: "starting", serviceRole: null, canStoreKeys: false, reason: null });
    return connect(closing.signal).then(
      async (client) => {
        if (closed) {
          await client.close();
          throw new OpError("unavailable", "The app is closing.");
        }
        follow(client);
        const canStoreKeys = client.role === "host" && canEncrypt();
        publish({ state: "ready", serviceRole: client.role, canStoreKeys, reason: null });
        return client;
      },
      (error: unknown) => {
        if (closed) throw new OpError("unavailable", "The app is closing.");
        const reason = error instanceof Error ? error.message : String(error);
        publish({ state: "unavailable", serviceRole: null, canStoreKeys: false, reason });
        throw new OpError("unavailable", `Service unavailable: ${reason}`);
      },
    );
  }

  /** The client, waiting for a connection in progress. Rejects with OpError while unavailable. */
  function client(): Promise<ServiceClient> {
    if (closed) return Promise.reject(new OpError("unavailable", "The app is closing."));
    if (!connecting) {
      connecting = attempt();
      connecting.catch(() => {});   // callers see the failure; nobody has to
    }
    return connecting;
  }

  async function start(): Promise<void> {
    await client().catch(() => {});
  }

  return {
    client,
    start,
    async retry(): Promise<ServiceState> {
      if (state.state === "unavailable") connecting = null;
      await start();
      return state;
    },
    status: (): OpsStatus => ({ service: state, link }),
    /** The operations the desktop surface offers. */
    async operations(): Promise<OpDescription[]> {
      const current = await client();
      operations ??= current.describeOps().then((all) => all.filter((op) => op.surfaces.includes("desktop")));
      return operations.catch((error: unknown) => {
        operations = null;
        throw error;
      });
    },
    async close(): Promise<void> {
      closed = true;
      // An attempt still waiting on a host gives up; a host being made here is still closed.
      closing.abort();
      const current = await connecting?.catch(() => null);
      await current?.close();
    },
  };
}

export type Service = ReturnType<typeof createService>;
