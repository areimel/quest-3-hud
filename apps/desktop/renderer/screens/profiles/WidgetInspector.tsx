import { useRef } from "react";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useMutation } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { identityOf, type GroupView, type WidgetView } from "./groups";
import { widgetDescription, widgetName } from "./names";
import { canSaveOption, optionControl, optionInput, optionLabel, toggleChoice, type OptionInfo } from "./optionControl";
import type { Selection, WidgetInfo } from "./types";

interface Props {
  profileId: string;
  view: WidgetView;
  /** The newest layout, read when a waiting save runs. */
  groups: { readonly current: readonly GroupView[] };
  widgets: readonly WidgetInfo[];
  onSelect(selection: Selection): void;
}

export function WidgetInspector({ profileId, view, groups, widgets, onSelect }: Props) {
  const set = useMutation("profiles.setWidgetOption");
  const { groupId, index } = view;
  const info = widgets.find((w) => w.id === view.widget);
  return (
    <div className="flex flex-col gap-3">
      <div>
        <h2 className="font-semibold">{widgetName(widgets, view.widget)}</h2>
        <p className="text-xs text-muted-foreground">{widgetDescription(view.widget)}</p>
      </div>
      {info?.options.map((option) => (
        <Option
          // By widget as well as place, so a draft never carries over to another one. Without the
          // options shown here: changing one must not close or unfocus the others.
          key={`${profileId}:${groupId}:${index}:${identityOf(view, info.options.map((o) => o.key))}:${option.key}`}
          option={option}
          view={view}
          groups={groups}
          save={(value) => set.run({ profileId, groupId, index, key: option.key, value })}
        />
      ))}
      <Button variant="outline" size="sm" onClick={() => onSelect({ kind: "group", groupId })}>Select its group</Button>
    </div>
  );
}

interface OptionProps {
  option: OptionInfo;
  view: WidgetView;
  groups: Props["groups"];
  save(value: string): Promise<unknown>;
}

function Option({ option, view, groups, save }: OptionProps) {
  const stored = view.options[option.key];
  const sent = useRef<string[]>([]);
  // A save that waited runs with the `view` it was typed on, and is dropped if that has moved.
  const commit = (value: string) => {
    if (!canSaveOption(view, groups.current, option.key, sent.current)) return Promise.resolve(false);
    sent.current.push(value);
    return save(value);
  };
  const control = optionControl(option, stored);
  const id = `option-${option.key}`;
  if (control.kind === "multiple") return <MultipleOption id={id} option={option} value={stored ?? ""} save={commit} />;
  return (
    <div className="flex flex-col gap-1">
      <Label htmlFor={id}>{optionLabel(option)}</Label>
      {control.kind === "select" ? (
        <Select value={control.value} onValueChange={(choice) => commit(optionInput(choice))}>
          <SelectTrigger id={id} className="w-full"><SelectValue /></SelectTrigger>
          <SelectContent>
            {control.choices.map((c) => <SelectItem key={c.value} value={c.value}>{c.label}</SelectItem>)}
          </SelectContent>
        </Select>
      ) : (
        <TextOption id={id} value={control.value} save={commit} />
      )}
      <p className="text-xs text-muted-foreground">{option.meaning}</p>
    </div>
  );
}

function TextOption({ id, value, save }: { id: string; value: string; save(value: string): Promise<unknown> }) {
  const draft = useDraft(value, save);
  return <Input id={id} value={draft.value} onChange={(e) => draft.set(e.target.value)} {...draft.bind} />;
}

interface MultipleProps {
  id: string;
  option: OptionInfo;
  value: string;
  save(value: string): Promise<unknown>;
}

/** Tick boxes over one draft, so that a quick second tick builds on the first one. */
function MultipleOption({ id, option, value, save }: MultipleProps) {
  const draft = useDraft(value, save);
  const control = optionControl(option, draft.value);
  if (control.kind !== "multiple") return null;
  return (
    <fieldset
      // Focusable, so that pressing a label or a gap does not count as leaving the group.
      tabIndex={-1}
      className="flex flex-col gap-1 outline-none"
      aria-describedby={`${id}-meaning`}
      onFocus={draft.bind.onFocus}
      onBlur={(e) => { if (!e.currentTarget.contains(e.relatedTarget)) draft.bind.onBlur(); }}
    >
      <legend className="mb-1 text-sm font-medium">{optionLabel(option)}</legend>
      <div className="grid grid-cols-2 gap-x-3 gap-y-1.5">
        {control.choices.map((c) => (
          <Label key={c.value} className="font-normal">
            <Checkbox
              checked={c.checked}
              disabled={c.locked}
              onCheckedChange={(ticked) => draft.set(toggleChoice(option, draft.value, c.value, ticked === true))}
            />
            {c.label}
          </Label>
        ))}
      </div>
      <p id={`${id}-meaning`} className="text-xs text-muted-foreground">{option.meaning}</p>
    </fieldset>
  );
}
