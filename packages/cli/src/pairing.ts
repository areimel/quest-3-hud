// `hud pair` and `hud dev fake-headset`: the two things that need more than one operation.
import { setTimeout as sleep } from "node:timers/promises";

import { OpError } from "@quest3hud/core/ops/errors";
import type { PairOffer, PairStatus } from "@quest3hud/core/ops/context";
import type { ServiceClient } from "@quest3hud/core/service/client";
import type { FakeHeadsetOptions } from "@quest3hud/core/sim/demo";

import { INTERRUPTED } from "./errors.ts";
import type { Io } from "./io.ts";
import { render } from "./render.ts";

async function startPairing(client: ServiceClient): Promise<PairOffer> {
  return (await client.invoke("pair.start")).output as PairOffer;
}

/** Opens an offer and waits for the headset to take it. Returns the exit code. */
export async function pairHeadset(
  client: ServiceClient,
  io: Io,
  json: boolean,
  pollMs = 1000,
): Promise<number> {
  const offer = await startPairing(client);
  const say = json ? io.writeError : io.write;
  say(
    [
      `Link:      ${offer.uri}`,
      `Addresses: ${offer.addresses.join(", ")}`,
      `Port:      ${offer.port}`,
      `Code:      ${offer.code}`,
      `Expires:   ${new Date(offer.expiresAtMs).toLocaleTimeString()}`,
      "",
      "Scan the QR code shown by the desktop app, or type the address and code in the headset.",
      "Waiting for the headset. Ctrl-C cancels.",
      "",
    ].join("\n"),
  );

  const interrupted = new AbortController();
  const off = io.onInterrupt(() => interrupted.abort());
  try {
    for (;;) {
      await sleep(pollMs, undefined, { signal: interrupted.signal }).catch(() => {});
      if (interrupted.signal.aborted) {
        await client.invoke("pair.cancel").catch(() => {});
        return INTERRUPTED;
      }
      const status = (await client.invoke("pair.status")).output as PairStatus;
      if (status.offer === "open") continue;
      if (status.offer !== "used") {
        throw new OpError("unavailable", `Pairing did not finish: the offer is ${status.offer}.`);
      }
      io.write(json ? `${JSON.stringify(status, null, 2)}\n` : render(status));
      return 0;
    }
  } finally {
    off();
  }
}

export type FakeHeadsetTarget = Pick<FakeHeadsetOptions, "uri" | "address" | "port" | "code">;

/** With no target, asks the service for a new offer and uses its link. */
export async function fakeHeadset(
  target: FakeHeadsetTarget,
  deps: {
    io: Io;
    connect(): Promise<ServiceClient>;
    run(options: FakeHeadsetOptions): Promise<void>;
  },
): Promise<void> {
  let { uri } = target;
  if (uri === undefined && target.address === undefined && target.code === undefined) {
    const client = await deps.connect();
    try {
      uri = (await startPairing(client)).uri;
    } finally {
      await client.close();
    }
  }
  const stop = new AbortController();
  const off = deps.io.onInterrupt(() => stop.abort());
  try {
    await deps.run({
      ...target,
      uri,
      signal: stop.signal,
      log: (line) => deps.io.write(`${line}\n`),
    });
  } finally {
    off();
  }
}
