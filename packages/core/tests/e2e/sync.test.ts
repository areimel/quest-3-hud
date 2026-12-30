// Documents both ways over a live link, through the operations and the simulated wearer.
import { createHash } from "node:crypto";
import { readFile } from "node:fs/promises";

import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Scan } from "@quest3hud/schema/documents/scan";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import type { ChangeEvent } from "../../src/ops/context.ts";
import { RED_JPEG, SAMPLE_NOTE_LINES, addSampleContent } from "../../src/sim/fixtures.ts";
import { SimulatedHeadset } from "../../src/sim/headset.ts";
import { createRig, expectConverged, pair, waitFor } from "./fixtures.ts";
import type { Rig } from "./fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

const body = <T>(headset: SimulatedHeadset, id: string) => headset.get(id)?.body as T | undefined;
const sha = (data: Uint8Array) => createHash("sha256").update(data).digest("hex");

describe("the headset's content", () => {
  it("reaches the PC, pictures included", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    addSampleContent(headset);
    headset.editProfile("desk", (profile) => (profile.name = "Headset desk"));
    await pair(pc, headset);

    const bench = (await pc.client.invoke("notes.get", { listId: "bench" })).output;
    expect(bench.lines.map((line) => line.text)).toEqual(expect.arrayContaining([...SAMPLE_NOTE_LINES]));
    const profiles = (await pc.client.invoke("profiles.list")).output.profiles;
    expect(profiles.map((p) => p.name)).toContain("Headset desk");

    const { scans } = (await pc.client.invoke("catalog.list")).output;
    expect(scans).toHaveLength(2);
    const scissors = scans.find((scan) => scan.label === "scissors")!;
    const path = await waitFor(
      async () => (await pc.client.invoke("catalog.picture", { id: scissors.id })).output.path,
    );
    expect(sha(await readFile(path))).toBe(sha(RED_JPEG));
    await waitFor(() => expectConverged(pc, headset).then(() => true));
  });
});

describe("edits on the PC", () => {
  it("arrive at the headset, the timer in the headset's own time", async () => {
    const SKEW = -5 * 60_000;
    const pc = await rig.pc();
    const headset = rig.headset({ clockSkewMs: SKEW });
    const scanId = headset.addScan({ label: "cup" });
    await pair(pc, headset);

    await pc.client.invoke("notes.addLine", { listId: "to-do", text: "From the PC" });
    await pc.client.invoke("profiles.rename", { profileId: "desk", name: "PC desk" });
    await pc.client.invoke("prefs.set", { brightness: 0.5 });
    await pc.client.invoke("catalog.update", { id: scanId, notes: "Top shelf", tags: ["kitchen"] });
    const before = Date.now();
    await pc.client.invoke("timer.setCountdown", { duration: "10m" });
    await pc.client.invoke("timer.start");

    await waitFor(() => body<Timer>(headset, "timer")?.running);
    await waitFor(() =>
      body<NoteList>(headset, "notes/to-do")!.lines.some((line) => line.text === "From the PC"),
    );
    await waitFor(() => body<Profile>(headset, "profile/desk")!.name === "PC desk");
    await waitFor(() => body<Prefs>(headset, "prefs")!.brightness === 0.5);
    await waitFor(() => body<Scan>(headset, `scan/${scanId}`)!.notes === "Top shelf");
    expect(body<Scan>(headset, `scan/${scanId}`)!.tags).toEqual(["kitchen"]);

    // Started "now" by the headset's clock, five minutes behind the PC's.
    const { anchorUtcMs } = body<Timer>(headset, "timer")!;
    expect(Math.abs(anchorUtcMs - (before + SKEW))).toBeLessThan(2000);
    const stored = (await pc.client.invoke("timer.get")).output.timer;
    expect(Math.abs(stored.anchorUtcMs - before)).toBeLessThan(2000);
  });
});

describe("edits on the headset", () => {
  it("arrive at the PC and are announced", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    await pair(pc, headset);
    const changes: ChangeEvent[] = [];
    pc.client.onChange((change) => changes.push(change));
    const announced = (id: string) =>
      waitFor(() => changes.some((c) => c.origin === "remote" && c.ids.includes(id as never)));

    headset.addNoteLine("bench", "Solder");
    headset.tickLine("bench", body<NoteList>(headset, "notes/bench")!.lines.length - 1);
    await waitFor(async () =>
      (await pc.client.invoke("notes.get", { listId: "bench" })).output.lines.some(
        (line) => line.text === "Solder" && line.done,
      ),
    );
    await announced("notes/bench");

    const scanId = headset.addScan({ label: "scissors", jpeg: RED_JPEG });
    await announced(`scan/${scanId}`);
    const path = await waitFor(
      async () => (await pc.client.invoke("catalog.picture", { id: scanId })).output.path,
    );
    // The picture's arrival is announced too, after the scan itself.
    await waitFor(() => changes.filter((c) => c.ids.includes(`scan/${scanId}`)).length === 2);

    changes.length = 0;
    headset.deleteScan(scanId);
    await announced(`scan/${scanId}`);
    await waitFor(async () => (await pc.client.invoke("catalog.list")).output.total === 0);
    await expect(readFile(path)).rejects.toThrow();
  });
});

/** Sends a delete the headset's own screens would not offer. */
class ForcefulHeadset extends SimulatedHeadset {
  forceDelete(id: string): void {
    if (this.state.remove(id)) this.publish([id]);
  }
}

describe("a delete the PC refuses", () => {
  it("of an edited shipped profile is answered with the PC's copy", async () => {
    const pc = await rig.pc();
    const headset = new ForcefulHeadset();
    await pair(pc, headset);
    headset.editProfile("desk", (profile) => (profile.name = "My desk"));
    await waitFor(async () =>
      (await pc.client.invoke("profiles.get", { profileId: "desk" })).output.profile.name === "My desk",
    );
    headset.forceDelete("profile/desk");
    await waitFor(() => body<Profile>(headset, "profile/desk")?.name === "My desk");
    expect(headset.get("profile/desk")!.deleted).toBe(false);
    await waitFor(() => expectConverged(pc, headset).then(() => true));
    await headset.disconnect();
  });

  it("of the last note list is answered with the PC's copy", async () => {
    const pc = await rig.pc();
    const headset = new ForcefulHeadset();
    await pair(pc, headset);
    expect(headset.deleteList("bench")).toBe(true);
    await waitFor(async () => (await pc.client.invoke("notes.lists")).output.lists.length === 1);
    headset.forceDelete("notes/to-do");
    await waitFor(() => headset.get("notes/to-do")!.deleted === false);
    expect((await pc.client.invoke("notes.lists")).output.lists.map((l) => l.id)).toEqual(["to-do"]);
    await waitFor(() => expectConverged(pc, headset).then(() => true));
    await headset.disconnect();
  });
});

describe("a document the headset refuses", () => {
  it("is listed in the link status", async () => {
    // The headset's clock falls back an hour after linking, so the PC's revisions look future.
    let fallen = 0;
    const pc = await rig.pc();
    const headset = rig.headset({ now: () => Date.now() - fallen, pingIntervalMs: 60_000 });
    await pair(pc, headset);
    fallen = 3_600_000;
    await pc.client.invoke("notes.addLine", { listId: "bench", text: "Too late" });
    const rejected = await waitFor(async () => {
      const list = (await pc.client.invoke("link.status")).output.rejected;
      return list.length ? list : null;
    });
    expect(rejected).toEqual([{ id: "notes/bench", code: "invalid", message: expect.any(String) }]);
  });
});

describe("two programs on one host", () => {
  it("hear of each other's changes", async () => {
    const pc = await rig.pc();
    const other = await rig.client();
    const heard: string[] = [];
    const changed: string[] = [];
    other.onMutation((name) => heard.push(name));
    other.onChange((change) => changed.push(...change.ids));
    // A round trip, so that the host has taken on the new listener.
    await other.invoke("settings.get");

    await pc.client.invoke("notes.addLine", { listId: "bench", text: "Shared" });
    await pc.client.invoke("settings.set", { appearance: "dark" });
    await waitFor(() => heard.includes("settings.set"));
    expect(heard).toEqual(["notes.addLine", "settings.set"]);
    expect(changed).toEqual(["notes/bench"]);
  });
});
