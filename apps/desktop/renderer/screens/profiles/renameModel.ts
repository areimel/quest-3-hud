/** The name a rename field sends when it closes, or null to leave the profile as it is. */
export function nameToSave(original: string, typed: string | null): string | null {
  const name = typed?.trim();
  return name && name !== original.trim() ? name : null;
}
