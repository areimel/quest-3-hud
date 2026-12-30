/**
 * The Vite dev server to load the page from. A packaged app never takes one: the variable would put
 * any page behind the preload.
 */
export function devServerUrl(packaged: boolean, env: NodeJS.ProcessEnv = process.env): string | undefined {
  return packaged ? undefined : env.VITE_DEV_SERVER_URL || undefined;
}
