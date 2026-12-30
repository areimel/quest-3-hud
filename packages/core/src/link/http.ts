// What every HTTP request goes through: who may ask (protocol 2), capped bodies and replies.
import type { IncomingMessage, ServerResponse } from "node:http";
import { isIP } from "node:net";
import { isLocalHost } from "@quest3hud/schema/link/pairUri";

export function isAllowedRemote(address: string | undefined): boolean {
  return address !== undefined && isLocalHost(address);
}

/** An IP literal or `localhost`, with or without a port: a name would allow DNS rebinding. */
export function isAllowedHostHeader(header: string | undefined): boolean {
  const match = /^(?:\[([^\]]*)\]|([^:[\]]*))(?::\d{1,5})?$/.exec(header ?? "");
  if (!match) return false;
  const [, bracketed, plain = ""] = match;
  if (bracketed !== undefined) return isIP(bracketed) === 6;
  return isIP(plain) === 4 || plain.toLowerCase() === "localhost";
}

/** A web page is asking, or the Host header is a name. */
export function isForbiddenRequest(request: IncomingMessage): boolean {
  return request.headers.origin !== undefined || !isAllowedHostHeader(request.headers.host);
}

/**
 * The whole body, or null as soon as it is over the limit. The rest of an oversized body is
 * thrown away unread; answer with `sendError`, which then closes the connection.
 */
export function readBody(request: IncomingMessage, maxBytes: number): Promise<Buffer | null> {
  return new Promise((resolve, reject) => {
    const chunks: Buffer[] = [];
    let size = 0;
    const tooLarge = () => {
      request.removeAllListeners("data");
      request.resume();
      resolve(null);
    };
    if (Number(request.headers["content-length"] ?? 0) > maxBytes) return tooLarge();
    request.on("data", (chunk: Buffer) => {
      size += chunk.length;
      if (size > maxBytes) tooLarge();
      else chunks.push(chunk);
    });
    request.on("end", () => resolve(Buffer.concat(chunks)));
    request.on("error", reject);
    request.on("close", () => reject(new Error("The request was cut off.")));
  });
}

export function send(
  response: ServerResponse,
  status: number,
  body?: Uint8Array | string,
  headers: Record<string, string | number> = {},
): void {
  if (response.headersSent || response.destroyed) return;
  // With part of the request still unread, the connection cannot be used again.
  if (!response.req.complete) response.setHeader("connection", "close");
  response.writeHead(status, {
    ...headers,
    ...(body === undefined ? {} : { "content-length": Buffer.byteLength(body) }),
  });
  response.end(body);
}

export function sendJson(response: ServerResponse, status: number, body: unknown): void {
  send(response, status, JSON.stringify(body), { "content-type": "application/json" });
}

export function sendError(
  response: ServerResponse,
  status: number,
  type: string,
  message: string,
): void {
  sendJson(response, status, { error: { message, type } });
}
