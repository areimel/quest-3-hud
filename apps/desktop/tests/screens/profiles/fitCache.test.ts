import { describe, expect, it, vi } from "vitest";
import { createFitCache } from "../../../renderer/screens/profiles/fitCache";

const question = { profileId: "p", section: "Left", widget: "clock" } as const;

describe("fit cache", () => {
  it("asks once per question until cleared", async () => {
    const ask = vi.fn(async () => ({ fits: true, reason: null }));
    const cache = createFitCache(ask);
    await Promise.all([cache.get(question), cache.get(question)]);
    await cache.get({ ...question, section: "Right" });
    expect(ask).toHaveBeenCalledTimes(2);
    cache.clear();
    await cache.get(question);
    expect(ask).toHaveBeenCalledTimes(3);
  });
  it("forgets a failed question", async () => {
    const ask = vi.fn().mockRejectedValueOnce(new Error("no")).mockResolvedValue({ fits: true, reason: null });
    const cache = createFitCache(ask);
    await expect(cache.get(question)).rejects.toThrow("no");
    await expect(cache.get(question)).resolves.toMatchObject({ fits: true });
  });
});
