// Pure part of files.ts (no electron import, so tests can load it).

/**
 * A file name that is safe to hand a save dialog: the last path segment only, no control or reserved
 * characters, no leading/trailing dots or spaces, at most 120 characters. Falls back to `fallback`.
 */
export function safeFileName(raw: string, fallback = "export.json"): string {
  const last = raw.split(/[\\/]/).pop() ?? "";
  const cleaned = last.replace(/[\u0000-\u001f\u007f<>:"|?*]/g, "_").replace(/^[.\s]+|[.\s]+$/g, "").slice(0, 120).trim();
  return cleaned === "" ? fallback : cleaned;
}
