import type { OpInput, OpOutput } from "@quest3hud/core/ops/registry";

export type ProfileData = OpOutput<"profiles.get">;
export type Layout = ProfileData["layout"];
export type LayoutSection = Layout["sections"][number];
export type SectionId = LayoutSection["id"];
export type Rect = Layout["bounds"];
export type ProfileSummary = OpOutput<"profiles.list">["profiles"][number];
export type WidgetInfo = OpOutput<"profiles.listWidgets">["widgets"][number];
export type ThemeInfo = OpOutput<"profiles.listThemes">["themes"][number];

export type EditName =
  | "profiles.addWidget" | "profiles.removeWidget" | "profiles.moveWidget" | "profiles.reorderWidget"
  | "profiles.moveGroup" | "profiles.reorderGroup" | "profiles.mergeGroups" | "profiles.removeGroup";

/** One layout edit: the operation and its input. */
export type Command = { [N in EditName]: { name: N; input: OpInput<N> } }[EditName];

/** What is being dragged. */
export type DragSource =
  | { kind: "palette"; widget: string }
  | { kind: "widget"; widget: string; options: Record<string, string>; groupId: string; index: number; section: SectionId }
  | { kind: "group"; groupId: string; section: SectionId };

/** What it is dropped on. */
export type DropTarget =
  | { kind: "section"; section: SectionId }
  | { kind: "card"; section: SectionId; groupId: string; index: number };

export type Selection =
  | { kind: "widget"; groupId: string; index: number; widget: string }
  | { kind: "group"; groupId: string };
