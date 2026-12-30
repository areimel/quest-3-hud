// Which of this computer's IPv4 addresses the headset is told about (protocol 3.2).
import { readFileSync } from "node:fs";
import { networkInterfaces } from "node:os";
import type { NetworkInterfaceInfo } from "node:os";
import { isLocalHost } from "@quest3hud/schema/link/pairUri";

export type Interfaces = NodeJS.Dict<NetworkInterfaceInfo[]>;

/** Container and virtual machine bridges, which the headset cannot reach. */
const BRIDGES = /^(docker|br-|veth|virbr)/;

/** 192.168/16 first, then 10/8, then 172.16/12, then the rest. */
function rank(address: string): number {
  if (address.startsWith("192.168.")) return 0;
  if (address.startsWith("10.")) return 1;
  return /^172\.(1[6-9]|2\d|3[01])\./.test(address) ? 2 : 3;
}

/** The interface of the default route, from the Linux routing table; undefined elsewhere. */
export function defaultRouteInterface(): string | undefined {
  try {
    const rows = readFileSync("/proc/net/route", "ascii").split("\n").slice(1);
    return rows.map((row) => row.split("\t")).find((fields) => fields[1] === "00000000")?.[0];
  } catch {
    return undefined;
  }
}

/**
 * Best first. The protocol's address ranges decide the order; the default route's interface
 * goes first within a range. Link-local is offered only when nothing else is. Internal (loopback)
 * interfaces are left out, so that an offline computer has no address; a caller that serves a
 * headset on the same computer asks for them, and then gets them when there is nothing else.
 */
export function localAddresses(
  interfaces: Interfaces = networkInterfaces(),
  preferred: string | undefined = defaultRouteInterface(),
  { includeInternal = false }: { includeInternal?: boolean } = {},
): string[] {
  const usable = Object.entries(interfaces).flatMap(([name, entries]) =>
    BRIDGES.test(name)
      ? []
      : (entries ?? [])
          .filter((entry) => entry.family === "IPv4" && isLocalHost(entry.address))
          .map((entry) => ({ name, address: entry.address, internal: entry.internal })),
  );
  const external = usable.filter((entry) => !entry.internal);
  const routable = external.filter((entry) => !entry.address.startsWith("169.254."));
  const fallback = external.length || !includeInternal ? external : usable;
  const chosen = routable.length ? routable : fallback;
  const weight = (entry: (typeof chosen)[number]) =>
    rank(entry.address) * 2 + (entry.name === preferred ? 0 : 1);
  return [...new Set(chosen.sort((a, b) => weight(a) - weight(b)).map((entry) => entry.address))];
}
