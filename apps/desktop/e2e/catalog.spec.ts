import type { Scan } from "@quest3hud/schema/documents/scan";
import { existsSync, mkdtempSync, readFileSync, readdirSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect, op, paired, screen, test } from "./headset";
import type { SimulatedHeadset } from "@quest3hud/core/sim/headset";

const scans = (sim: SimulatedHeadset) => sim.documents()
  .filter((doc) => doc.id.startsWith("scan/") && !doc.deleted).map((doc) => doc.body as Scan);

test("notes and a tag reach the headset, and a confirmed delete removes the scan from both", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  const id = scans(sim).find((scan) => scan.label === "scissors")!.id;
  const scissors = () => scans(sim).find((scan) => scan.id === id);

  await screen(page, "Catalog");
  await page.getByRole("button", { name: /Scissors/ }).click();
  const sheet = page.getByRole("dialog");
  await sheet.getByRole("textbox", { name: "Notes" }).fill("Top drawer now.");
  await expect.poll(() => scissors()?.notes).toBe("Top drawer now.");
  await sheet.getByRole("textbox", { name: "Tags" }).fill("sharp");
  await sheet.getByRole("textbox", { name: "Tags" }).press("Enter");
  await expect.poll(() => scissors()?.tags).toEqual(["tool", "sharp"]);

  await sheet.getByRole("button", { name: "Delete scan" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Delete" }).click();
  await expect.poll(scissors).toBeUndefined();
  await expect.poll(() => sim.picture(id)).toBeUndefined();
  await expect(page.getByRole("status").filter({ hasText: "1 scan" })).toBeVisible();
  expect((await op(page, "catalog.list")).total).toBe(1);
});

test("export writes the chosen scans into a new folder under the one picked in main", async ({ bench }) => {
  const { app, page } = bench;
  await paired(bench);
  await screen(page, "Catalog");
  const out = mkdtempSync(join(tmpdir(), "quest3hud-export-"));
  // The native dialog cannot be driven, so main's is answered here.
  const answer = (folder: string | null) => app.evaluate(({ dialog }, path) => {
    dialog.showOpenDialog = (async () => ({ canceled: path === null, filePaths: path === null ? [] : [path] })) as typeof dialog.showOpenDialog;
  }, folder);
  try {
    await answer(null);
    await page.getByRole("button", { name: "Export all" }).click();
    await expect(page.getByRole("button", { name: "Export all" })).toBeEnabled();
    expect(readdirSync(out)).toEqual([]);

    await answer(out);
    await page.getByRole("button", { name: "Export all" }).click();
    await expect(page.getByText("Exported 2 scans and 2 pictures")).toBeVisible();
    await page.getByRole("button", { name: "Select", exact: true }).click();
    await page.getByRole("button", { name: /Scissors/ }).click();
    await page.getByRole("button", { name: "Export 1" }).click();
    await expect(page.getByText("Exported 1 scan and 1 picture")).toBeVisible();

    const [first, second] = readdirSync(out).sort();
    expect(first).toMatch(/^quest3hud-scans-\d{4}-\d\d-\d\d$/);
    expect(second).toBe(`${first}-2`);
    const written = JSON.parse(readFileSync(join(out, second!, "scans.json"), "utf8")) as { scans: Scan[] };
    expect(written.scans.map((scan) => scan.label)).toEqual(["scissors"]);
    expect(existsSync(join(out, second!, "pictures", `${written.scans[0]!.id}.jpg`))).toBe(true);

    // The page cannot name a folder itself.
    await expect(op(page, "catalog.export", { directory: join(out, "forced") })).rejects.toThrow(/no such operation/);
  } finally {
    rmSync(out, { recursive: true, force: true });
  }
});
