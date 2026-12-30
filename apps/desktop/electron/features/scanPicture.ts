// Answers the picture addresses of shared/scanPicture.ts. No electron import, so tests can load it.
import { readFile } from "node:fs/promises";
import { APP_HOST } from "../../shared/csp";
import { scanIdFromPath } from "../../shared/scanPicture";

/** The file of a saved scan's picture, or null. */
export type FindPicture = (scanId: string) => Promise<string | null>;

const plain = (status: number): Response => new Response(null, { status });

export async function servePicture(rawUrl: string, method: string, find: FindPicture): Promise<Response> {
  if (method !== "GET" && method !== "HEAD") return plain(405);
  const url = new URL(rawUrl);
  const id = url.hostname === APP_HOST ? scanIdFromPath(url.pathname) : null;
  if (!id) return plain(404);
  try {
    const file = await find(id);
    if (!file) return plain(404);
    const body = method === "HEAD" ? null : new Uint8Array(await readFile(file));
    return new Response(body, {
      status: 200,
      headers: { "Content-Type": "image/jpeg", "X-Content-Type-Options": "nosniff", "Cache-Control": "no-cache" },
    });
  } catch {
    return plain(404);   // no such scan, service unavailable, or the file has gone
  }
}
