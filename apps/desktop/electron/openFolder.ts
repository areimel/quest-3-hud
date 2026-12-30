/** `open` is shell.openPath: it resolves with an error message, not a rejection, when it fails. */
export async function openFolder(open: (path: string) => Promise<string>, path: string): Promise<void> {
  const error = await open(path);
  if (error) throw new Error(`Could not open the folder: ${error}`);
}
