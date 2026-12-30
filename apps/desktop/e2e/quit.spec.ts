import type { ElectronApplication } from "@playwright/test";
import { existsSync, readdirSync, readFileSync } from "node:fs";
import { createServer } from "node:net";
import { join } from "node:path";
import { expect, paired, test } from "./headset";

/** Processes started for this profile, the app and its children. Linux only. */
const processes = (profile: string): number => readdirSync("/proc").filter((pid) => {
  try { return /^\d+$/.test(pid) && readFileSync(`/proc/${pid}/cmdline`, "utf8").includes(profile); } catch { return false; }
}).length;

const listens = (port: number) => new Promise<boolean>((resolve) => {
  const server = createServer().once("error", () => resolve(false)).listen(port, "0.0.0.0", () => server.close(() => resolve(true)));
});

const QUITS: Record<string, (app: ElectronApplication) => Promise<unknown>> = {
  "quitting from the menu": (app) => app.evaluate(({ app: electron }) => { setImmediate(() => electron.quit()); }),
  // The window goes while the click is still being acknowledged.
  "pressing Close in the title bar": async (app) => (await app.firstWindow()).getByRole("button", { name: "Close", exact: true }).click().catch(() => {}),
};

// With no headset the service closes within milliseconds, sooner than Electron finishes the first quit; with one
// connected it takes longer. Both orders have to end the process.
for (const connected of [false, true]) {
  for (const [how, quit] of Object.entries(QUITS)) {
    test(`${how} ${connected ? "with a headset connected" : "with no headset"} ends the process and the service`, async ({ bench, profile }) => {
      const { app } = bench;
      const sim = connected ? await paired(bench) : null;
      const run = join(profile, "hud", "run");
      expect(existsSync(join(run, "service.sock"))).toBe(true);
      expect(processes(profile)).toBeGreaterThan(0);

      const child = app.process();
      const exit = new Promise<number | null>((resolve) => child.once("exit", resolve));
      const started = Date.now();
      await quit(app);
      const code = await Promise.race([exit, new Promise<string>((resolve) => setTimeout(resolve, 8000, "still running"))]);
      if (code === "still running") child.kill("SIGKILL");
      expect(code).toBe(0);
      console.log(`      exited in ${Date.now() - started} ms`);

      expect(existsSync(join(run, "service.sock"))).toBe(false);
      expect(existsSync(join(profile, "hud", "data", "host.json"))).toBe(false);
      await expect.poll(() => processes(profile)).toBe(0);
      await expect.poll(() => listens(bench.port)).toBe(true);
      if (sim) await expect.poll(() => sim.status).not.toBe("connected");
    });
  }
}
