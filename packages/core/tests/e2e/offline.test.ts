// Edits on both sides while the headset is away, merged when it comes back.
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Prefs } from "@quest3hud/schema/documents/prefs";
import type { Profile } from "@quest3hud/schema/documents/profile";
import { afterEach, beforeEach, describe, expect, it } from "vitest";

import { createRig, expectConverged, pair, tick, waitFor } from "./fixtures.ts";
import type { Rig } from "./fixtures.ts";

let rig: Rig;
beforeEach(() => {
  rig = createRig();
});
afterEach(() => rig.cleanUp());

describe("edits made apart", () => {
  it("merge by newest revision, and both ends become identical", async () => {
    const pc = await rig.pc();
    const headset = rig.headset();
    const oldScan = headset.addScan({ label: "cup" });
    await pair(pc, headset);
    const invoke = pc.client.invoke.bind(pc.client);
    for (const name of ["Spare", "Parts"]) await invoke("notes.createList", { name });
    await waitFor(() => headset.get("notes/spare") && headset.get("notes/parts"));
    await headset.disconnect();

    // Older edits.
    await invoke("prefs.set", { brightness: 0.4 });
    headset.editProfile("desk", (p) => (p.name = "Headset desk"));
    await invoke("catalog.update", { id: oldScan, notes: "Edited, then deleted" });
    expect(headset.deleteList("spare")).toBe(true);
    await invoke("notes.deleteList", { listId: "parts" });
    await tick();
    // Newer ones, on the same documents from the other side.
    headset.setPrefs({ brightness: 0.8 });
    await invoke("profiles.rename", { profileId: "desk", name: "PC desk" });
    headset.deleteScan(oldScan);
    await invoke("notes.addLine", { listId: "spare", text: "Kept by the PC" });
    headset.addNoteLine("parts", "Kept by the headset");
    // One-sided edits.
    await invoke("notes.addLine", { listId: "to-do", text: "Only on the PC" });
    headset.addNoteLine("bench", "Only on the headset");

    await headset.connect();
    await headset.waitForIdle();
    await waitFor(() => expectConverged(pc, headset).then(() => true));

    const at = <T>(id: string) => headset.get(id)!.body as T;
    expect(at<Prefs>("prefs").brightness).toBe(0.8);
    expect(at<Profile>("profile/desk").name).toBe("PC desk");
    expect(headset.get(`scan/${oldScan}`)!.deleted).toBe(true);
    expect((await invoke("catalog.list")).output.total).toBe(0);
    const lines = (id: string) => at<NoteList>(`notes/${id}`).lines.map((line) => line.text);
    expect(lines("spare")).toContain("Kept by the PC");
    expect(lines("parts")).toContain("Kept by the headset");
    expect(lines("to-do")).toContain("Only on the PC");
    expect(lines("bench")).toContain("Only on the headset");
  });
});
