import { z } from "zod";
import { aiOps } from "./ai.ts";
import { catalogOps } from "./catalog.ts";
import { chatOps } from "./chat.ts";
import { withStoreLock } from "./context.ts";
import type { OpContext } from "./context.ts";
import { OpError } from "./errors.ts";
import { linkOps } from "./link.ts";
import { notesOps } from "./notes.ts";
import { pairOps } from "./pair.ts";
import { prefsOps } from "./prefs.ts";
import { profileOps } from "./profiles.ts";
import { settingsOps } from "./settings.ts";
import { timerOps } from "./timer.ts";
import { surfaces } from "./types.ts";
import type { JsonSchema, Op, OpDescription, Surface } from "./types.ts";
import { weatherOps } from "./weather.ts";

export interface SurfaceException {
  surface: Surface;
  /** An operation name, or `group.*`. */
  match: string;
  reason: string;
}

/**
 * The only operations missing from a surface. Every surface offers every other one; the CLI
 * package's parity test reads this list.
 */
export const surfaceExceptions: readonly SurfaceException[] = [
  { surface: "chat", match: "pair.start", reason: "returns the pairing secret and code" },
  { surface: "mcp", match: "pair.start", reason: "the pairing secret would pass through the calling model" },
  { surface: "chat", match: "ai.setKey", reason: "takes an API key" },
  { surface: "mcp", match: "ai.setKey", reason: "an API key would pass through the calling model" },
  { surface: "chat", match: "chat.*", reason: "would drive the assistant itself" },
  { surface: "chat", match: "catalog.export", reason: "writes files to a folder the caller names" },
];

export interface InvokeResult<T = unknown> {
  output: T;
  /** The operation is one that changes something, so a view may need refreshing. */
  mutated: boolean;
}

function isOffered(name: string, surface: Surface, exceptions: readonly SurfaceException[]) {
  return !exceptions.some(
    (e) =>
      e.surface === surface &&
      (e.match.endsWith(".*") ? name.startsWith(e.match.slice(0, -1)) : e.match === name),
  );
}

/** Names of fields, at any depth of plain objects, that lack a description. */
function undescribed(schema: JsonSchema, prefix = ""): string[] {
  const fields = (schema["properties"] ?? {}) as Record<string, JsonSchema>;
  return Object.entries(fields).flatMap(([key, field]) => [
    ...(field["description"] ? [] : [prefix + key]),
    ...undescribed(field, `${prefix}${key}.`),
  ]);
}

function describe(op: Op, exceptions: readonly SurfaceException[]): OpDescription {
  const [group = "", verb = ""] = op.name.split(".");
  return {
    name: op.name,
    group,
    verb,
    toolName: `${group}_${verb}`,
    summary: op.summary,
    inputSchema: z.toJSONSchema(op.input, { io: "input" }) as JsonSchema,
    outputSchema: z.toJSONSchema(op.output, { io: "output" }) as JsonSchema,
    mutates: op.mutates,
    destructive: op.destructive,
    streams: op.streams ?? false,
    surfaces: surfaces.filter((s) => isOffered(op.name, s, exceptions)),
  };
}

function problems(error: z.ZodError): string {
  return error.issues
    .map((issue) => (issue.path.length ? `${issue.path.join(".")}: ` : "") + issue.message)
    .join("; ");
}

async function runChecked(ctx: OpContext, op: Op, rawInput: unknown): Promise<unknown> {
  const input = op.input.safeParse(rawInput ?? {});
  if (!input.success) throw new OpError("invalid", problems(input.error));
  const work = async () => op.run(ctx, input.data);
  const result =
    op.mutates && !op.slow && !op.streams ? await withStoreLock(ctx.store, work) : await work();
  const output = op.output.safeParse(result);
  if (!output.success) {
    ctx.log.error("Operation output did not match its schema", {
      op: op.name,
      problems: problems(output.error),
    });
    throw new OpError("unavailable", `${op.name} returned an unexpected result.`);
  }
  return output.data;
}

export function createRegistry(
  ops: readonly Op[],
  exceptions: readonly SurfaceException[] = surfaceExceptions,
) {
  const byName = new Map<string, Op>();
  for (const op of ops) {
    if (!/^[a-z]+\.[a-zA-Z]+$/.test(op.name)) throw new Error(`Bad operation name: ${op.name}`);
    if (byName.has(op.name)) throw new Error(`Duplicate operation name: ${op.name}`);
    if (op.destructive && !op.mutates) throw new Error(`${op.name} is destructive but not mutating`);
    const missing = undescribed(z.toJSONSchema(op.input, { io: "input" }) as JsonSchema);
    if (missing.length) {
      throw new Error(`${op.name}: input fields without .describe(): ${missing.join(", ")}`);
    }
    byName.set(op.name, op);
  }

  const getOp = (name: string): Op | undefined => byName.get(name);

  return {
    ops,
    getOp,
    opsFor: (surface: Surface): Op[] =>
      ops.filter((op) => isOffered(op.name, surface, exceptions)),
    describeOps: (): OpDescription[] => ops.map((op) => describe(op, exceptions)),
    /** Throws only OpError. */
    async invoke(ctx: OpContext, name: string, rawInput?: unknown): Promise<InvokeResult> {
      const op = getOp(name);
      if (!op) throw new OpError("not_found", `There is no operation called ${name}.`);
      try {
        return { output: await runChecked(ctx, op, rawInput), mutated: op.mutates };
      } catch (error) {
        if (error instanceof OpError) throw error;
        // The message of an unknown error may quote a key or a body, so only the trace is logged.
        const trace = error instanceof Error ? (error.stack ?? "") : "";
        ctx.log.error("Operation failed", {
          op: name,
          error: error instanceof Error ? error.name : typeof error,
          trace: trace.split("\n").filter((line) => /^\s+at /.test(line)).join("\n"),
        });
        throw new OpError("unavailable", `${name} failed unexpectedly. See the log.`);
      }
    },
  };
}

const listed = [
  ...profileOps,
  ...notesOps,
  ...timerOps,
  ...weatherOps,
  ...prefsOps,
  ...catalogOps,
  ...pairOps,
  ...linkOps,
  ...aiOps,
  ...chatOps,
  ...settingsOps,
] as const;

type ListedOp = (typeof listed)[number];
export type OpName = ListedOp["name"];
export type OpInput<N extends OpName> = z.input<Extract<ListedOp, { name: N }>["input"]>;
export type OpOutput<N extends OpName> = z.output<Extract<ListedOp, { name: N }>["output"]>;

export const allOps: readonly Op[] = listed;

const registry = createRegistry(allOps);

export const getOp = registry.getOp;
export const opsFor = registry.opsFor;
export const describeOps = registry.describeOps;

export function invoke<N extends string>(
  ctx: OpContext,
  name: N,
  rawInput?: unknown,
): Promise<InvokeResult<N extends OpName ? OpOutput<N> : unknown>> {
  return registry.invoke(ctx, name, rawInput) as Promise<
    InvokeResult<N extends OpName ? OpOutput<N> : unknown>
  >;
}
