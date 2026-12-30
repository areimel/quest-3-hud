// The assistant: threads, streamed replies, confirmation of destructive tools and stopping.
import { CHAT_CONFIRM_TIMEOUT_MS } from "@quest3hud/schema/chat";
import { flat } from "@quest3hud/schema/text";
import { isStepCount, streamText } from "ai";
import type { LanguageModel, ModelMessage } from "ai";

import type { ChatControl, ChatMessage, OpContext, ToolStopReason } from "../ops/context.ts";
import { OpError } from "../ops/errors.ts";
import { DEFAULT_TITLE } from "../store/chat.ts";
import type { ChatStore } from "../store/chat.ts";
import { appRegistry, registryTools } from "./chatTools.ts";
import type { Answer, ToolRegistry } from "./chatTools.ts";
import { AiError, failureFields, providerError } from "./errors.ts";
import { resolveModel } from "./models.ts";
import type { ModelDeps } from "./models.ts";
import { systemPrompt } from "./systemPrompt.ts";

export const MAX_STEPS = 10;
/**
 * How long a provider may send nothing, before its first output and between outputs. Tools and
 * confirmations do not count. Long enough for a local model to load.
 */
export const CHAT_IDLE_TIMEOUT_MS = 180_000;
const HISTORY_MESSAGES = 40;
const MAX_OUTPUT_TOKENS = 16_000;
const TITLE_LENGTH = 60;

export interface ChatControlDeps extends ModelDeps {
  persistence: ChatStore;
  registry?: ToolRegistry;
  confirmTimeoutMs?: number;
}

interface Run {
  abort: AbortController;
  /** Calls waiting for the person, by tool call id. */
  waiting: Map<string, (answer: Answer) => void>;
  /** The thread was deleted, so nothing more is saved. */
  deleted: boolean;
}

type ToolCalls = NonNullable<ChatMessage["toolCalls"]>;

function history(messages: ChatMessage[]): ModelMessage[] {
  const recent = messages.filter((m) => m.text).slice(-HISTORY_MESSAGES);
  // A conversation sent to a provider starts with the person.
  const first = recent.findIndex((m) => m.role === "user");
  return recent.slice(Math.max(first, 0)).map((m) => ({ role: m.role, content: m.text }));
}

export function createChatControl(deps: ChatControlDeps): ChatControl {
  const { persistence, registry = appRegistry } = deps;
  const confirmTimeoutMs = deps.confirmTimeoutMs ?? CHAT_CONFIRM_TIMEOUT_MS;
  const running = new Map<string, Run>();

  function stop(run: Run): void {
    run.abort.abort();
    for (const answer of [...run.waiting.values()]) answer("stopped");
  }

  function ask(run: Run, toolCallId: string, emit: () => void): Promise<Answer> {
    if (run.abort.signal.aborted) return Promise.resolve("stopped");
    return new Promise((resolve) => {
      const answer = (given: Answer) => {
        clearTimeout(timer);
        run.waiting.delete(toolCallId);
        resolve(given);
      };
      const timer = setTimeout(answer, confirmTimeoutMs, "timedOut");
      // Registered before the event: a listener may answer while it is being emitted.
      run.waiting.set(toolCallId, answer);
      emit();
    });
  }

  async function reply(
    ctx: OpContext,
    threadId: string,
    run: Run,
    model: LanguageModel,
    messages: ModelMessage[],
  ): Promise<ChatMessage> {
    let text = "";
    let gap = false;
    const calls: ToolCalls = [];
    const say = (delta: string) => {
      const added = gap && text ? `\n\n${delta}` : delta;
      gap = false;
      text += added;
      ctx.emit({ type: "chat.delta", threadId, text: added });
    };
    const called = (toolCallId: string, name: string, input: unknown) => {
      calls.push({ toolCallId, name });
      ctx.emit({ type: "chat.toolCall", threadId, toolCallId, name, input });
    };
    const finished = (toolCallId: string, ok: boolean, result: unknown, reason?: ToolStopReason) => {
      const call = calls.find((c) => c.toolCallId === toolCallId);
      if (call) call.ok = ok;
      const why = reason ? { reason } : {};
      ctx.emit({ type: "chat.toolResult", threadId, toolCallId, ok, result, ...why });
    };

    const tools = registryTools(registry, ctx, {
      called,
      finished,
      stopped: () => run.abort.signal.aborted,
      confirm: (toolCallId, name, input, { target, fingerprint }) =>
        ask(run, toolCallId, () =>
          ctx.emit({ type: "chat.confirm", threadId, toolCallId, name, input, target, fingerprint }),
        ),
    });

    let failure: unknown;
    let lastReason = "";
    let steps = 0;
    try {
      const result = streamText({
        model,
        instructions: systemPrompt(),
        messages,
        tools,
        stopWhen: isStepCount(MAX_STEPS),
        maxOutputTokens: MAX_OUTPUT_TOKENS,
        maxRetries: 1,
        timeout: { firstChunkMs: CHAT_IDLE_TIMEOUT_MS, chunkMs: CHAT_IDLE_TIMEOUT_MS },
        abortSignal: run.abort.signal,
        // The default prints the error, which holds the whole request.
        onError: () => {},
      });
      for await (const part of result.stream) {
        if (part.type === "text-delta") say(part.text);
        else if (part.type === "finish-step") {
          gap = true;
          steps += 1;
          lastReason = part.finishReason;
        } else if (part.type === "error") failure = part.error;
        // Stopped by the person, or else by one of the timeouts above.
        else if (part.type === "abort" && !run.abort.signal.aborted) {
          failure = new AiError("timeout", "The AI provider did not answer in time.");
        }
        else if (part.type === "tool-error") {
          // A call that never ran: an unknown tool or unreadable input.
          if (!calls.some((c) => c.toolCallId === part.toolCallId)) {
            called(part.toolCallId, part.toolName, part.input);
            finished(part.toolCallId, false, "That is not a valid tool call.");
          }
        }
      }
    } catch (error) {
      failure = error;
    }

    const stopped = run.abort.signal.aborted;
    if (!stopped && !failure) {
      if (lastReason === "tool-calls" && steps >= MAX_STEPS) {
        say(`I stopped after ${MAX_STEPS} steps. Ask me to carry on if there is more to do.`);
      } else if (!text) {
        say(
          lastReason === "content-filter"
            ? "The model declined to answer."
            : "The model gave no answer.",
        );
      }
    }

    // A failed or stopped reply is still saved when it did something.
    const message = { role: "assistant" as const, text, ...(calls.length ? { toolCalls: calls } : {}) };
    const saved =
      run.deleted || (failure && !text && !calls.length)
        ? null
        : await persistence.append(threadId, { ...message, createdMs: ctx.clock.now() });

    if (failure && !stopped) {
      const error = providerError(failure);
      ctx.log.warn("The assistant's reply failed", failureFields(error));
      throw error;
    }
    return saved ?? { id: crypto.randomUUID(), createdMs: ctx.clock.now(), ...message };
  }

  return {
    threads: () => persistence.threads(),
    create: (title) => persistence.create(title && flat(title, TITLE_LENGTH)),
    get: (threadId) => persistence.get(threadId),

    async send(ctx, threadId, text) {
      if (running.has(threadId)) {
        throw new OpError("conflict", "A reply is already being written in this chat.");
      }
      const run: Run = { abort: new AbortController(), waiting: new Map(), deleted: false };
      running.set(threadId, run);
      try {
        const { thread, messages } = await persistence.get(threadId);
        const model = await resolveModel(deps, "chat");
        const sent = await persistence.append(threadId, {
          role: "user",
          text,
          createdMs: ctx.clock.now(),
        });
        if (thread.title === DEFAULT_TITLE && !messages.length) {
          await persistence.rename(threadId, flat(text, TITLE_LENGTH) || DEFAULT_TITLE);
        }
        return await reply(ctx, threadId, run, model, history([...messages, sent]));
      } finally {
        running.delete(threadId);
      }
    },

    async confirmTool(threadId, toolCallId, allow) {
      const answer = running.get(threadId)?.waiting.get(toolCallId);
      if (!answer) throw new OpError("not_found", "Nothing is waiting for that answer.");
      answer(allow ? "allowed" : "refused");
    },

    async stop(threadId) {
      const run = running.get(threadId);
      if (run) stop(run);
    },

    async delete(threadId) {
      await persistence.delete(threadId);
      const run = running.get(threadId);
      if (run) {
        run.deleted = true;
        stop(run);
      }
    },
  };
}
