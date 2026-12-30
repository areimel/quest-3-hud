import { describe, expect, it, vi } from "vitest";
import type { ServiceClient } from "@quest3hud/core/service/client";
import { OpError } from "@quest3hud/core/ops/errors";
import { createService, type ServiceSinks } from "../../electron/service/serviceCore";
import { MAX_INPUT_BYTES, plainInput, runOpCall } from "../../electron/service/opCall";

function fakeClient(role: "host" | "client" = "host") {
  let onClose = () => {};
  const invoke = vi.fn(async (name: string, input?: unknown) => {
    if (name === "link.status") return { output: { connected: false, headset: null }, mutated: false };
    if (name === "notes.refuse") throw new OpError("refused", "Not allowed.");
    return { output: { echo: input }, mutated: false };
  });
  const client = {
    role,
    invoke,
    describeOps: async () => [
      { name: "notes.lists", surfaces: ["desktop"] },
      { name: "notes.refuse", surfaces: ["desktop"] },
      { name: "notes.hidden", surfaces: ["cli"] },
      { name: "catalog.export", surfaces: ["desktop"] },
    ],
    onChange: () => () => {},
    onMutation: () => () => {},
    onLinkStatus: () => () => {},
    onClose: (l: () => void) => { onClose = l; return () => {}; },
    close: vi.fn(async () => {}),
  } as unknown as ServiceClient;
  return { client, invoke, drop: () => onClose() };
}

const sinks = (): ServiceSinks => ({ state: vi.fn(), changed: vi.fn(), mutated: vi.fn(), link: vi.fn() });
const make = (connect: () => Promise<ServiceClient>, canEncrypt = true) =>
  createService({ connect, canEncrypt: () => canEncrypt, sinks: sinks() });

describe("createService", () => {
  it("connects once for concurrent callers and reports role and key storage", async () => {
    const connect = vi.fn(async () => fakeClient("client").client);
    const service = make(connect);
    await Promise.all([service.client(), service.client(), service.start()]);
    expect(connect).toHaveBeenCalledTimes(1);
    expect(service.status().service).toEqual({ state: "ready", serviceRole: "client", canStoreKeys: false, reason: null });
    await vi.waitFor(() => expect(service.status().link).toEqual({ connected: false, headset: null }));
  });

  it("is unavailable with the reason, and Retry tries again", async () => {
    const connect = vi.fn<() => Promise<ServiceClient>>()
      .mockRejectedValueOnce(new Error("The database is from a newer version."))
      .mockResolvedValue(fakeClient().client);
    const service = make(connect);
    await service.start();
    expect(service.status().service).toMatchObject({ state: "unavailable", reason: "The database is from a newer version." });
    await expect(service.client()).rejects.toMatchObject({ code: "unavailable" });
    expect(connect).toHaveBeenCalledTimes(1);
    expect(await service.retry()).toMatchObject({ state: "ready", canStoreKeys: true });
  });

  it("connects again when the host goes away, and closes the client at the end", async () => {
    const first = fakeClient("client");
    const second = fakeClient("host");
    const connect = vi.fn<() => Promise<ServiceClient>>().mockResolvedValueOnce(first.client).mockResolvedValue(second.client);
    const service = make(connect);
    await service.start();
    first.drop();
    expect(await service.client()).toBe(second.client);
    await service.close();
    expect(second.client.close).toHaveBeenCalled();
    await expect(service.client()).rejects.toBeInstanceOf(OpError);
  });
});

describe("createService close", () => {
  it("cancels a connection attempt that is still waiting", async () => {
    const state = vi.fn();
    const connect = vi.fn(
      (signal: AbortSignal) =>
        new Promise<ServiceClient>((_, reject) => {
          signal.addEventListener("abort", () => reject(new OpError("unavailable", "Cancelled.")));
        }),
    );
    const service = createService({ connect, canEncrypt: () => true, sinks: { ...sinks(), state } });
    const started = service.start();
    await service.close();
    await started;
    expect(connect.mock.calls[0]![0].aborted).toBe(true);
    // Nothing is told about the failure: the windows are going away.
    expect(state.mock.calls.map(([s]) => s.state)).toEqual(["starting"]);
  });
});

describe("runOpCall", () => {
  const ready = () => {
    const fake = fakeClient();
    return { service: make(async () => fake.client), invoke: fake.invoke };
  };

  it("runs an operation the desktop offers", async () => {
    const { service } = ready();
    expect(await runOpCall(service, ["notes.lists", { a: 1, gone: undefined }, "c1"], () => {}))
      .toEqual({ ok: true, output: { echo: { a: 1 } } });
  });

  it("answers failures as typed errors and never calls unknown operations", async () => {
    const { service, invoke } = ready();
    const run = (name: unknown, input: unknown = {}, callId: unknown = "c1") => runOpCall(service, [name, input, callId], () => {});
    for (const name of ["notes.hidden", "nope.nope", 4]) {
      expect(await run(name)).toMatchObject({ ok: false, error: { code: "not_found" } });
    }
    expect(await run("notes.lists", {}, "bad id!")).toMatchObject({ ok: false, error: { code: "invalid" } });
    expect(invoke.mock.calls.every(([name]) => name === "link.status")).toBe(true);
    expect(await run("notes.refuse")).toEqual({ ok: false, error: { code: "refused", message: "Not allowed." } });
  });

  it("never lets the page name an export folder", async () => {
    const { service, invoke } = ready();
    expect(await runOpCall(service, ["catalog.export", { directory: "/tmp/x" }, "c1"], () => {}))
      .toMatchObject({ ok: false, error: { code: "not_found" } });
    expect(invoke.mock.calls.every(([name]) => name === "link.status")).toBe(true);
  });

  it("caps the input and takes plain data only", () => {
    expect(() => plainInput({ text: "x".repeat(MAX_INPUT_BYTES) })).toThrow(OpError);
    expect(() => plainInput(10n)).toThrow(OpError);
    expect(plainInput(undefined)).toEqual({});
  });
});
