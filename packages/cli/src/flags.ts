// Command line flags from an input's JSON Schema, and the input object back from the flags.
import type { JsonSchema } from "@quest3hud/core/ops/types";
import { InvalidArgumentError, Option } from "commander";
import type { Command } from "commander";

import { propertiesOf } from "./inputHints.ts";

type Scalar = "string" | "number" | "integer" | "boolean" | "number-or-string";

export interface Field {
  property: string;
  /** Without the leading dashes. */
  flag: string;
  kind: Scalar | "array" | "json";
  /** For arrays. */
  itemKind?: Scalar;
  choices?: string[];
  required: boolean;
  help: string;
}

/** Names the command line uses for itself. A property with one of them gets `-value` added. */
const RESERVED = new Set(["json", "yes", "input", "tools", "no-tools", "help"]);

export function kebab(name: string): string {
  return name.replace(/([a-z0-9])([A-Z])/g, "$1-$2").replace(/_/g, "-").toLowerCase();
}

function scalarKind(schema: JsonSchema): Scalar | undefined {
  const type = schema["type"];
  if (Array.isArray(type)) {
    return type.every((t) => t === "string" || t === "number") ? "number-or-string" : undefined;
  }
  return type === "string" || type === "number" || type === "integer" || type === "boolean"
    ? type
    : undefined;
}

function choicesOf(schema: JsonSchema | undefined): string[] | undefined {
  const values = schema?.["enum"];
  return Array.isArray(values) && values.every((v) => typeof v === "string") ? values : undefined;
}

function fieldFor(property: string, schema: JsonSchema, required: boolean): Field {
  const items = schema["items"] as JsonSchema | undefined;
  const itemKind = schema["type"] === "array" && items ? scalarKind(items) : undefined;
  const kind = itemKind ? "array" : (scalarKind(schema) ?? "json");
  const choices = choicesOf(kind === "array" ? items : schema);
  let flag = kebab(property);
  if (RESERVED.has(flag)) flag += "-value";
  if (kind === "json") flag += "-json";

  const notes = [
    ...(required ? ["required"] : []),
    ...("default" in schema ? [`default: ${JSON.stringify(schema["default"])}`] : []),
    ...(kind === "array" ? ["repeat the flag or separate with commas; \\, is a comma"] : []),
    ...(kind === "array" && choices ? [`choices: ${choices.join(", ")}`] : []),
  ];
  const text = String(schema["description"] ?? "");
  return {
    property,
    flag,
    kind,
    ...(itemKind ? { itemKind } : {}),
    ...(choices ? { choices } : {}),
    required,
    help: notes.length ? `${text} (${notes.join("; ")})` : text,
  };
}

/** One field per property, leaving out those in `skip`. */
export function fieldsOf(schema: JsonSchema, skip: readonly string[] = []): Field[] {
  const required = new Set((schema["required"] ?? []) as string[]);
  return Object.entries(propertiesOf(schema))
    .filter(([name]) => !skip.includes(name))
    .map(([name, field]) => fieldFor(name, field, required.has(name)));
}

function parseScalar(text: string, kind: Scalar): unknown {
  if (kind === "string") return text;
  if (kind === "boolean") {
    if (text === "true" || text === "false") return text === "true";
    throw new InvalidArgumentError("Expected true or false.");
  }
  const number = text.trim() === "" ? Number.NaN : Number(text);
  if (kind === "number-or-string") return Number.isFinite(number) ? number : text;
  if (!Number.isFinite(number)) throw new InvalidArgumentError("Expected a number.");
  if (kind === "integer" && !Number.isInteger(number)) {
    throw new InvalidArgumentError("Expected a whole number.");
  }
  return number;
}

function parseItems(text: string, field: Field): unknown[] {
  return text
    .split(/(?<!\\),/)
    .map((part) => part.replaceAll("\\,", ",").trim())
    .filter((part) => part !== "")
    .map((part) => {
      if (field.choices && !field.choices.includes(part)) {
        throw new InvalidArgumentError(`Allowed values: ${field.choices.join(", ")}.`);
      }
      return parseScalar(part, field.itemKind ?? "string");
    });
}

function parseJson(text: string): unknown {
  try {
    return JSON.parse(text);
  } catch {
    throw new InvalidArgumentError("Expected JSON.");
  }
}

function optionFor(field: Field): Option {
  const { flag, kind, help } = field;
  if (kind === "boolean") return new Option(`--${flag}`, help);
  const option = new Option(`--${flag} <${kind === "json" ? "json" : "value"}>`, help);
  if (kind === "array") {
    return option.argParser((text, previous: unknown[] = []) => [
      ...previous,
      ...parseItems(text, field),
    ]);
  }
  if (kind === "json") return option.argParser(parseJson);
  if (field.choices) return option.choices(field.choices);
  return option.argParser((text) => parseScalar(text, kind));
}

/** Adds the flags. The returned function gives the input properties that were set. */
export function addFields(command: Command, fields: readonly Field[]): () => Record<string, unknown> {
  const added = fields.map((field) => {
    const option = optionFor(field);
    command.addOption(option);
    if (field.kind === "boolean") {
      command.addOption(new Option(`--no-${field.flag}`, `Set ${field.property} to false`));
    }
    return { field, attribute: option.attributeName() };
  });
  return () =>
    Object.fromEntries(
      added.flatMap(({ field, attribute }) => {
        const value: unknown = command.getOptionValue(attribute);
        return value === undefined ? [] : [[field.property, value]];
      }),
    );
}
