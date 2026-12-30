// The app with a simulated headset in the test process. The link port is an ephemeral one set through the app's own
// `link.setPort`, so a developer's running app on the default port is not in the way.
import type { Page } from "@playwright/test";
import { createServer } from "node:net";
import { SimulatedHeadset, type HeadsetOptions } from "@quest3hud/core/sim/headset";
import { addSampleContent } from "@quest3hud/core/sim/fixtures";
import { expect, test as base, type Running } from "./app";

export function freePort(): Promise<number> {
  return new Promise((resolve, reject) => {
    const server = createServer().once("error", reject).listen(0, "0.0.0.0", () => {
      const { port } = server.address() as { port: number };
      server.close(() => resolve(port));
    });
  });
}

/** One operation through the app's own bridge, as the page would call it. */
export async function op<T = any>(page: Page, name: string, input: object = {}): Promise<T> {
  const reply = await page.evaluate(([n, i]) => window.app.invoke("ops:invoke", n, i, "e2e"), [name, input] as const);
  if (!reply.ok) throw new Error(`${name}: ${reply.error.message}`);
  return reply.output as T;
}

export const screen = async (page: Page, name: string): Promise<void> => {
  await page.getByRole("button", { name, exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name, exact: true })).toBeVisible();
};

/** Pairs as a wearer without a camera would: the address, port and code read off the screen. */
export async function pairByCode(page: Page, sim: SimulatedHeadset): Promise<void> {
  await screen(page, "Headset");
  await page.getByRole("button", { name: "Pair headset" }).click();
  const values = page.getByRole("region", { name: /Camera cannot read/ }).locator("dd");
  await expect(values.last()).toHaveText(/\w/);
  const texts = await values.allTextContents();
  // This computer is one of its own addresses, and the loopback one needs no network.
  await sim.pairWithCode("127.0.0.1", Number(texts.at(-2)), texts.at(-1)!);
}

interface Bench extends Running {
  port: number;
  /** A headset that has never been paired. Disconnected after the test. */
  headset(options?: HeadsetOptions): SimulatedHeadset;
}

export const test = base.extend<{ bench: Bench }>({
  bench: async ({ launch }, use) => {
    const running = await launch();
    const port = await freePort();
    await expect.poll(async () => (await op(running.page, "link.setPort", { port })).port).toBe(port);
    const made: SimulatedHeadset[] = [];
    await use({
      ...running,
      port,
      headset(options) {
        const sim = new SimulatedHeadset(options);
        made.push(sim);
        return sim;
      },
    });
    for (const sim of made) await sim.disconnect();
  },
});

/** A headset with the sample scans and notes, already paired and in step. */
export async function paired(bench: Bench, options?: HeadsetOptions): Promise<SimulatedHeadset> {
  const sim = bench.headset(options);
  addSampleContent(sim);
  await pairByCode(bench.page, sim);
  await sim.waitForIdle();
  await expect(bench.page.getByText("Paired with Simulated headset")).toBeVisible();
  return sim;
}

export { expect } from "./app";
