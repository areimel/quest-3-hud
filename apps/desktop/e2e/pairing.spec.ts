import { expect, op, paired, pairByCode, screen, test } from "./headset";

test("pairs with the QR code's link and shows the headset connected", async ({ bench }) => {
  const { app, page } = bench;
  const sim = bench.headset();
  // The link holds the pairing secret, so nothing shows it but the QR code. The test reads the reply in main.
  await app.evaluate(({ ipcMain }) => {
    const handlers = (ipcMain as any)._invokeHandlers as Map<string, (...args: any[]) => Promise<any>>;
    const real = handlers.get("ops:invoke")!;
    handlers.set("ops:invoke", async (event, ...args) => {
      const reply = await real(event, ...args);
      if (args[0] === "pair.start" && reply.ok) (globalThis as any).e2eOffer = reply.output;
      return reply;
    });
  });
  await screen(page, "Headset");
  await page.getByRole("button", { name: "Pair headset" }).click();
  await expect(page.getByRole("button", { name: "Show larger" })).toBeVisible();
  const uri = await app.evaluate(() => (globalThis as any).e2eOffer.uri as string);

  await sim.pairWithUri(uri);

  await expect(page.getByText("Paired with Simulated headset")).toBeVisible();
  await page.getByRole("button", { name: "Continue" }).click();
  await expect(page.getByRole("heading", { level: 2, name: "Simulated headset" })).toBeVisible();
  await expect(page.getByRole("status").filter({ hasText: /^Connected$/ })).toBeVisible();
});

test("pairs with the typed code", async ({ bench }) => {
  const sim = bench.headset();
  await pairByCode(bench.page, sim);
  await expect(bench.page.getByText("Paired with Simulated headset")).toBeVisible();
  expect(sim.status).toBe("connected");
});

test("forgetting the headset asks first, then unpairs both sides", async ({ bench }) => {
  const { page } = bench;
  const sim = await paired(bench);
  await page.getByRole("button", { name: "Continue" }).click();

  await page.getByRole("button", { name: "Forget headset" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Cancel" }).click();
  await expect(page.getByRole("alertdialog")).toHaveCount(0);
  expect(sim.status).toBe("connected");

  await page.getByRole("button", { name: "Forget headset" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Forget headset" }).click();

  await expect(page.getByRole("button", { name: "Pair headset" })).toBeVisible();
  await expect.poll(() => sim.status).toBe("stopped");
  expect(sim.pairing()).toBeUndefined();
  expect((await op(page, "pair.status")).headset).toBeNull();
});
