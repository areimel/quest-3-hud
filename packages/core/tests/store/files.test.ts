// Pictures, settings, secrets, the paired headset and chats.
import { createHash } from "node:crypto";
import { readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { DatabaseSync } from "node:sqlite";
import { afterEach, describe, expect, it } from "vitest";
import { protocol } from "@quest3hud/schema/contract";
import { DATABASE_FILE, PICTURE_FOLDER } from "../../src/store/open.ts";
import { HS, START, jpeg, temporaryStores } from "./fixtures.ts";

const temporary = temporaryStores();
afterEach(() => temporary.cleanUp());

describe("pictures", () => {
  it("stores a JPEG privately with its hash and removes it", async () => {
    const { pictures } = await temporary.open();
    const data = jpeg(100);
    const sha256 = createHash("sha256").update(data).digest("hex");
    expect(await pictures.write("abc", data)).toEqual({ sha256, bytes: 100 });
    expect(await pictures.info("abc")).toEqual({ sha256, bytes: 100 });
    expect(await pictures.read("abc")).toEqual(data);
    expect(statSync((await pictures.path("abc"))!).mode & 0o777).toBe(0o600);
    await pictures.remove("abc");
    expect(await pictures.path("abc")).toBeNull();
    expect(await pictures.read("abc")).toBeNull();
  });

  it("refuses a wrong size, content or id", async () => {
    const dir = temporary.folder();
    const { pictures } = await temporary.open({ dataDir: dir });
    const invalid = { code: "invalid" };
    await expect(pictures.write("a", jpeg(protocol.maxPictureBytes + 1))).rejects.toMatchObject(invalid);
    await expect(pictures.write("a", new Uint8Array([1, 2, 3]))).rejects.toMatchObject(invalid);
    for (const id of ["../x", "a/b", "", ".."]) {
      await expect(pictures.write(id, jpeg())).rejects.toMatchObject(invalid);
      expect(await pictures.path(id)).toBeNull();
      await pictures.remove(id);
    }
    expect(readdirSync(join(dir, PICTURE_FOLDER))).toEqual([]);
  });
});

describe("settings and secrets", () => {
  it("round-trips JSON settings", async () => {
    const { settings } = await temporary.open();
    expect(await settings.get("port")).toBeUndefined();
    await settings.set("port", { n: 47800 });
    await settings.set("port", { n: 1 });
    expect(await settings.get("port")).toEqual({ n: 1 });
    await settings.set("port", undefined);
    expect(await settings.get("port")).toBeUndefined();
  });

  it("keeps secrets encrypted in the table and reveals them", async () => {
    const dir = temporary.folder();
    const { secrets } = await temporary.open({ dataDir: dir });
    await secrets.set("anthropic", "test-key-value");
    expect(await secrets.has("anthropic")).toBe(true);
    expect(await secrets.reveal("anthropic")).toBe("test-key-value");
    const sqlite = new DatabaseSync(join(dir, DATABASE_FILE));
    const row = sqlite.prepare("SELECT value FROM secrets").get() as { value: Uint8Array };
    expect(Buffer.from(row.value).includes("test-key-value")).toBe(false);
    sqlite.close();
    await secrets.delete("anthropic");
    expect(await secrets.has("anthropic")).toBe(false);
    expect(await secrets.reveal("anthropic")).toBeNull();
  });

  it("reads keys from the environment when the host cannot encrypt", async () => {
    const env = { OPENAI_COMPATIBLE_API_KEY: "from-env" };
    const { secrets } = await temporary.open({ cipher: null, env });
    expect(await secrets.reveal("openai-compatible")).toBe("from-env");
    expect(await secrets.has("anthropic")).toBe(false);
    await expect(secrets.set("anthropic", "x-key")).rejects.toMatchObject({ code: "unavailable" });
    await expect(secrets.delete("anthropic")).rejects.toMatchObject({ code: "unavailable" });
  });
});

describe("paired headset", () => {
  it("holds one, and gives its secret only by name", async () => {
    const { devices } = await temporary.open();
    const secret = new Uint8Array(32).fill(7);
    await devices.save({ deviceId: "hs_00000000000000bb", name: "Old", secret });
    await devices.save({ deviceId: HS, name: "Quest 3", secret });
    temporary.clock.time = START + 5;
    await devices.seen(HS, "Renamed");
    expect(await devices.get()).toEqual({
      deviceId: HS,
      name: "Renamed",
      pairedMs: START,
      lastSeenMs: START + 5,
      lastSyncMs: null,
    });
    await devices.synced(HS, START + 9);
    expect((await devices.get())?.lastSyncMs).toBe(START + 9);
    // A new pairing has not synced yet.
    await devices.save({ deviceId: HS, name: "Quest 3", secret });
    expect((await devices.get())?.lastSyncMs).toBeNull();
    expect(await devices.revealDeviceSecret(HS)).toEqual(secret);
    expect(await devices.revealDeviceSecret("hs_00000000000000bb")).toBeNull();
    await devices.remove();
    expect(await devices.get()).toBeNull();
  });
});

describe("chat", () => {
  it("persists threads and messages in order", async () => {
    const dir = temporary.folder();
    const store = await temporary.open({ dataDir: dir });
    const first = await store.chat.create();
    temporary.clock.time = START + 1;
    const second = await store.chat.create("Second");
    temporary.clock.time = START + 2;
    const question = await store.chat.append(first.id, { role: "user", text: "Hi" });
    const reply = await store.chat.append(first.id, {
      role: "assistant",
      text: "Hello",
      toolCalls: [{ toolCallId: "t1", name: "notes_list", ok: true }],
    });
    await store.chat.rename(second.id, "Renamed");
    await store.close();

    const { chat } = await temporary.open({ dataDir: dir });
    expect((await chat.threads()).map((t) => t.title)).toEqual(["New chat", "Renamed"]);
    expect((await chat.get(first.id)).messages).toEqual([question, reply]);
    await chat.delete(first.id);
    await expect(chat.get(first.id)).rejects.toMatchObject({ code: "not_found" });
    await expect(chat.append(first.id, { role: "user", text: "x" })).rejects.toMatchObject({
      code: "not_found",
    });
    expect(await chat.threads()).toHaveLength(1);
  });
});
