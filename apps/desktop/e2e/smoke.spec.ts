import { expect, test } from "./app";

const SCREENS = ["Headset", "Profiles", "Notes", "Timer", "HUD settings", "Catalog", "Assistant", "App settings"];

test("every screen opens from the sidebar", async ({ launch }) => {
  const { page } = await launch();
  await expect(page.getByRole("status").filter({ hasText: /No headset paired|Headset status unknown/ })).toBeVisible();
  for (const name of SCREENS) {
    await page.getByRole("button", { name, exact: true }).click();
    await expect(page.getByRole("heading", { level: 1, name, exact: true })).toBeVisible();
    await expect(page.locator(".error-screen")).toHaveCount(0);
  }
});

test("a deep link opens its screen", async ({ launch }) => {
  const { page } = await launch("quest3hud://open/catalog");
  await expect(page.getByRole("heading", { level: 1, name: "Catalog" })).toBeVisible();
});

test("the appearance setting survives a relaunch", async ({ launch }) => {
  let { page } = await launch("quest3hud://open/settings");
  await expect(page.locator("html")).toHaveClass(/dark/);
  await page.getByRole("radio", { name: "Light" }).click();
  await expect(page.locator("html")).not.toHaveClass(/dark/);
  ({ page } = await launch());
  await expect(page.locator("html")).not.toHaveClass(/dark/);
});

test("the command palette navigates and window controls exist", async ({ launch }) => {
  const { page } = await launch();
  for (const name of ["Minimize", "Maximize", "Close"]) await expect(page.getByRole("button", { name, exact: true })).toBeVisible();
  await page.getByRole("button", { name: "Search commands" }).click();
  await page.getByRole("option", { name: /Go to Notes/ }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Notes" })).toBeVisible();
});
