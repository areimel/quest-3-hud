import { BatteryMedium, Box, Clock, CloudSun, Compass, Gauge, NotebookText, Timer, type LucideIcon } from "lucide-react";
import type { GroupView } from "./groups";
import type { SectionId, WidgetInfo } from "./types";

// `profiles.listWidgets` has no description or icon.
const WIDGETS: Record<string, { icon: LucideIcon; description: string }> = {
  clock: { icon: Clock, description: "Time and date." },
  timers: { icon: Timer, description: "Countdown, stopwatch and Pomodoro." },
  battery: { icon: BatteryMedium, description: "Headset battery level." },
  notes: { icon: NotebookText, description: "One of your note lists." },
  weather: { icon: CloudSun, description: "Current weather for your place." },
  heading: { icon: Compass, description: "Which way you are facing." },
  resources: { icon: Gauge, description: "Headset load, memory, temperature and network." },
};

export const widgetIcon = (id: string): LucideIcon => WIDGETS[id]?.icon ?? Box;
export const widgetDescription = (id: string): string => WIDGETS[id]?.description ?? "";
export const widgetName = (widgets: readonly WidgetInfo[], id: string): string =>
  widgets.find((w) => w.id === id)?.name ?? id;

/** "TopLeft" reads "Top left". */
export const sectionName = (id: SectionId): string =>
  id.replace("Center", "Centre").replace(/(?<=[a-z])([A-Z])/g, (letter) => ` ${letter.toLowerCase()}`);

export const groupName = (widgets: readonly WidgetInfo[], group: GroupView): string =>
  `${sectionName(group.section)}: ${group.widgets.map((w) => widgetName(widgets, w.widget)).join(", ")}`;
