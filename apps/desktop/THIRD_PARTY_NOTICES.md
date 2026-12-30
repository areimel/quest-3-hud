# Third-party notices

What ships inside the app, with licence names and copyright lines from each package. The full licence texts ship with the packages (`node_modules/<package>/LICENSE`) and, for Electron and Chromium, in the app bundle (`LICENSE`, `LICENSES.chromium.html`).

## babu-video-player

The Electron template this app started from began as a copy of babu-video-player, MIT licensed, Copyright Babu Studios. The copyright line is kept in `LICENSE`.

## Electron and Chromium

Electron is MIT licensed, Copyright (c) Electron contributors and Copyright (c) 2013-2020 GitHub Inc. The other components Electron includes are listed in `LICENSES.chromium.html` in the app bundle.

## React

`react` and `react-dom` are MIT licensed, Copyright (c) Meta Platforms, Inc. and affiliates.

## shadcn/ui

The components in `renderer/components/ui` and the `cn` package are MIT licensed, Copyright (c) 2023 shadcn.

## Radix UI, cmdk and Sonner

MIT licensed: Radix UI, Copyright (c) 2022 WorkOS; cmdk, Copyright (c) 2022 Paco Coursey; Sonner, Copyright (c) 2023 Emil Kowalski.

## Tailwind CSS and tw-animate-css

MIT licensed: Copyright (c) Tailwind Labs, Inc. and Copyright (c) Wombosvideo.

## Class Variance Authority

Apache-2.0, Copyright 2022 Joe Bell.

## Lucide icons

ISC licensed, Copyright (c) Lucide Contributors; portions MIT, Copyright (c) 2013-2023 Cole Bemis (Feather).

## dnd kit

`@dnd-kit/*` is MIT licensed, Copyright (c) 2021 Claudéric Demers.

## Vercel AI SDK

`ai`, `@ai-sdk/anthropic`, `@ai-sdk/openai`, `@ai-sdk/openai-compatible` and their `@ai-sdk/*` packages are Apache-2.0, Copyright 2023 Vercel, Inc.

## Model Context Protocol SDK

`@modelcontextprotocol/sdk` is MIT licensed, Copyright (c) 2024 Anthropic, PBC.

## Commander

MIT licensed, Copyright (c) 2011 TJ Holowaychuk.

## Drizzle ORM

`drizzle-orm` is Apache-2.0, by the Drizzle Team.

## ws

MIT licensed, Copyright (c) 2011 Einar Otto Stangvik, (c) 2013 Arnout Kazemier and contributors, (c) 2016 Luigi Pinca and contributors.

## Zod

MIT licensed, Copyright (c) 2025 Colin McDonnell.

## node-qrcode

MIT licensed, Copyright (c) 2012 Ryan Day.

## Saira and IBM Plex

The typefaces are bundled through `@fontsource`, under the SIL Open Font License 1.1 (https://openfontlicense.org). Saira: Copyright 2016 The Saira Project Authors. IBM Plex: Copyright 2017 IBM Corp.

# Package list

### Direct dependencies

From the `package.json` files of the desktop app and the `core`, `cli` and `schema` packages, plus the build tools whose runtime or CSS ships.

| Package | Version | Licence | Homepage or repository |
| --- | --- | --- | --- |
| `@ai-sdk/anthropic` | 4.0.129 | Apache-2.0 | https://ai-sdk.dev/docs |
| `@ai-sdk/openai` | 4.0.145 | Apache-2.0 | https://ai-sdk.dev/docs |
| `@ai-sdk/openai-compatible` | 3.0.112 | Apache-2.0 | https://ai-sdk.dev/docs |
| `@dnd-kit/core` | 6.3.1 | MIT | https://github.com/clauderic/dnd-kit |
| `@dnd-kit/sortable` | 10.0.0 | MIT | https://github.com/clauderic/dnd-kit |
| `@dnd-kit/utilities` | 3.2.2 | MIT | https://github.com/clauderic/dnd-kit |
| `@fontsource-variable/saira` | 6.0.1 | OFL-1.1 | https://fontsource.org/fonts/saira |
| `@fontsource/ibm-plex-mono` | 6.0.1 | OFL-1.1 | https://fontsource.org/fonts/ibm-plex-mono |
| `@fontsource/ibm-plex-sans` | 6.0.1 | OFL-1.1 | https://fontsource.org/fonts/ibm-plex-sans |
| `@modelcontextprotocol/sdk` | 1.32.3 | MIT | https://modelcontextprotocol.io |
| `ai` | 7.1.22 | Apache-2.0 | https://ai-sdk.dev/docs |
| `class-variance-authority` | 0.7.1 | Apache-2.0 | https://github.com/joe-bell/cva#readme |
| `cmdk` | 1.1.1 | MIT | https://github.com/pacocoursey/cmdk#readme |
| `cn` | 0.5.2 | MIT | https://github.com/shadcn-ui/cn |
| `commander` | 15.1.0 | MIT | https://github.com/tj/commander.js |
| `drizzle-orm` | 0.45.4 | Apache-2.0 | https://orm.drizzle.team |
| `electron` | 45.8.2 | MIT | https://github.com/electron/electron |
| `lucide-react` | 1.96.0 | ISC | https://lucide.dev |
| `qrcode` | 1.5.4 | MIT | http://github.com/soldair/node-qrcode |
| `radix-ui` | 1.10.1 | MIT | https://radix-ui.com/primitives |
| `react` | 19.3.1 | MIT | https://react.dev/ |
| `react-dom` | 19.3.1 | MIT | https://react.dev/ |
| `sonner` | 2.0.8 | MIT | https://sonner.emilkowal.ski/ |
| `tailwindcss` | 4.3.5 | MIT | https://tailwindcss.com |
| `tw-animate-css` | 1.5.0 | MIT | https://github.com/Wombosvideo/tw-animate-css#readme |
| `ws` | 8.23.4 | MIT | https://github.com/websockets/ws |
| `zod` | 4.6.7 | MIT | https://zod.dev |

### Packages they bring into the bundles

0BSD: `tslib` 2.9.1.

Apache-2.0: `@ai-sdk/gateway` 4.0.182, `@ai-sdk/provider-utils` 5.0.99, `@ai-sdk/provider` 4.0.43, `@vercel/cli-config` 0.6.1, `@vercel/cli-exec` 2.0.2, `@vercel/oidc` 6.0.4, `@workflow/serde` 4.1.0, `human-signals` 2.1.0.

BSD-3-Clause: `fast-uri` 3.1.9.

ISC: `isexe` 2.0.0, `signal-exit` 3.0.7, `which` 2.0.2, `zod-to-json-schema` 3.25.2.

MIT: `@dnd-kit/accessibility` 3.1.1, `@floating-ui/core` 1.8.1, `@floating-ui/dom` 1.8.1, `@floating-ui/react-dom` 2.1.10, `@floating-ui/utils` 0.2.13, `@radix-ui/react-alert-dialog` 1.2.8, `@radix-ui/react-arrow` 1.1.23, `@radix-ui/react-checkbox` 1.4.8, `@radix-ui/react-collection` 1.2.6, `@radix-ui/react-compose-refs` 1.1.7, `@radix-ui/react-context` 1.3.2, `@radix-ui/react-dialog` 1.3.8, `@radix-ui/react-direction` 1.2.2, `@radix-ui/react-dismissable-layer` 1.3.1, `@radix-ui/react-dropdown-menu` 2.3.3, `@radix-ui/react-focus-guards` 1.2.4, `@radix-ui/react-focus-scope` 1.4.1, `@radix-ui/react-id` 1.1.9, `@radix-ui/react-label` 2.1.23, `@radix-ui/react-menu` 2.3.3, `@radix-ui/react-popper` 1.5.3, `@radix-ui/react-portal` 1.3.3, `@radix-ui/react-presence` 1.1.17, `@radix-ui/react-primitive` 2.2.6, `@radix-ui/react-roving-focus` 1.3.1, `@radix-ui/react-select` 2.5.3, `@radix-ui/react-slider` 1.7.3, `@radix-ui/react-slot` 1.5.6, `@radix-ui/react-switch` 1.4.8, `@radix-ui/react-toggle-group` 1.2.8, `@radix-ui/react-toggle` 1.2.7, `@radix-ui/react-tooltip` 1.5.3, `@radix-ui/react-use-callback-ref` 1.1.9, `@radix-ui/react-use-controllable-state` 1.3.6, `@radix-ui/react-use-effect-event` 0.0.9, `@radix-ui/react-use-is-hydrated` 0.1.5, `@radix-ui/react-use-layout-effect` 1.1.8, `@radix-ui/react-use-size` 1.1.10, `@radix-ui/react-visually-hidden` 1.2.19, `@radix-ui/utils` 0.0.8, `ajv-formats` 3.0.1, `ajv` 8.21.0, `clsx` 2.1.1, `cross-spawn` 7.1.2, `dijkstrajs` 1.0.3, `eventsource-parser` 3.1.2, `execa` 5.1.1, `fast-deep-equal` 3.1.5, `get-nonce` 1.0.1, `get-stream` 6.0.1, `is-stream` 2.0.1, `json-schema-traverse` 1.0.0, `merge-stream` 2.0.0, `mimic-fn` 2.1.0, `npm-run-path` 4.0.1, `onetime` 5.1.2, `os-paths` 4.4.0, `path-key` 3.1.1, `react-remove-scroll-bar` 2.3.9, `react-remove-scroll` 2.7.2, `react-style-singleton` 2.2.3, `scheduler` 0.28.0, `shebang-command` 2.0.0, `shebang-regex` 3.0.0, `strip-final-newline` 2.0.0, `use-callback-ref` 1.3.3, `use-sidecar` 1.1.3, `xdg-app-paths` 5.1.0, `xdg-portable` 7.3.0.
