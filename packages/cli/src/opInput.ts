// The input object of one call: `--input`, then the flags, then the secrets.
import { resolve } from "node:path";

import { OpError } from "@quest3hud/core/ops/errors";
import type { OpDescription } from "@quest3hud/core/ops/types";

import { pathInputs, propertiesOf, secretInputs } from "./inputHints.ts";
import type { Io } from "./io.ts";

export interface BuiltInput {
  input: Record<string, unknown>;
  /** Their values, so that they can be kept out of anything printed. */
  secrets: string[];
}

function parseObject(text: string): Record<string, unknown> {
  let value: unknown;
  try {
    value = JSON.parse(text);
  } catch {
    // The parser's message quotes the text, which may hold a key.
    throw new OpError("invalid", "--input is not valid JSON.");
  }
  if (typeof value !== "object" || value === null || Array.isArray(value)) {
    throw new OpError("invalid", "--input must be a JSON object.");
  }
  return value as Record<string, unknown>;
}

export async function buildInput(
  op: OpDescription,
  source: string | undefined,
  flags: Record<string, unknown>,
  io: Io,
): Promise<BuiltInput> {
  const fromStdin = source === "-";
  const given =
    source === undefined ? {} : parseObject(fromStdin ? await io.readStdin() : source);
  const secretNames = secretInputs(op);
  if (!fromStdin && secretNames.some((name) => name in given)) {
    throw new OpError(
      "invalid",
      `${secretNames.join(", ")} must not be passed as an argument. Use --input - or the prompt.`,
    );
  }
  const input: Record<string, unknown> = { ...given, ...flags };

  let stdinUsed = fromStdin;
  for (const name of secretNames) {
    if (name in input) continue;
    const required = ((op.inputSchema["required"] ?? []) as string[]).includes(name);
    const label = String(propertiesOf(op.inputSchema)[name]?.["description"] ?? name);
    let value = "";
    if (io.stdinIsTty) {
      value = await io.askSecret(`${label}${required ? "" : " (Enter to skip)"}: `);
    } else if (!stdinUsed) {
      value = await io.readStdin();
      stdinUsed = true;
    }
    if (value.trim()) input[name] = value.trim();
  }

  for (const name of pathInputs(op)) {
    const value = input[name];
    if (typeof value === "string" && value !== "") input[name] = resolve(value);
  }

  const secrets = secretNames.flatMap((name) =>
    typeof input[name] === "string" && input[name] !== "" ? [input[name] as string] : [],
  );
  return { input, secrets };
}
