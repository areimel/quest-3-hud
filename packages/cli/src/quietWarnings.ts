// Imported first by the entry: node:sqlite prints an ExperimentalWarning when it loads. Only that
// one warning is dropped; every other warning and error goes through as usual.
const emit = process.emitWarning.bind(process) as (warning: string | Error, ...rest: unknown[]) => void;

process.emitWarning = ((warning: string | Error, ...rest: unknown[]) => {
  const option = rest[0];
  const type =
    typeof option === "string" ? option : (option as { type?: string } | undefined)?.type;
  if (type === "ExperimentalWarning" && String(warning).includes("SQLite")) return;
  emit(warning, ...rest);
}) as typeof process.emitWarning;
