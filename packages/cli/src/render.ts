// Any operation's output as text for a person. No per-operation formatting.

type Data = Record<string, unknown>;

const isRecord = (value: unknown): value is Data =>
  typeof value === "object" && value !== null && !Array.isArray(value);

const isScalar = (value: unknown) => value === null || typeof value !== "object";

/** Text from the headset or a model must not be able to drive the terminal. */
export function printable(text: string): string {
  return text.replace(/[\u0000-\u0008\u000b-\u001f\u007f-\u009f]/g, "");
}

const scalar = (value: unknown) => (value === null ? "-" : printable(String(value)));
const cell = (value: unknown) => (value === undefined ? "" : scalar(value).replace(/\s+/g, " "));
const indent = (lines: string[], by = "  ") => lines.map((line) => by + line);

/** `key: value`, or the value indented under the key when it needs more than a line. */
function entry(key: string, value: unknown): string[] {
  if (Array.isArray(value) && value.length === 0) return [`${key}: (none)`];
  if (isRecord(value) && Object.keys(value).length === 0) return [`${key}: (none)`];
  if (isScalar(value) && !scalar(value).includes("\n")) return [`${key}: ${scalar(value)}`];
  return [`${key}:`, ...indent(lines(value))];
}

/** Scalar fields become columns; what is nested follows its row. `#` counts from 0, as inputs do. */
function table(rows: Data[]): string[] {
  const columns = [
    ...new Set(rows.flatMap((row) => Object.keys(row).filter((key) => isScalar(row[key])))),
  ];
  const cells = [
    ["#", ...columns],
    ...rows.map((row, index) => [
      String(index),
      ...columns.map((key) => (isScalar(row[key]) ? cell(row[key]) : "")),
    ]),
  ];
  const widths = cells[0]!.map((_, column) =>
    cells.reduce((width, row) => Math.max(width, row[column]!.length), 0),
  );
  const [header = "", ...body] = cells.map((row) =>
    row.map((text, column) => text.padEnd(widths[column]!)).join("  ").trimEnd(),
  );
  return [
    header,
    ...body.flatMap((line, index) => [
      line,
      ...Object.entries(rows[index]!)
        .filter(([, value]) => !isScalar(value))
        .flatMap(([key, value]) => indent(entry(key, value), "    ")),
    ]),
  ];
}

function lines(value: unknown): string[] {
  if (isScalar(value)) return scalar(value).split("\n");
  if (Array.isArray(value)) {
    if (value.length && value.every(isRecord)) return table(value);
    return value.flatMap((item) => {
      const [first = "", ...rest] = lines(item);
      return [`- ${first}`, ...indent(rest)];
    });
  }
  return Object.entries(value as Data).flatMap(([key, field]) =>
    field === undefined ? [] : entry(key, field),
  );
}

export function render(value: unknown): string {
  return `${lines(value).join("\n")}\n`;
}
