import type { ElectronApplication } from "@playwright/test";
import { existsSync, mkdtempSync, readdirSync, readFileSync, rmSync } from "node:fs";
import { createServer } from "node:net";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { expect, paired, screen, test } from "./headset";
import { RED_JPEG } from "@quest3hud/core/sim/fixtures";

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

/** Every copy of a picture takes this long, so that the quit arrives with most of an export still to do. */
const COPY_MS = 700;

for (const [how, quit] of Object.entries(QUITS)) {
  test(`${how} during an export waits until the export is complete`, async ({ bench }) => {
    const { app, page } = bench;
    const sim = await paired(bench);
    for (const label of ["pliers", "tweezers", "caliper"]) sim.addScan({ label, jpeg: RED_JPEG });
    await sim.waitForIdle();
    await screen(page, "Catalog");
    for (const name of ["Pliers", "Tweezers", "Caliper"]) {
      const picture = page.getByRole("img", { name, exact: true });
      await expect.poll(() => picture.evaluate((img: HTMLImageElement) => img.naturalWidth)).toBeGreaterThan(0);
    }

    const out = mkdtempSync(join(tmpdir(), "quest3hud-export-"));
    try {
      await app.evaluate(({ dialog }, [folder, ms]) => {
        dialog.showOpenDialog = (async () => ({ canceled: false, filePaths: [folder] })) as typeof dialog.showOpenDialog;
        const fs = (process as any).getBuiltinModule("node:fs/promises");
        const copy = fs.copyFile;
        fs.copyFile = async (...args: unknown[]) => {
          await new Promise((resolve) => setTimeout(resolve, ms as number));
          return copy(...args);
        };
      }, [out, COPY_MS] as const);
      await page.getByRole("button", { name: "Export all" }).click();

      const folder = () => join(out, readdirSync(out)[0] ?? "none");
      const copied = () => (existsSync(join(folder(), "pictures")) ? readdirSync(join(folder(), "pictures")).length : 0);
      await expect.poll(copied, { intervals: [50] }).toBeGreaterThan(0);
      expect(copied()).toBeLessThan(5);

      const child = app.process();
      const exit = new Promise<number | null>((resolve) => child.once("exit", resolve));
      await quit(app);
      const code = await Promise.race([exit, new Promise<string>((resolve) => setTimeout(resolve, 20_000, "still running"))]);
      if (code === "still running") child.kill("SIGKILL");
      expect(code).toBe(0);

      const { scans } = JSON.parse(readFileSync(join(folder(), "scans.json"), "utf8")) as { scans: { id: string }[] };
      expect(scans).toHaveLength(5);
      expect(readdirSync(join(folder(), "pictures")).sort()).toEqual(scans.map((scan) => `${scan.id}.jpg`).sort());
      for (const scan of scans) expect(readFileSync(join(folder(), "pictures", `${scan.id}.jpg`)).length).toBeGreaterThan(0);
    } finally {
      rmSync(out, { recursive: true, force: true });
    }
  });
}
