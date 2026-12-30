// GENERATED FILE. Do not edit by hand.
// Source: apps/vr/Assets/Hud/Resources/hud/profiles/*.json and themes/*.json, in file-name order.
// Regenerate from packages/schema with: pnpm exec tsx scripts/generate-shipped.ts
// The test in tests/shipped.test.ts fails when this file is out of date.

import type { FollowMode, SectionId, WidgetId, ThemeId } from "./contract.ts";

export interface ShippedWidgetRaw {
  widget: WidgetId;
  options?: Record<string, string>;
}

export interface ShippedGroupRaw {
  id: string;
  section: SectionId;
  widgets: ShippedWidgetRaw[];
}

/** A shipped profile as the file holds it: follow and options may omit fields the cleaning fills in. */
export interface ShippedProfileRaw {
  version: number;
  id: string;
  name: string;
  themeId: ThemeId;
  follow: {
    mode: FollowMode;
    swayStrength?: number;
    deadZoneDegrees: number;
    pitchDeadZoneDegrees?: number;
    easeSeconds: number;
    distance: number;
    scale: number;
  };
  groups: ShippedGroupRaw[];
}

export interface ShippedTheme {
  id: string;
  name: string;
  primary: string;
  accent: string;
  rail: string;
  live: string;
  alert: string;
  text: string;
  muted: string;
  halo: string;
  backplate: string;
  font: string;
  fontBold: string;
  fontScale: number;
  uppercaseTitles: boolean;
  titleSpacing: number;
  sizeCaption: number;
  sizeBody: number;
  sizeValue: number;
  sizeHero: number;
  railWidth: number;
  railOpacity: number;
  railTaper: number;
  railBreak: number;
  railSkew: number;
  railIdle: number;
  railDetail: string;
  haloWidth: number;
  haloOpacity: number;
  patchOpacity: number;
  patchFeather: number;
  patchOpacityBright: number;
  glowStrength: number;
  controlHeight: number;
  rowHeight: number;
  gap: number;
  alertSeconds: number;
  backplateOpacity: number;
  strokeWidth: number;
  corner: string;
  cornerRadius: number;
  barSegments: number;
  enter: string;
  enterSeconds: number;
  enterStaggerSeconds: number;
}

export const shippedProfilesRaw: ShippedProfileRaw[] = [
  {
    version: 2,
    id: "workbench",
    name: "Workbench",
    themeId: "aegis",
    follow: {
      mode: "Sway",
      deadZoneDegrees: 30,
      easeSeconds: 0.4,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "clock",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "battery",
          },
        ],
      },
      {
        id: "g-left",
        section: "Left",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "Bench",
            },
          },
        ],
      },
      {
        id: "g-right",
        section: "Right",
        widgets: [
          {
            widget: "resources",
          },
        ],
      },
      {
        id: "g-bottomcenter",
        section: "BottomCenter",
        widgets: [
          {
            widget: "timers",
          },
        ],
      },
    ],
  },
  {
    version: 2,
    id: "desk",
    name: "Desk",
    themeId: "phosphor",
    follow: {
      mode: "RoomPinned",
      deadZoneDegrees: 30,
      easeSeconds: 0.4,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "clock",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "timers",
            options: {
              mode: "Pomodoro",
            },
          },
        ],
      },
      {
        id: "g-right",
        section: "Right",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "To-do",
            },
          },
        ],
      },
      {
        id: "g-bottomleft",
        section: "BottomLeft",
        widgets: [
          {
            widget: "battery",
          },
        ],
      },
    ],
  },
  {
    version: 2,
    id: "roam",
    name: "Roam",
    themeId: "neon-fault",
    follow: {
      mode: "Sway",
      deadZoneDegrees: 30,
      easeSeconds: 0.5,
      distance: 1,
      scale: 1,
    },
    groups: [
      {
        id: "g-status",
        section: "TopLeft",
        widgets: [
          {
            widget: "clock",
          },
          {
            widget: "battery",
          },
        ],
      },
      {
        id: "g-topcenter",
        section: "TopCenter",
        widgets: [
          {
            widget: "heading",
          },
        ],
      },
      {
        id: "g-topright",
        section: "TopRight",
        widgets: [
          {
            widget: "weather",
          },
        ],
      },
      {
        id: "g-left",
        section: "Left",
        widgets: [
          {
            widget: "notes",
            options: {
              list: "To-do",
            },
          },
        ],
      },
    ],
  },
];

export const shippedThemesRaw: ShippedTheme[] = [
  {
    id: "aegis",
    name: "Aegis",
    primary: "#8FD6D0",
    accent: "#C4F1EC",
    rail: "#84CBC5",
    live: "#F2B65A",
    alert: "#FF6A4D",
    text: "#E6F4F1",
    muted: "#8CAEAC",
    halo: "#0E1A1E",
    backplate: "#0E1A1E",
    font: "ChakraPetch-Medium",
    fontBold: "ChakraPetch-SemiBold",
    fontScale: 1,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 26,
    sizeHero: 44,
    railWidth: 2.4,
    railOpacity: 0.9,
    railTaper: 36,
    railBreak: 8,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Echo",
    haloWidth: 0.2,
    haloOpacity: 0.85,
    patchOpacity: 0.42,
    patchFeather: 36,
    patchOpacityBright: 0.8,
    glowStrength: 0.3,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.78,
    strokeWidth: 1.5,
    corner: "Rounded",
    cornerRadius: 12,
    barSegments: 12,
    enter: "Sequence",
    enterSeconds: 0.35,
    enterStaggerSeconds: 0.07,
  },
  {
    id: "neon-fault",
    name: "Neon Fault",
    primary: "#EE8CFF",
    accent: "#F8D2FF",
    rail: "#D283E8",
    live: "#FFC247",
    alert: "#FF5A52",
    text: "#F8EEFC",
    muted: "#AD94BC",
    halo: "#170A1F",
    backplate: "#170A1F",
    font: "Rajdhani-Medium",
    fontBold: "Rajdhani-SemiBold",
    fontScale: 1.12,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 14,
    sizeBody: 17,
    sizeValue: 28,
    sizeHero: 50,
    railWidth: 3.2,
    railOpacity: 0.9,
    railTaper: 6,
    railBreak: 26,
    railSkew: 40,
    railIdle: 0.3,
    railDetail: "Echo",
    haloWidth: 0.22,
    haloOpacity: 0.9,
    patchOpacity: 0.44,
    patchFeather: 34,
    patchOpacityBright: 0.85,
    glowStrength: 0.55,
    controlHeight: 32,
    rowHeight: 24,
    gap: 6,
    alertSeconds: 8,
    backplateOpacity: 0.82,
    strokeWidth: 2,
    corner: "Notched",
    cornerRadius: 12,
    barSegments: 16,
    enter: "Glitch",
    enterSeconds: 0.15,
    enterStaggerSeconds: 0.03,
  },
  {
    id: "phosphor",
    name: "Phosphor",
    primary: "#72F29C",
    accent: "#D5FFE1",
    rail: "#5FD48B",
    live: "#FFC04D",
    alert: "#FF6B4A",
    text: "#BFFFD2",
    muted: "#66B882",
    halo: "#06130A",
    backplate: "#06130A",
    font: "IBMPlexMono-Medium",
    fontBold: "IBMPlexMono-SemiBold",
    fontScale: 0.96,
    uppercaseTitles: false,
    titleSpacing: 0,
    sizeCaption: 15,
    sizeBody: 17,
    sizeValue: 24,
    sizeHero: 40,
    railWidth: 2,
    railOpacity: 0.85,
    railTaper: 0,
    railBreak: 12,
    railSkew: 0,
    railIdle: 0.35,
    railDetail: "Scale",
    haloWidth: 0.18,
    haloOpacity: 0.85,
    patchOpacity: 0.4,
    patchFeather: 34,
    patchOpacityBright: 0.8,
    glowStrength: 0.15,
    controlHeight: 30,
    rowHeight: 22,
    gap: 5,
    alertSeconds: 8,
    backplateOpacity: 0.85,
    strokeWidth: 1,
    corner: "Square",
    cornerRadius: 0,
    barSegments: 20,
    enter: "TypeOn",
    enterSeconds: 0.4,
    enterStaggerSeconds: 0.05,
  },
];
