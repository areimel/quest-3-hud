/** The `## ` heading texts of THIRD_PARTY_NOTICES.md, in order. */
export function noticeTitles(md: string): string[] {
  return md.split(/\r?\n/).flatMap((line) => {
    const m = /^##\s+(.+?)\s*$/.exec(line);
    return m ? [m[1]] : [];
  });
}
