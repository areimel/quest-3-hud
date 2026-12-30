# Repository guidelines (apps/desktop)

`CLAUDE.md` is the full guide: layout, how to add a screen or an IPC channel, rules, security and screenshots. Read it first.

Before every commit: `pnpm typecheck && pnpm test`, checking the exit status itself. `pnpm build` runs the type check and both bundles; `pnpm test:e2e` needs Xephyr or Xvfb.

Style: two-space indentation, double quotes, semicolons; PascalCase components, `use*` hooks; sentence-case copy. No lint or format script is configured. Unit tests are `tests/**/*.test.ts`.
