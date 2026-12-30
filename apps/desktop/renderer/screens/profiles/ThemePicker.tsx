import type { ThemeId } from "@quest3hud/schema/contract";
import { cn } from "@/lib/utils";
import { useMutation, useOp } from "../../data/ops";
import type { ProfileData, ThemeInfo } from "./types";

const COLOURS = ["primary", "accent", "live", "alert", "text"] as const;

export function ThemePicker({ profile }: { profile: ProfileData["profile"] }) {
  const { data } = useOp("profiles.listThemes");
  const set = useMutation("profiles.setTheme");
  return (
    <fieldset className="flex flex-col gap-1.5">
      <legend className="mb-1.5">Theme</legend>
      {data?.themes.map((theme) => (
        <label
          key={theme.id}
          className={cn(
            "flex cursor-pointer items-center gap-2 rounded-md border p-2 has-focus-visible:ring-2 has-focus-visible:ring-ring",
            profile.themeId === theme.id && "border-ring bg-accent",
          )}
        >
          <input
            type="radio"
            name="theme"
            className="sr-only"
            checked={profile.themeId === theme.id}
            onChange={() => set.run({ profileId: profile.id, themeId: theme.id as ThemeId })}
          />
          <span className="flex-1">{theme.name}</span>
          <Swatches theme={theme} />
        </label>
      ))}
    </fieldset>
  );
}

/** The theme's own colours, which are data and not the app's palette. */
function Swatches({ theme }: { theme: ThemeInfo }) {
  return (
    <span aria-hidden="true" className="flex gap-1 rounded border p-1" style={{ background: theme.backplate }}>
      {COLOURS.map((key) => <span key={key} className="size-3 rounded-full" style={{ background: theme[key] }} />)}
    </span>
  );
}
