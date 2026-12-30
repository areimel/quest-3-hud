import type { Page } from "@playwright/test";
import type { NoteList } from "@quest3hud/schema/documents/notes";
import type { Profile } from "@quest3hud/schema/documents/profile";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { timerView } from "@quest3hud/schema/timer/view";
import { expect, op, paired, screen, test } from "./headset";
import type { SimulatedHeadset } from "@quest3hud/core/sim/headset";

const benchList = (sim: SimulatedHeadset) => (sim.get("notes/bench")!.body as NoteList);
const lineTexts = (sim: SimulatedHeadset) => benchList(sim).lines.map((line) => line.text);

/** The Bench list on screen, and its line fields counted from 1. */
async function openBench(page: Page, sim: SimulatedHeadset) {
  await screen(page, "Notes");
  await page.getByRole("button", { name: new RegExp(`^${benchList(sim).name}`) }).click();
  return (n: number) => page.getByRole("textbox", { name: `Line ${n}`, exact: true });
}

test("the headset's notes and scans appear, pictures included", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  // The list's own starting lines, then the two the sample content adds.
  expect(lineTexts(sim).slice(-2)).toEqual(["Order more flux", "Label the spare leads"]);

  const line = await openBench(page, sim);
  for (const [i, text] of lineTexts(sim).entries()) await expect(line(i + 1)).toHaveValue(text);

  await screen(page, "Catalog");
  for (const name of ["Scissors", "Cup"]) {
    const picture = page.getByRole("img", { name, exact: true });
    await expect.poll(() => picture.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
  }
});

test("note edits go both ways without disturbing typing", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  const count = lineTexts(sim).length;
  const line = await openBench(page, sim);
  await expect(line(count)).toHaveValue("Label the spare leads");

  await page.getByRole("button", { name: "Add line" }).click();
  const typed = line(count + 1);
  await expect(typed).toBeFocused();
  await typed.pressSequentially("Buy solder wick");
  await expect.poll(() => lineTexts(sim)).toContain("Buy solder wick");

  // The two sample lines have tick boxes; the list's own lines are plain.
  sim.tickLine("bench", count - 2, true);
  await expect(page.getByRole("checkbox", { name: `Line ${count - 1} done` })).toBeChecked();

  // Caret in the middle of the line being typed, then changes arrive from the headset.
  await typed.press("Home");
  for (let i = 0; i < 3; i++) await typed.press("ArrowRight");
  await typed.pressSequentially(" two");
  sim.tickLine("bench", count - 1, true);
  await expect(page.getByRole("checkbox", { name: `Line ${count} done` })).toBeChecked();
  await expect(typed).toBeFocused();
  await typed.pressSequentially(" rolls");
  await expect(typed).toHaveValue("Buy two rolls solder wick");
  expect(await typed.evaluate((field: HTMLInputElement) => field.selectionStart)).toBe("Buy two rolls".length);
  await expect.poll(() => lineTexts(sim)).toContain("Buy two rolls solder wick");
});

test("a line inserted above the one being typed leaves the caret in it", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  const before = lineTexts(sim);
  const last = before.length;
  const line = await openBench(page, sim);
  await line(last).click();
  await line(last).press("End");
  await line(last).pressSequentially(" today");

  sim.editNote("bench", (list) => list.lines.unshift({ text: "From the headset", isCheckbox: true, done: false }));

  await expect(line(1)).toHaveValue("From the headset");
  await expect(line(last + 1)).toBeFocused();
  await line(last + 1).pressSequentially("!");
  await expect.poll(() => lineTexts(sim)).toEqual(["From the headset", ...before.slice(0, -1), `${before.at(-1)} today!`]);
});

test("a widget added from the palette by keyboard reaches the headset, and a full section says why not", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  await screen(page, "Profiles");
  await page.getByRole("button", { name: "New profile" }).click();
  await page.getByRole("textbox", { name: "New profile name" }).fill("Soldering");
  await page.getByRole("textbox", { name: "New profile name" }).press("Enter");
  await expect(page.getByRole("button", { name: "Soldering", exact: true })).toHaveAttribute("aria-current", "true");
  const { profiles } = await op<{ profiles: { id: string; name: string }[] }>(page, "profiles.list");
  const id = profiles.find((profile) => profile.name === "Soldering")!.id;
  const widgets = () => (sim.get(`profile/${id}`)?.body as Profile | undefined)?.groups
    .flatMap((group) => group.widgets.map((placed) => `${group.section}:${placed.widget}`));

  const add = async (widget: string) => {
    await page.getByRole("button", { name: `Add ${widget}`, exact: true }).press("Enter");
    await page.getByRole("menuitem", { name: "Add to…" }).press("ArrowRight");
  };
  await add("Clock");
  await page.getByRole("menuitem", { name: "Bottom left" }).press("Enter");
  await expect.poll(widgets).toEqual(["BottomLeft:clock"]);

  // The bottom corner is 8 degrees tall: the weather does not fit under the clock.
  await add("Weather");
  const refused = page.getByRole("menuitem", { name: /^Bottom left/ });
  await expect(refused).toBeDisabled();
  const reason = (await refused.innerText()).replace("Bottom left", "").trim();
  expect(reason).toMatch(/\w+ .*\w/);
  test.info().annotations.push({ type: "refusal", description: reason });
});

test("a timer set and started on the PC runs on the headset despite its clock", async ({ bench }) => {
  const { page } = bench;
  const skewMs = 90_000;
  const sim = await paired(bench, { clockSkewMs: skewMs });
  await screen(page, "Timer");
  await page.getByRole("textbox", { name: "Length" }).fill("5m");
  await page.getByRole("button", { name: "Set and start" }).click();

  const timer = () => sim.get("timer")!.body as Timer;
  await expect.poll(() => timer().running).toBe(true);
  // By the headset's own clock, which is a minute and a half ahead.
  const remaining = timerView(timer(), Date.now() + skewMs).remainingMs;
  expect(remaining).toBeGreaterThan(285_000);
  expect(remaining).toBeLessThanOrEqual(301_000);
  await expect(page.getByRole("timer")).toHaveText(/^0?[45]:\d\d$/);
});

test("a note edited on the PC while the headset was away reaches it on reconnect", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  const count = lineTexts(sim).length;
  const line = await openBench(page, sim);
  await expect(line(count)).toHaveValue("Label the spare leads");

  await sim.disconnect();
  await expect.poll(async () => (await op(page, "link.status")).connected).toBe(false);
  await line(count).fill("Label every lead");
  const stored = async () => (await op<NoteList>(page, "notes.get", { listId: "bench" })).lines.map((l) => l.text);
  await expect.poll(stored).toContain("Label every lead");
  expect(lineTexts(sim)).not.toContain("Label every lead");

  await sim.connect();
  await expect.poll(() => lineTexts(sim)).toContain("Label every lead");
  expect(lineTexts(sim)).toHaveLength(count);
  await expect(line(count)).toHaveValue("Label every lead");
});
