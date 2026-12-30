import { mkdtemp, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { afterAll, beforeAll, describe, expect, it, vi } from "vitest";
import { servePicture } from "../electron/features/scanPicture";
import { scanIdFromPath, scanPictureUrl } from "../shared/scanPicture";

const url = (path: string) => `quest3hud-app://renderer${path}`;

describe("scan picture address", () => {
  it("builds and reads back an id", () => {
    expect(scanPictureUrl("ab_1-C", "f0")).toBe(url("/scan-picture/ab_1-C?v=f0"));
    expect(scanIdFromPath("/scan-picture/ab_1-C")).toBe("ab_1-C");
  });
  it("refuses anything that is not one usable id", () => {
    for (const path of ["/scan-picture/", "/scan-picture/a/b", "/scan-picture/..%2Fx", "/scan-picture/a.jpg", "/other/a", `/scan-picture/${"a".repeat(65)}`]) {
      expect(scanIdFromPath(path), path).toBeNull();
    }
    expect(scanPictureUrl("../etc")).toBe(url("/scan-picture/invalid"));
  });
});

describe("servePicture", () => {
  let folder = "";
  beforeAll(async () => {
    folder = await mkdtemp(join(tmpdir(), "hud-picture-"));
    await writeFile(join(folder, "a.jpg"), Uint8Array.of(0xff, 0xd8, 0xff));
  });
  afterAll(() => rm(folder, { recursive: true, force: true }));

  it("answers a known id as a JPEG", async () => {
    const reply = await servePicture(url("/scan-picture/a?v=1"), "GET", async () => join(folder, "a.jpg"));
    expect(reply.status).toBe(200);
    expect(reply.headers.get("Content-Type")).toBe("image/jpeg");
    expect((await reply.arrayBuffer()).byteLength).toBe(3);
  });
  it("gives 404 without asking for a bad id, and 404 when the lookup finds or can do nothing", async () => {
    const find = vi.fn(async () => null);
    expect((await servePicture(url("/scan-picture/a%2F..%2Fb"), "GET", find)).status).toBe(404);
    expect(find).not.toHaveBeenCalled();
    expect((await servePicture(url("/scan-picture/a"), "GET", find)).status).toBe(404);
    expect((await servePicture(url("/scan-picture/a"), "GET", async () => { throw new Error("no"); })).status).toBe(404);
    expect((await servePicture(url("/scan-picture/a"), "POST", find)).status).toBe(405);
  });
});
