import { describe, expect, it } from "vitest";
import { CHAT_CONFIRM_TIMEOUT_MS, CHAT_MESSAGE_MAX_LENGTH, CHAT_MODEL_NAME_MAX_LENGTH } from "../src/chat.ts";

describe("chat limits", () => {
  it("gives the service and the windows the same numbers", () => {
    expect([CHAT_CONFIRM_TIMEOUT_MS, CHAT_MESSAGE_MAX_LENGTH, CHAT_MODEL_NAME_MAX_LENGTH]).toEqual([120_000, 20_000, 200]);
  });
});
