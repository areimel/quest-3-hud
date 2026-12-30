import { limits } from "@quest3hud/schema/contract";
import type { ScanDescription } from "@quest3hud/schema/documents/scan";
import { useId, type ComponentProps } from "react";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useMutation } from "../../data/ops";
import { useDraft } from "../../data/useDraft";
import { clampDetails, detailLines } from "./entryModel";

const { maxNameLength, maxCategoryLength, maxSummaryLength, maxDetails, maxDetailLength } = limits.scanDescription;

interface FieldProps {
  label: string;
  value: string;
  maxLength?: number;
  rows?: number;
  hint?: string;
  clean?(text: string): string;
  save(text: string): Promise<unknown>;
}

function Field({ label, value, maxLength, rows, hint, clean, save }: FieldProps) {
  const id = useId();
  const draft = useDraft(value, save);
  const props: ComponentProps<"input"> & ComponentProps<"textarea"> = {
    id,
    maxLength,
    value: draft.value,
    onChange: (e) => draft.set(clean ? clean(e.target.value) : e.target.value),
    ...draft.bind,
  };
  return (
    <div className="flex flex-col gap-1.5">
      <div className="flex items-baseline justify-between gap-2">
        <Label htmlFor={id}>{label}</Label>
        {hint && <span className="text-xs text-muted-foreground">{hint}</span>}
      </div>
      {rows ? <Textarea rows={rows} {...props} /> : <Input {...props} />}
    </div>
  );
}

export function DescriptionFields({ id, description }: { id: string; description: ScanDescription }) {
  const update = useMutation("catalog.update");
  return (
    <div className="flex flex-col gap-3">
      <Field label="Name" value={description.name} maxLength={maxNameLength} save={(name) => update.run({ id, name })} />
      <Field label="Category" value={description.category} maxLength={maxCategoryLength} save={(category) => update.run({ id, category })} />
      <Field label="Summary" rows={3} value={description.summary} maxLength={maxSummaryLength} save={(summary) => update.run({ id, summary })} />
      <Field
        label="Details"
        rows={4}
        hint={`One per line, up to ${maxDetails} of ${maxDetailLength} characters`}
        value={description.details.join("\n")}
        clean={clampDetails}
        save={(text) => update.run({ id, details: detailLines(text) })}
      />
    </div>
  );
}
