export const brand = {
  name: "Quest 3 HUD Companion",        // window title, About, tray tooltip
  tagline: "PC companion for the Quest 3 HUD",
  packageName: "quest3-hud-companion",  // package.json "name", .deb name, executable
  appId: "com.areimel.quest3hud.companion", // electron-builder appId, Windows AppUserModelId
  scheme: "quest3hud",                  // deep links: quest3hud://open/notes
  envPrefix: "HUD",                     // HUD_CAPTURE, HUD_LOG_LEVEL, HUD_WINDOW_BOUNDS
  repo: "areimel/quest-3-hud",          // GitHub owner/name (links.source must match)
  author: "Alec Reimel",
  copyright: "Copyright © Alec Reimel. MIT licence.",
  links: {
    website: "https://github.com/areimel/quest-3-hud",
    issues: "https://github.com/areimel/quest-3-hud/issues",
    source: "https://github.com/areimel/quest-3-hud",
  },
  defaultMode: "dark",
} as const;

export type LinkKey = keyof typeof brand.links;
