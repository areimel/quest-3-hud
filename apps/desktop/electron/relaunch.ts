// A launch that arrives while this process is shutting down is started again once it has finished.
export function createRelaunch() {
  let args: string[] | null = null;
  return {
    /** `argv` as `second-instance` gives it, executable first. */
    remember(argv: string[]): void {
      args = argv.slice(1);
    },
    /** What to give app.relaunch, or null when nothing asked for it. */
    options(packaged: boolean, env: NodeJS.ProcessEnv = process.env): { args: string[]; execPath?: string } | null {
      if (!args) return null;
      // An AppImage's own executable sits in a mount that goes away with this process.
      return packaged && env.APPIMAGE ? { args, execPath: env.APPIMAGE } : { args };
    },
  };
}
