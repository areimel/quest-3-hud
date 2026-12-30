import { protocol, session } from "electron";
import { realpathSync } from "node:fs";
import { join, resolve } from "node:path";
import { APP_ORIGIN, appScheme, buildCsp } from "../../shared/csp";
import { isScanPicturePath } from "../../shared/scanPicture";
import { serveApp } from "./appServe";
import { servePicture, type FindPicture } from "./scanPicture";

export const APP_SCHEME_ENTRY: Electron.CustomScheme = { scheme: appScheme, privileges: { standard: true, secure: true } };

export const appUrl = (path = "index.html"): string => `${APP_ORIGIN}/${path}`;

/**
 * After app ready: answers quest3hud-app://renderer/... with scan pictures and, from dist-renderer, the page
 * itself, confined to that folder. In development the page comes from Vite and only pictures are asked for.
 */
export function registerAppProtocol(findPicture: FindPicture): void {
  const dir = join(__dirname, "../dist-renderer");
  let root: string;
  try { root = realpathSync(dir); } catch { root = resolve(dir); }
  const csp = buildCsp();
  protocol.handle(appScheme, (req) =>
    isScanPicturePath(new URL(req.url).pathname)
      ? servePicture(req.url, req.method, findPicture)
      : serveApp(root, req.url, req.method, csp));
}

/** Dev only: the Vite dev server sends no CSP, so main adds the dev policy to its documents. */
export function applyDevCsp(devUrl: string): void {
  const origin = new URL(devUrl).origin;
  const csp = buildCsp(origin);
  session.defaultSession.webRequest.onHeadersReceived({ urls: [`${origin}/*`] }, (details, cb) => {
    if (details.resourceType !== "mainFrame") { cb({}); return; }
    cb({ responseHeaders: { ...details.responseHeaders, "Content-Security-Policy": [csp] } });
  });
}
