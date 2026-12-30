import { useRef } from "react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from "@/components/ui/select";
import { useMutation } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { identityOf, type GroupView, type WidgetView } from "./groups";
import { widgetDescription, widgetName } from "./names";
import { canSaveOption, optionControl, optionInput, optionLabel, type OptionInfo } from "./optionControl";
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
          // By widget as well as place, so a draft never carries over to another one.
          key={`${profileId}:${groupId}:${index}:${identityOf(view, option.key)}:${option.key}`}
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
  return (
    <div className="flex flex-col gap-1">
      <Label htmlFor={id}>{optionLabel(option.key)}</Label>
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
