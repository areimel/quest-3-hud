import { limits } from "@quest3hud/schema/contract";
import { defaultTimer } from "@quest3hud/schema/documents/timer";
import type { Timer } from "@quest3hud/schema/documents/timer";
import { describe, expect, it } from "vitest";
import { createRegistry } from "../../src/ops/registry.ts";
import { createTestContext } from "../../src/ops/testing.ts";
import { parseDuration, timerOps } from "../../src/ops/timer.ts";

const registry = createRegistry(timerOps);

interface State {
  timer: Timer;
  display: {
    time: string;
    running: boolean;
    remainingMs: number;
    alertPending: boolean;
    alert: { title: string; message: string } | null;
  };
}

function setup(timer: Partial<Timer> = {}) {
  const ctx = createTestContext({ documents: { timer: { ...defaultTimer(), ...timer } } });
  const run = async (name: string, input?: unknown) =>
    (await registry.invoke(ctx, name, input)).output as State;
  const stored = async () => (await ctx.store.get<Timer>("timer"))!.body;
  return { ctx, run, stored };
}

describe("parseDuration", () => {
  it.each([
    ["90", 90_000],
    ["5m", 300_000],
    ["5 min", 300_000],
    [" 45S ", 45_000],
    ["1h30m", 5_400_000],
    ["1h 2m 3s", 3_723_000],
    ["25:00", 1_500_000],
    ["90:00", 5_400_000],
    ["0:05", 5_000],
    ["1:30:00", 5_400_000],
  ])("reads %j", (text, ms) => expect(parseDuration(text)).toBe(ms));

  it.each(["", "  ", "m", "abc", "-5", "1.5h", "5m1h", "25:60", "1:60:00", "1:2", "1:2:3:4"])(
    "rejects %j",
    (text) => expect(parseDuration(text)).toBeNull(),
  );
});

describe("timer operations", () => {
  it("starts, pauses and resets", async () => {
    const { ctx, run, stored } = setup({ durationMs: 60_000 });
    expect((await run("timer.start")).display.running).toBe(true);
    ctx.time += 10_000;
    const paused = await run("timer.pause");
    expect(paused.display).toMatchObject({ running: false, time: "00:50" });
    expect((await stored()).accumulatedMs).toBe(10_000);
    expect((await run("timer.reset")).display.time).toBe("01:00");
    expect(ctx.changes).toHaveLength(3);
  });

  it("refuses what the state does not allow, and commits nothing", async () => {
    const idle = setup();
    await expect(idle.run("timer.pause")).rejects.toMatchObject({
      code: "refused",
      message: "The timer is not running.",
    });
    await expect(idle.run("timer.acknowledge")).rejects.toMatchObject({ code: "refused" });
    expect(idle.ctx.changes).toEqual([]);

    const running = setup({ mode: "Pomodoro" });
    await running.run("timer.start");
    await expect(running.run("timer.start")).rejects.toMatchObject({ code: "refused" });
    await expect(running.run("timer.setPomodoro", { work: "25m", break: "5m" })).rejects.toMatchObject(
      { code: "refused" },
    );
    expect(running.ctx.changes).toHaveLength(1);
  });

  it("sets the mode, label and Pomodoro lengths", async () => {
    const { run, stored } = setup();
    await run("timer.setMode", { mode: "Stopwatch" });
    await run("timer.setLabel", { label: "Glue\nsets" });
    await run("timer.setPomodoro", { work: "50m", break: 600 });
    expect(await stored()).toMatchObject({
      mode: "Stopwatch",
      label: "Glue sets",
      workMs: 3_000_000,
      breakMs: 600_000,
    });
  });

  it("commits nothing for an edit that changes nothing", async () => {
    const { ctx, run } = setup({ label: "Glue" });
    await run("timer.setLabel", { label: "Glue" });
    expect(ctx.changes).toEqual([]);
  });

  it("sets a countdown and starts it on request", async () => {
    const { ctx, run, stored } = setup({ mode: "Stopwatch" });
    await run("timer.setCountdown", { duration: "1h30m" });
    expect(await stored()).toMatchObject({ mode: "Countdown", durationMs: 5_400_000, running: false });
    await run("timer.setCountdown", { duration: 90, start: true });
    expect(await stored()).toMatchObject({ durationMs: 90_000, running: true, anchorUtcMs: ctx.time });
  });

  it.each([0, -1, limits.timerMaxLengthMs / 1000 + 1, "25h", "soon", "0:00"])(
    "rejects the length %j as invalid",
    async (duration) => {
      const { ctx, run } = setup();
      await expect(run("timer.setCountdown", { duration })).rejects.toMatchObject({
        code: "invalid",
      });
      expect(ctx.changes).toEqual([]);
    },
  );

  it("shows an ended countdown without storing it, then stores its dismissal", async () => {
    const { ctx, run, stored } = setup({ durationMs: 60_000, label: "Tea" });
    await run("timer.start");
    ctx.time += 61_000;
    const ended = await run("timer.get");
    expect(ended.timer.running).toBe(true);
    expect(ended.display).toMatchObject({ running: false, remainingMs: 0, alertPending: true });
    expect(ended.display.alert).toEqual({ title: "Timer", message: "Tea" });
    expect((await stored()).alertPending).toBe(false);
    expect(ctx.changes).toHaveLength(1);

    const dismissed = await run("timer.acknowledge");
    expect(dismissed.display.alert).toBeNull();
    expect(await stored()).toMatchObject({ running: false, alertPending: false });
    expect(ctx.changes).toHaveLength(2);
  });
});
