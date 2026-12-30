// The assistant's limits that the service enforces and the windows that talk to it repeat.

/** How long the service waits for an answer to `chat.confirm` before it refuses. */
export const CHAT_CONFIRM_TIMEOUT_MS = 120_000;
/** The longest message `chat.send` takes. */
export const CHAT_MESSAGE_MAX_LENGTH = 20_000;
/** The longest model id `ai.setModels` takes. */
export const CHAT_MODEL_NAME_MAX_LENGTH = 200;
