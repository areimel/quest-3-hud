import { protocol } from "@quest3hud/schema/contract";

/** How much one link may have waiting, in each direction, before it is slowed down or closed. */
export interface BacklogLimits {
  /** Received and not yet handled: at this much the socket is no longer read. */
  pauseBytes: number;
  pauseMessages: number;
  /** Received and not yet handled: above this the link is closed. */
  maxBytes: number;
  maxMessages: number;
  /** Sent and not yet taken by the peer: above this the link is closed. */
  maxOutboundBytes: number;
}

export const BACKLOG_LIMITS: BacklogLimits = {
  pauseBytes: 4 * protocol.maxMessageBytes,
  maxBytes: 16 * protocol.maxMessageBytes,
  pauseMessages: 4 * protocol.maxDocumentsPerMessage,
  // Pausing stops the next read only: what one read already held still arrives.
  maxMessages: 100 * protocol.maxDocumentsPerMessage,
  // A first sync sends every document at once, so this is well above a full store.
  maxOutboundBytes: 32 * protocol.maxMessageBytes,
};

/** Counts the messages that were received and are not yet handled. */
export function createBacklog(limits: BacklogLimits) {
  let bytes = 0;
  let messages = 0;
  return {
    add(size: number): void {
      bytes += size;
      messages++;
    },
    done(size: number): void {
      bytes -= size;
      messages--;
    },
    get messages(): number {
      return messages;
    },
    get over(): boolean {
      return bytes > limits.maxBytes || messages > limits.maxMessages;
    },
    get high(): boolean {
      return bytes >= limits.pauseBytes || messages >= limits.pauseMessages;
    },
    /** Half of the high-water mark, so that reading does not stop and start at every message. */
    get drained(): boolean {
      return bytes <= limits.pauseBytes / 2 && messages <= limits.pauseMessages / 2;
    },
  };
}

/** Runs the jobs given to it one at a time, in order. A failed job does not stop the later ones. */
export function createQueue(): <T>(job: () => T | Promise<T>) => Promise<T> {
  let tail: Promise<unknown> = Promise.resolve();
  return <T>(job: () => T | Promise<T>): Promise<T> => {
    const result = tail.then(job);
    tail = result.catch(() => {});
    return result;
  };
}
