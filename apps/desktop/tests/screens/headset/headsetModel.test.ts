import { describe, expect, it } from "vitest";
import { documentName, formatCountdown, lastSyncText, offerPhase, parsePort, rejectionReason, relativeTime, viewOfLink, type LinkInfo, type PairStatus } from "../../../renderer/screens/headset/headsetModel";

const link: LinkInfo = { connected: false, headset: null, port: 47800, lastSyncMs: null, rejected: [] };
const headset = { deviceId: "hs_1", name: "Quest" };
const status = (offer: PairStatus["offer"], expiresAtMs: number | null = 1000): PairStatus => ({ offer, expiresAtMs, headset: null });

describe("viewOfLink", () => {
  it("shows unpaired with any problem", () => {
    expect(viewOfLink(link)).toEqual({ kind: "unpaired", problem: null });
    expect(viewOfLink({ ...link, problem: "Port 47800 is in use by another program." })).toMatchObject({ problem: "Port 47800 is in use by another program." });
  });
  it("gives a reason when offline, preferring the problem", () => {
    expect(viewOfLink({ ...link, headset, connected: true })).toEqual({ kind: "paired", name: "Quest", connected: true, reason: null });
    expect(viewOfLink({ ...link, headset })).toMatchObject({ connected: false, reason: expect.stringContaining("Wi-Fi") });
    expect(viewOfLink({ ...link, headset, problem: "Busy." })).toMatchObject({ reason: "Busy." });
  });
});

describe("viewOfLink with the pushed state", () => {
  const stale: LinkInfo = { ...link, headset, connected: true };
  const pushed = { deviceName: "Quest", lastSyncMs: null };
  it("takes connected or offline from the push, not from a cached answer", () => {
    expect(viewOfLink(stale, { state: "offline", ...pushed })).toMatchObject({ connected: false, reason: expect.stringContaining("Wi-Fi") });
    expect(viewOfLink({ ...link, headset }, { state: "connected", ...pushed })).toMatchObject({ connected: true, reason: null });
  });
  it("follows the push about whether there is a headset", () => {
    expect(viewOfLink(stale, { state: "unpaired" })).toMatchObject({ kind: "unpaired" });
    expect(viewOfLink(link, { state: "connected", ...pushed })).toMatchObject({ kind: "paired", name: "Quest" });
  });
  it("keeps the answer until the service has said", () => {
    expect(viewOfLink(stale, { state: "unknown" })).toMatchObject({ connected: true });
  });
});

describe("offerPhase", () => {
  it("follows the status of our own offer", () => {
    expect(offerPhase(1000, status("open"), 0, false)).toBe("open");
    expect(offerPhase(1000, status("locked"), 0, true)).toBe("locked");
    expect(offerPhase(1000, status("used"), 2000, true)).toBe("paired");
    expect(offerPhase(1000, status("expired"), 0, true)).toBe("expired");
    expect(offerPhase(1000, status("open"), 1000, true)).toBe("expired");
  });
  it("ignores an answer about an earlier offer until ours has been seen", () => {
    expect(offerPhase(1000, status("used", 500), 0, false)).toBe("open");
    expect(offerPhase(1000, undefined, 0, false)).toBe("open");
    expect(offerPhase(1000, status("none", null), 0, true)).toBe("ended");
    expect(offerPhase(1000, status("open", 2000), 0, true)).toBe("ended");
  });
});

describe("time", () => {
  it("counts down in minutes and seconds", () => {
    expect(formatCountdown(300_000, 0)).toBe("5:00");
    expect(formatCountdown(65_000, 500)).toBe("1:05");
    expect(formatCountdown(0, 9000)).toBe("0:00");
  });
  it("words the last sync", () => {
    expect(lastSyncText(null, 0)).toBe("not yet");
    expect(lastSyncText(0, 60_000)).toBe("1 minute ago");
  });
  it("words how long ago", () => {
    const ago = (ms: number) => relativeTime(0, ms);
    expect(ago(-5000)).toBe("just now");
    expect(ago(30_000)).toBe("30 seconds ago");
    expect(ago(60_000)).toBe("1 minute ago");
    expect(ago(7_200_000)).toBe("2 hours ago");
    expect(ago(86_400_000 * 3)).toBe("3 days ago");
  });
});

describe("rejected documents", () => {
  const names = { profiles: [{ id: "bench", name: "Bench" }], lists: [{ id: "shop", name: "Shopping" }], scans: [{ id: "s1", title: "Drill" }] };
  it("names them from their ids", () => {
    expect(documentName("profile/Bench", names)).toBe('Profile "Bench"');
    expect(documentName("notes/shop", names)).toBe('Note list "Shopping"');
    expect(documentName("scan/s1", names)).toBe('Scan "Drill"');
    expect(documentName("notes/gone", {})).toBe("Note list (gone)");
    expect(documentName("prefs", names)).toBe("Preferences");
    expect(documentName("mystery", names)).toBe("mystery");
  });
  it("words the reason", () => {
    expect(rejectionReason("storage-failed")).toBe("The headset could not save it.");
    expect(rejectionReason("new-code")).toBe("The headset did not accept it.");
  });
});

it("parsePort accepts 1 to 65535 only", () => {
  expect(parsePort(" 47800 ")).toBe(47800);
  for (const bad of ["", "0", "65536", "4e3", "-1", "12.5"]) expect(parsePort(bad)).toBeNull();
});
