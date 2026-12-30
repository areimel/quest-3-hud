// Every destructive operation: what `confirm` says it will destroy, and that an approval only
// works while that is still so.
import { defaultDocuments } from "@quest3hud/schema/documents/kinds";
import { defaultProfile } from "@quest3hud/schema/documents/profile";
import { describe, expect, it, vi } from "vitest";
import { StateChangedError } from "../../src/ops/confirmation.ts";
import type { DocumentId, OpContext } from "../../src/ops/context.ts";
import { allOps, confirm, invoke } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";

const scan = {
  id: "scan1",
  savedUtcMs: 1,
  label: "mug",
  confidence: 0.9,
  distanceMetres: 1,
  description: { name: "Blue mug", category: "Kitchen", summary: "", details: [] },
  notes: "",
  tags: [],
};

async function setup() {
  const seed = Object.fromEntries(defaultDocuments().map(({ id, body }) => [id, body]));
  const headset = { current: { deviceId: "q3_1", name: "Quest" } };
  const thread = { id: "t1", title: "Shopping", createdMs: 1, updatedMs: 1 };
  const messages: { id: string; role: "user"; text: string; createdMs: number }[] = [];
  const forget = vi.fn(async () => {});
  const remove = vi.fn(async () => {});
  const base = createTestContext();
  const ctx = createTestContext({
    documents: {
      ...seed,
      "profile/mine": defaultProfile("mine", "My Desk"),
      "profile/desk": { ...defaultProfile("desk", "Desk"), themeId: "phosphor" },
      "scan/scan1": scan,
    } as Partial<Record<DocumentId, unknown>>,
    overrides: {
      link: {
        ...base.link,
        forget,
        pairingStatus: async () => ({ offer: "none", expiresAtMs: null, headset: headset.current }),
      },
      chat: { ...base.chat, get: async () => ({ thread, messages }), delete: remove },
    },
  });
  await ctx.secrets.set("anthropic", "sk-secret");
  await invoke(ctx, "notes.toggleLine", { listId: "to-do", index: 0 });
  await invoke(ctx, "profiles.addWidget", { profileId: "mine", section: "TopLeft", widget: "clock" });
  const layout = async () =>
    (await invoke(ctx, "profiles.get", { profileId: "mine" })).output.profile.groups;
  const [group] = await layout();
  return { ctx, headset, messages, forget, remove, layout, groupId: group!.id };
}

type Rig = Awaited<ReturnType<typeof setup>>;

const edit = (ctx: OpContext, name: string, input: object) => invoke(ctx, name, input);
const stored = async (ctx: OpContext, id: DocumentId) => (await ctx.store.get(id))?.body;

interface Case {
  input(rig: Rig): object;
  target: RegExp;
  /** The canonical fields the approved call must run with. */
  pinned?: object;
  /** Changes what was approved. */
  change(rig: Rig): Promise<unknown>;
  /** What must survive a refusal. */
  survives(rig: Rig): Promise<unknown>;
}

const cases: Record<string, Case> = {
  "notes.deleteList": {
    input: () => ({ listId: "TO-DO" }),
    target: /^the list "To-do" \(to-do\), 3 lines$/,
    pinned: { listId: "to-do" },
    change: ({ ctx }) => edit(ctx, "notes.addLine", { listId: "to-do", text: "new" }),
    survives: ({ ctx }) => stored(ctx, "notes/to-do"),
  },
  "notes.removeLine": {
    input: () => ({ listId: "To-Do", index: 1 }),
    target: /^line 2 of the list "To-do" \(to-do\): ".+"$/,
    pinned: { listId: "to-do", index: 1 },
    change: ({ ctx }) => edit(ctx, "notes.addLine", { listId: "to-do", text: "new", index: 0 }),
    survives: ({ ctx }) => stored(ctx, "notes/to-do"),
  },
  "notes.clearDone": {
    input: () => ({ listId: "to-do" }),
    target: /ticked lines? from the list "To-do" \(to-do\)/,
    pinned: { listId: "to-do" },
    change: ({ ctx }) => edit(ctx, "notes.addLine", { listId: "to-do", text: "new" }),
    survives: ({ ctx }) => stored(ctx, "notes/to-do"),
  },
  "profiles.delete": {
    input: () => ({ profileId: "my desk" }),
    target: /^the profile "My Desk" \(mine\)$/,
    pinned: { profileId: "mine" },
    change: ({ ctx }) => edit(ctx, "profiles.setTheme", { profileId: "mine", themeId: "phosphor" }),
    survives: ({ ctx }) => stored(ctx, "profile/mine"),
  },
  "profiles.reset": {
    input: () => ({ profileId: "DESK" }),
    target: /^the profile "Desk" \(desk\)$/,
    pinned: { profileId: "desk" },
    change: ({ ctx }) => edit(ctx, "profiles.rename", { profileId: "desk", name: "Mine now" }),
    survives: ({ ctx }) => stored(ctx, "profile/desk"),
  },
  "profiles.removeWidget": {
    input: ({ groupId }) => ({ profileId: "My Desk", groupId, index: 0 }),
    target: /^the Clock widget in TopLeft \(group .+\) of the profile "My Desk" \(mine\)$/i,
    pinned: { profileId: "mine", index: 0 },
    change: ({ ctx, groupId }) => edit(ctx, "profiles.moveGroup", { profileId: "mine", groupId, section: "TopRight" }),
    survives: ({ layout }) => layout(),
  },
  "profiles.removeGroup": {
    input: ({ groupId }) => ({ profileId: "my desk", groupId }),
    target: /^the group in TopLeft with Clock \(group .+\) of the profile "My Desk" \(mine\)$/i,
    pinned: { profileId: "mine" },
    change: ({ ctx, groupId }) => edit(ctx, "profiles.moveGroup", { profileId: "mine", groupId, section: "TopRight" }),
    survives: ({ layout }) => layout(),
  },
  "catalog.delete": {
    input: () => ({ id: "scan1" }),
    target: /^the scan "Blue mug" \(scan1\)$/,
    change: ({ ctx }) => edit(ctx, "catalog.addTag", { id: "scan1", tag: "keep" }),
    survives: ({ ctx }) => stored(ctx, "scan/scan1"),
  },
  "pair.forget": {
    input: () => ({}),
    target: /^the headset "Quest" \(q3_1\)$/,
    change: async ({ headset }) => void (headset.current = { deviceId: "q3_2", name: "Quest" }),
    survives: async ({ forget }) => forget.mock.calls.length,
  },
  "ai.removeKey": {
    input: () => ({ provider: "anthropic" }),
    target: /^the stored API key for Anthropic/,
    change: ({ ctx }) => ctx.secrets.delete("anthropic"),
    survives: ({ ctx }) => ctx.secrets.has("anthropic"),
  },
  "chat.delete": {
    input: () => ({ threadId: "t1" }),
    target: /^the chat "Shopping" \(t1\)$/,
    change: async ({ messages }) => void messages.push({ id: "m", role: "user", text: "hi", createdMs: 2 }),
    survives: async ({ remove }) => remove.mock.calls.length,
  },
};

it("has a case for every destructive operation", () => {
  const destructive = allOps.filter((op) => op.destructive).map((op) => op.name);
  expect(Object.keys(cases).sort()).toEqual(destructive.sort());
});

describe.each(Object.entries(cases))("%s", (name, each) => {
  it("names its target, pins ids, changes nothing, and runs when nothing moved", async () => {
    const rig = await setup();
    const before = await each.survives(rig);
    const asked = await confirm(rig.ctx, name, each.input(rig));
    expect(asked.target).toMatch(each.target);
    expect(asked.input).toMatchObject(each.pinned ?? {});
    expect(await each.survives(rig)).toEqual(before);
    await invoke({ ...rig.ctx, approved: asked.fingerprint }, name, asked.input);
    expect(await each.survives(rig)).not.toEqual(before);
  });

  it("is refused when that changed after it was asked", async () => {
    const rig = await setup();
    const asked = await confirm(rig.ctx, name, each.input(rig));
    await each.change(rig);
    const changed = await each.survives(rig);
    await expect(invoke({ ...rig.ctx, approved: asked.fingerprint }, name, asked.input)).rejects.toBeInstanceOf(
      StateChangedError,
    );
    expect(await each.survives(rig)).toEqual(changed);
  });
});

describe("approval", () => {
  it("is refused when the target is gone, even if its name now means another list", async () => {
    const { ctx } = await setup();
    const asked = await confirm(ctx, "notes.deleteList", { listId: "Bench" });
    await invoke(ctx, "notes.renameList", { listId: "bench", name: "Old" });
    await invoke(ctx, "notes.renameList", { listId: "to-do", name: "Bench" });
    await expect(invoke({ ...ctx, approved: asked.fingerprint }, "notes.deleteList", asked.input)).rejects.toBeInstanceOf(
      StateChangedError,
    );
    expect((await invoke(ctx, "notes.lists")).output.lists).toHaveLength(2);
  });

  it("never asks about what the operation would refuse", async () => {
    const { ctx } = await setup();
    await expect(confirm(ctx, "profiles.delete", { profileId: "desk" })).rejects.toMatchObject({ code: "refused" });
    await expect(confirm(ctx, "profiles.reset", { profileId: "mine" })).rejects.toMatchObject({ code: "refused" });
    await expect(confirm(ctx, "profiles.removeGroup", { profileId: "mine", groupId: "no" })).rejects.toMatchObject({
      code: "refused",
    });
    await expect(confirm(ctx, "notes.removeLine", { listId: "to-do", index: 99 })).rejects.toMatchObject({
      code: "not_found",
    });
  });
});
