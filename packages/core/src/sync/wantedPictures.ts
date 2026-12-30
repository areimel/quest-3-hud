// Which scan pictures the PC has to ask the headset for (protocol 5.8).
import type { Scan } from "@quest3hud/schema/documents/scan";
import type { DocumentStore } from "../ops/context.ts";
import type { FilePictureStore } from "../store/pictures.ts";

/** Ids of the stored scans that name a picture the PC does not have. */
export async function missingPictures(
  store: DocumentStore,
  pictures: FilePictureStore,
): Promise<string[]> {
  const missing: string[] = [];
  for (const { body } of await store.list<Scan>("scan")) {
    if (body.picture && !(await pictures.info(body.id))) missing.push(body.id);
  }
  return missing.sort();
}
