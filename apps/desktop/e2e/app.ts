import { _electron as electron, test as base, type ElectronApplication, type Page } from "@playwright/test";
import { mkdtempSync, rmSync } from "node:fs";
import { tmpdir } from "node:os";
import { join, resolve } from "node:path";
import { PREFIX, displayEnv, dropLock, ensureDisplay, takeLock } from "../scripts/lib/display.mjs";
import { seedProfile } from "../scripts/lib/seed.mjs";

const ROOT = resolve(__dirname, "..");

export interface Running { app: ElectronApplication; page: Page }

interface Fixtures {
  profile: string;
  /** Starts the app (closing a previous one), optionally with a deep link. */
  launch(link?: string): Promise<Running>;
}

export const test = base.extend<Fixtures, { display: void }>({
  // Windows only ever open on the nested display, and one test run at a time holds it.
  display: [async ({}, use) => {
    await takeLock();   // before starting the display, so two cold starts cannot stop each other's server
    try {
      await ensureDisplay();
      await use();
    } finally { dropLock(); }
  }, { scope: "worker", auto: true }],

  profile: async ({}, use) => {
    const dir = mkdtempSync(join(tmpdir(), `${PREFIX}-e2e-`));
    seedProfile(dir);
    await use(dir);
    rmSync(dir, { recursive: true, force: true });
  },

  launch: async ({ profile }, use) => {
    const held: { app: ElectronApplication | null } = { app: null };
    await use(async (link) => {
      await held.app?.close().catch(() => undefined);
      // HUD_HOME keeps the companion service's database and socket inside the throwaway profile.
      const env = { ...process.env, ...displayEnv(), HUD_WINDOW_BOUNDS: "1280x800", HUD_HOME: join(profile, "hud") } as Record<string, string>;
      delete env.WAYLAND_DISPLAY;
      const app = await electron.launch({
        executablePath: require("electron") as string,
        args: ["--no-sandbox", "--ozone-platform=x11", `--user-data-dir=${profile}`, ROOT, ...(link ? [link] : [])],
        cwd: ROOT,
        env,
      });
      held.app = app;
      const page = await app.firstWindow();
      await page.waitForLoadState("domcontentloaded");
      return { app, page };
    });
    await held.app?.close().catch(() => undefined);
  },
});

export { expect } from "@playwright/test";
