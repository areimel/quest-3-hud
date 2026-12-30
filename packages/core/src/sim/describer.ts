// The headset's Scan server requests, copied from Core/Scan/DescriberApi.cs and DescriberReply.cs:
// the same request bytes, and the same reading of what comes back.
import { protocol } from "@quest3hud/schema/contract";
import { cleanScanDescription } from "@quest3hud/schema/documents/scan";
import type { ScanDescription } from "@quest3hud/schema/documents/scan";
import { trim, truncate } from "@quest3hud/schema/text";

import type { Transport } from "./transport.ts";

export interface DescriberSettings {
  serverUrl: string;
  model: string;
  apiKey: string;
  enabled: boolean;
}

export type DescribeResult =
  | { ok: true; status: number; description: ScanDescription }
  | { ok: false; status: number; error: string };

export interface TestResult {
  ok: boolean;
  status: number;
  message: string;
}

const DESCRIBE_TIMEOUT_MS = 90_000;
const TEST_TIMEOUT_MS = 10_000;
const DEFAULT_MODEL = "default";

const INSTRUCTION =
  "You identify the main object in a photo for a heads-up display. " +
  "Reply only with JSON holding name, category, summary and details. " +
  "Use plain, factual language. The summary is at most two sentences. " +
  "Details are up to four short lines of practical facts, such as material, " +
  "typical use, safety or care. If you are unsure, say so.";

export function buildDescribeRequest(model: string, jpeg: Uint8Array, detectorLabel = ""): string {
  const label = trim(detectorLabel);
  let question = "Identify the main object in this photo.";
  if (label) question += ` The on-device detector guessed "${label}". Treat that as a hint which may be wrong.`;
  const text = { type: "string" };
  return JSON.stringify({
    model: trim(model) || DEFAULT_MODEL,
    messages: [
      { role: "system", content: INSTRUCTION },
      {
        role: "user",
        content: [
          { type: "image_url", image_url: { url: `data:image/jpeg;base64,${Buffer.from(jpeg).toString("base64")}` } },
          { type: "text", text: question },
        ],
      },
    ],
    response_format: {
      type: "json_schema",
      json_schema: {
        name: "scan_description",
        strict: true,
        schema: {
          type: "object",
          properties: { name: text, category: text, summary: text, details: { type: "array", items: text } },
          required: ["name", "category", "summary", "details"],
          additionalProperties: false,
        },
      },
    },
    max_tokens: 400,
    temperature: 0.2,
    stream: false,
  });
}

type Json = Record<string, unknown>;

const object = (value: unknown): Json | undefined =>
  typeof value === "object" && value !== null && !Array.isArray(value) ? (value as Json) : undefined;
const scalar = (value: unknown): string =>
  typeof value === "string" || typeof value === "number" || typeof value === "boolean" ? String(value) : "";

function parseObject(body: string): Json | undefined {
  try {
    return object(JSON.parse(body));
  } catch {
    return undefined;
  }
}

/** The reason in an error report, or undefined when the body is none. */
function errorReason(root: Json): string | undefined {
  let token: unknown = root["error"] ?? root["detail"];
  if (token === undefined || token === null) return undefined;
  if (Array.isArray(token)) token = token[0];
  const nested = object(token);
  if (nested) token = nested["message"] ?? nested["msg"];
  const text = scalar(token).replace(/\s+/g, " ").trim() || "Server error";
  return text.length > 100 ? `${truncate(text, 97)}...` : text;
}

function failure(status: number, body: string): string {
  if (status === 401 || status === 403) return "The server refused the API key.";
  if (status >= 300 && status <= 399) return "The server redirected. Check the address.";
  const root = parseObject(body);
  const reason = root && errorReason(root);
  return reason ?? (status === 404 ? "The server has no such address or model." : `Server error ${status}.`);
}

/** Models wrap JSON in fences, chatter or a reasoning block; only the object is kept. */
function readDescription(content: string): ScanDescription | undefined {
  const thought = content.toLowerCase().lastIndexOf("</think>");
  const answer = thought >= 0 ? content.slice(thought + "</think>".length) : content;
  const start = answer.indexOf("{");
  const end = answer.lastIndexOf("}");
  if (start < 0 || end <= start) return undefined;
  const json = parseObject(answer.slice(start, end + 1));
  if (!json) return undefined;
  const field = (name: string) => Object.entries(json).find(([key]) => key.toLowerCase() === name)?.[1];
  const details = field("details");
  return cleanScanDescription({
    name: scalar(field("name")),
    category: scalar(field("category")),
    summary: scalar(field("summary")),
    details: (Array.isArray(details) ? details : [details]).map(scalar),
  });
}

export function readDescribeReply(status: number, body: string): DescribeResult {
  const fail = (error: string): DescribeResult => ({ ok: false, status, error });
  if (status < 200 || status > 299) return fail(failure(status, body));
  if (!body.trim()) return fail("Empty response");
  const root = parseObject(body);
  if (!root) return fail("Unreadable response");
  const reason = errorReason(root);
  if (reason !== undefined) return fail(reason);
  const choice = object(Array.isArray(root["choices"]) ? root["choices"][0] : undefined);
  const message = object(choice?.["message"]);
  if (!choice || !message) return fail("No reply in response");
  const parts = message["content"];
  const content = Array.isArray(parts) ? parts.map((part) => scalar(object(part)?.["text"])).join("") : scalar(parts);
  const description = readDescription(content);
  const { name, category, summary, details } = description ?? {};
  if (!description || !(name || category || summary || details?.length)) {
    return fail(scalar(choice["finish_reason"]) === "length" ? "Reply was cut off" : "No description in the reply");
  }
  return { ok: true, status, description };
}

export function readModelsReply(status: number, body: string, model: string): TestResult {
  const result = (ok: boolean, message: string): TestResult => ({ ok, status, message });
  if (status < 200 || status > 299) return result(false, failure(status, body));
  const models = parseObject(body)?.["data"];
  if (!Array.isArray(models)) return result(false, "That address is not a model server.");
  if (!model || model === DEFAULT_MODEL) return result(true, "Connected.");
  return models.some((entry) => object(entry)?.["id"] === model)
    ? result(true, "Connected. Model found.")
    : result(false, "Connected, but that model is not listed.");
}

export async function requestDescription(
  transport: Transport,
  settings: DescriberSettings,
  jpeg: Uint8Array,
  hintLabel?: string,
): Promise<DescribeResult> {
  const { status, body } = await transport.request(`${settings.serverUrl}/v1/chat/completions`, {
    method: "POST",
    headers: { "content-type": "application/json", authorization: `Bearer ${settings.apiKey}` },
    body: buildDescribeRequest(settings.model, jpeg, hintLabel),
    timeoutMs: DESCRIBE_TIMEOUT_MS,
    maxBytes: protocol.maxDescriberReplyBytes,
  });
  return readDescribeReply(status, body.toString("utf8"));
}

export async function requestModels(transport: Transport, settings: DescriberSettings): Promise<TestResult> {
  const { status, body } = await transport.request(`${settings.serverUrl}/v1/models`, {
    method: "GET",
    headers: { authorization: `Bearer ${settings.apiKey}` },
    timeoutMs: TEST_TIMEOUT_MS,
    maxBytes: protocol.maxDescriberReplyBytes,
  });
  return readModelsReply(status, body.toString("utf8"), settings.model);
}
