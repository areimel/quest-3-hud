import { afterEach, describe, expect, it } from "vitest";
import { defaultProfile } from "@quest3hud/schema/documents/profile";
import { HS, START, temporaryStores } from "./fixtures.ts";

const temporary = temporaryStores();
afterEach(() => temporary.cleanUp());

const create = (id: string) => ({ id: `profile/${id}` as const, body: defaultProfile(id, "Mine") });
const received = (id: string, t: number) => ({ ...create(id), rev: { t, d: HS } });

describe("a deleted profile's id in other letter case (5.1)", () => {
  async function setUp() {
    const { documents } = await temporary.open();
    await documents.commit([create("Foo")]);
    await documents.commit([{ id: "profile/Foo", deleted: true }]);
    return documents;
  }

  it("cannot be created, on the PC or from the headset", async () => {
    const documents = await setUp();
    await expect(documents.commit([create("foo")])).rejects.toMatchObject({ code: "conflict" });
    const [result] = await documents.applyRemote([received("foo", START + 50)]);
    expect(result).toMatchObject({ outcome: "rejected", code: "conflict" });
    expect(Object.keys(await documents.manifest())).toEqual(["profile/Foo"]);
  });

  it("can be used again in the same spelling, and stays editable", async () => {
    const documents = await setUp();
    expect(await documents.commit([create("Foo")])).toEqual(["profile/Foo"]);
    const renamed = { ...create("Foo"), body: defaultProfile("Foo", "Renamed") };
    expect(await documents.commit([renamed])).toEqual(["profile/Foo"]);
  });
});
