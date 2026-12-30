import type { Profile } from "@quest3hud/schema/documents/profile";
import { expect, paired, screen, test } from "./headset";

test("the resource monitor's readings and skin set on the PC reach the headset", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  await screen(page, "Profiles");
  await page.getByRole("button", { name: "Workbench", exact: true }).click();
  await page.locator('[data-focus^="card:"]').filter({ hasText: "Resources" }).click();

  const stored = () => (sim.get("profile/workbench")?.body as Profile | undefined)?.groups
    .flatMap((group) => group.widgets).find((placed) => placed.widget === "resources")?.options;
  const readings = page.getByRole("group", { name: "Readings" });
  const box = (name: string) => readings.getByRole("checkbox", { name, exact: true });
  await expect(readings.getByRole("checkbox", { checked: true })).toHaveCount(7);

  // Two quick ticks, then straight to the other option: nothing is lost, and the list stays open.
  await box("GPU").click();
  await box("Down").click();
  await page.getByRole("combobox", { name: "Skin" }).click();
  const show = "cpu,ram,temperature,storage,upload";
  await expect.poll(stored).toEqual({ show });
  await page.getByRole("option", { name: "Dials" }).click();
  await expect.poll(stored).toEqual({ show, skin: "Dials" });

  // Changing the skin does not take the keyboard away from the boxes.
  await box("GPU").focus();
  await box("GPU").press("Space");
  await expect.poll(stored).toEqual({ show: "cpu,gpu,ram,temperature,storage,upload", skin: "Dials" });
  await expect(box("GPU")).toBeFocused();
  await page.screenshot({ path: test.info().outputPath("options.png") });

  // The last reading cannot be switched off.
  for (const name of ["CPU", "GPU", "RAM", "Storage", "Up"]) await box(name).click();
  await expect(box("Temp")).toBeDisabled();
  await expect.poll(stored).toEqual({ show: "temperature", skin: "Dials" });
});
