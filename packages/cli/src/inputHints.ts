// What the JSON Schema of an input does not say but the command line must know. The only place
// in this package that names operations; a marker on the schema field replaces an entry here.
import type { JsonSchema, OpDescription } from "@quest3hud/core/ops/types";

/** Values that must not be typed as arguments, where the shell's history would keep them. */
const SECRET_INPUTS: Readonly<Record<string, readonly string[]>> = {};

/** File system paths. The host runs elsewhere, so a relative one is resolved before sending. */
const PATH_INPUTS: Readonly<Record<string, readonly string[]>> = {
  "catalog.export": ["directory"],
};

export function propertiesOf(schema: JsonSchema): Record<string, JsonSchema> {
  return (schema["properties"] ?? {}) as Record<string, JsonSchema>;
}

/** Listed above, or marked `writeOnly` on the schema. */
export function secretInputs(op: OpDescription): string[] {
  return Object.entries(propertiesOf(op.inputSchema))
    .filter(([name, field]) => field["writeOnly"] === true || SECRET_INPUTS[op.name]?.includes(name))
    .map(([name]) => name);
}

export function pathInputs(op: OpDescription): readonly string[] {
  return PATH_INPUTS[op.name] ?? [];
}
