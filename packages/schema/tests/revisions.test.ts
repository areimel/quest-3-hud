import { describe, expect, it } from "vitest";
import vectors from "../vectors/revisions.json";
import {
  classifyIncoming, compareRevisions, diffManifests, firstLinkRevision, isTombstoneExpired,
  manifestFromWire, manifestToWire, nextRevision, repairedRevision, shouldApply, tombstonesToDrop,
  untouchedRevision, type Manifest, type Revision, type StoredState, type WireManifestDocs,
} from "../src/link/revisions.ts";

const HS = "hs_0011223344556677";
const PC = "pc_ffeeddccbbaa9988";
const HS2 = "hs_0123456789abcdef";
const T = 1798675200000;
const DAY = 86_400_000;

function rev(t: number, d: string): Revision {
  return { t, d };
}

function stored(t: number, d: string, deleted = false): StoredState {
  return { rev: rev(t, d), deleted };
}

function entry(t: number, d: string, deleted = false) {
  return { revision: rev(t, d), deleted };
}

function manifest(entries: Record<string, { t: number; d: string; deleted?: boolean }>): Manifest {
  const out: Manifest = {};
  for (const [id, e] of Object.entries(entries)) out[id] = entry(e.t, e.d, e.deleted ?? false);
  return out;
}

interface CompareCase {
  name: string;
  local: { rev: Revision; deleted: boolean } | null;
  incoming: { rev: Revision; deleted: boolean };
  winner: string;
}

interface NextCase {
  name: string;
  previous: Revision | null;
  nowMs: number;
  device: string;
  expected: Revision;
}

describe("revision vectors: compare", () => {
  for (const c of [...vectors.compare, ...vectors.phoneCompare] as CompareCase[]) {
    it(c.name, () => {
      const local = c.local ? stored(c.local.rev.t, c.local.rev.d, c.local.deleted) : null;
      const incoming = { id: "notes/bench", rev: rev(c.incoming.rev.t, c.incoming.rev.d), deleted: c.incoming.deleted };
      const outcome = local ? compareRevisions(incoming.rev, local.rev) : 1;
      expect(classifyIncoming(local, incoming)).toBe(
        c.winner === "incoming" ? "apply" : "ignore",
      );
      expect(outcome === 0 ? "same" : outcome > 0 ? "incoming" : "local").toBe(c.winner);
    });
  }
});

describe("revision vectors: next", () => {
  for (const c of [...vectors.next, ...vectors.phoneNext] as NextCase[]) {
    it(c.name, () => {
      const previous = c.previous ? rev(c.previous.t, c.previous.d) : null;
      expect(nextRevision(c.nowMs, c.device, previous)).toEqual(c.expected);
    });
  }
});

describe("revision vectors: sequences", () => {
  for (const s of vectors.sequences) {
    it(s.name, () => {
      const docs = { A: rev(s.A.t, s.A.d), B: rev(s.B.t, s.B.d), C: rev(s.C.t, s.C.d) };
      // Apply the steps after the first (A is what the headset started with) in order.
      let current: StoredState = { rev: docs.A, deleted: false };
      let winner = "A";
      for (const step of ["B", "C"] as const) {
        const incoming = { id: "timer", rev: docs[step], deleted: false };
        if (shouldApply(current, incoming)) {
          current = { rev: incoming.rev, deleted: false };
          winner = step;
        }
      }
      expect(winner).toBe(s.expectedWinner);
      // C is the headset's automatic change: Next(A, now = 0).
      expect(nextRevision(0, HS, docs.A)).toEqual(docs.C);
    });
  }
});

describe("revision vectors: manifest diff", () => {
  for (const c of vectors.manifestDiff) {
    it(c.name, () => {
      const plan = diffManifests(manifestFromWire(c.mine as WireManifestDocs), manifestFromWire(c.theirs as WireManifestDocs));
      expect(plan.send).toEqual(c.iSend);
      expect(plan.expect).toEqual(c.theySend);
    });
  }
});

describe("revision vectors: tombstone expiry", () => {
  for (const c of vectors.tombstoneExpiry) {
    it(c.name, () => {
      const drop = tombstonesToDrop({ x: entry(c.t, HS, true) }, c.nowMs);
      expect(drop.length > 0 ? "drop" : "keep").toBe(c.expected);
    });
  }
});

describe("revision vectors: skew", () => {
  for (const c of vectors.skew) {
    it(c.name, () => {
      expect(classifyIncoming(c.local, { id: "notes/bench", ...c.incoming }, c.nowMs)).toBe(c.expected);
    });
  }
});

describe("revision vectors: repair", () => {
  for (const c of vectors.repair) {
    it(c.name, () => {
      const repaired = repairedRevision(c.mine, c.theirs, c.nowMs, c.device);
      expect(repaired).toEqual(c.expected);
      if (!repaired) return;
      // The peer takes it, and does not repair its own copy in turn.
      const theirs = c.theirs && { rev: c.theirs, deleted: false };
      expect(classifyIncoming(theirs, { id: "notes/bench", rev: repaired, deleted: false }, c.nowMs)).toBe("apply");
      if (c.theirs) expect(repairedRevision(c.theirs, c.mine, c.nowMs, HS)).toBeNull();
    });
  }
});

describe("compareRevisions", () => {
  it("returns 0 for equal revisions and no-ops", () => {
    expect(compareRevisions(rev(T, HS), rev(T, HS))).toBe(0);
  });

  it("orders by t before d, so a later t beats a greater d", () => {
    expect(compareRevisions(rev(T + 1, HS), rev(T, PC))).toBeGreaterThan(0);
    expect(compareRevisions(rev(T, PC), rev(T + 1, HS))).toBeLessThan(0);
  });

  it("breaks ties with an ordinal comparison of d", () => {
    expect(compareRevisions(rev(T, PC), rev(T, HS))).toBeGreaterThan(0);
    expect(compareRevisions(rev(T, HS), rev(T, HS2))).toBeLessThan(0);
    // Ordinal, not locale: uppercase sorts before lowercase.
    expect(compareRevisions(rev(T, "Z"), rev(T, "a"))).toBeLessThan(0);
  });

  it("compares t as a number, not as text", () => {
    expect(compareRevisions(rev(1000, HS), rev(999, HS))).toBeGreaterThan(0);
  });
});

describe("ties", () => {
  it("applies a PC edit over a headset edit at the same time, and never the reverse", () => {
    const local = stored(T, HS);
    expect(shouldApply(local, { id: "prefs", rev: rev(T, PC), deleted: false })).toBe(true);
    expect(shouldApply(stored(T, PC), { id: "prefs", rev: rev(T, HS), deleted: false })).toBe(false);
  });

  it("a tie between a tombstone and an edit is settled by d alone", () => {
    expect(shouldApply(stored(T, PC), { id: "notes/a", rev: rev(T, HS), deleted: true })).toBe(false);
    expect(shouldApply(stored(T, HS), { id: "notes/a", rev: rev(T, PC), deleted: true })).toBe(true);
  });
});

describe("tombstones", () => {
  it("a newer edit revives an older tombstone and an older edit does not revive a newer one", () => {
    expect(shouldApply(stored(T, PC, true), { id: "notes/a", rev: rev(T + 5, HS), deleted: false })).toBe(true);
    expect(shouldApply(stored(T + 5, HS, true), { id: "notes/a", rev: rev(T, PC), deleted: false })).toBe(false);
  });

  it("a tombstone for timer, weather or prefs is invalid, whatever its revision", () => {
    for (const id of ["timer", "weather", "prefs"]) {
      expect(classifyIncoming(null, { id, rev: rev(T, HS), deleted: true })).toBe("invalid");
      expect(classifyIncoming(stored(T - 1, HS), { id, rev: rev(T, PC), deleted: true })).toBe("invalid");
    }
  });

  it("a tombstone for a deletable document with nothing stored is applied", () => {
    expect(classifyIncoming(null, { id: "scan/a1", rev: rev(T, HS), deleted: true })).toBe("apply");
  });

  it("a revision outside 0..2100 or with a bad device id is invalid", () => {
    expect(classifyIncoming(null, { id: "notes/a", rev: rev(4_102_444_800_001, HS), deleted: false })).toBe("invalid");
    expect(classifyIncoming(null, { id: "notes/a", rev: rev(-1, HS), deleted: false })).toBe("invalid");
    expect(classifyIncoming(null, { id: "notes/a", rev: rev(T, ""), deleted: false })).toBe("invalid");
  });

  it("expires after 90 days from t and keeps tombstones at exactly 90 days", () => {
    expect(isTombstoneExpired(T, T + 90 * DAY)).toBe(false);
    expect(isTombstoneExpired(T, T + 90 * DAY + 1)).toBe(true);
  });

  it("drops only expired tombstones and never live documents", () => {
    const m = manifest({
      "notes/old-gone": { t: T, d: PC, deleted: true },
      "notes/new-gone": { t: T + 80 * DAY, d: PC, deleted: true },
      "notes/live-old": { t: T, d: PC },
    });
    expect(tombstonesToDrop(m, T + 91 * DAY)).toEqual(["notes/old-gone"]);
  });

  it("keeps at most 1000 tombstones, dropping the oldest first", () => {
    const m: Manifest = {};
    for (let i = 0; i < 1002; i++) m[`scan/${String(i).padStart(4, "0")}`] = entry(T + i, PC, true);
    const drop = tombstonesToDrop(m, T + 1002);
    expect(drop).toEqual(["scan/0000", "scan/0001"]);
  });
});

describe("nextRevision", () => {
  it("never goes backwards: t strictly increases over a chain, even when now stands still or falls", () => {
    const nows = [T, T, T - 500, 0, T + 10, T + 10, T + 9];
    let previous: Revision | null = null;
    for (const now of nows) {
      const next = nextRevision(now, HS, previous);
      if (previous) expect(next.t).toBeGreaterThan(previous.t);
      expect(next.t).toBeGreaterThanOrEqual(now);
      previous = next;
    }
  });

  it("uses now for a first edit and previous.t + 1 when now is not later", () => {
    expect(nextRevision(T, HS, null)).toEqual(rev(T, HS));
    expect(nextRevision(T, HS, rev(T + 7, PC))).toEqual(rev(T + 8, HS));
  });

  it("untouched content is t = 0 and any real edit beats it", () => {
    expect(untouchedRevision(HS)).toEqual(rev(0, HS));
    expect(compareRevisions(nextRevision(T, PC, untouchedRevision(HS)), untouchedRevision(HS))).toBeGreaterThan(0);
  });

  it("first link start: defaults stay at t = 0, other content takes linkNow", () => {
    expect(firstLinkRevision(true, T, HS)).toEqual(rev(0, HS));
    expect(firstLinkRevision(false, T, HS)).toEqual(rev(T, HS));
  });
});

describe("diffManifests", () => {
  it("sends nothing and expects nothing when the manifests agree", () => {
    const m = manifest({ "notes/a": { t: T, d: PC }, timer: { t: T, d: HS } });
    expect(diffManifests(m, { ...m })).toEqual({ send: [], expect: [] });
  });

  it("sends a tombstone after live documents, and orders kinds as section 7.3", () => {
    const local = manifest({
      "scan/z": { t: T, d: HS, deleted: true },
      "scan/a": { t: T, d: HS },
      "profile/p": { t: T, d: HS },
    });
    expect(diffManifests(local, {}).send).toEqual(["profile/p", "scan/a", "scan/z"]);
  });

  it("treats a missing id on either side as needing transfer in that direction", () => {
    const local = manifest({ "notes/only-mine": { t: T, d: HS } });
    const remote = manifest({ "notes/only-theirs": { t: T, d: PC } });
    expect(diffManifests(local, remote)).toEqual({
      send: ["notes/only-mine"],
      expect: ["notes/only-theirs"],
    });
  });

  it("an id that matches an object property name is still a normal id", () => {
    const local = manifest({ "notes/a": { t: T, d: HS } });
    expect(diffManifests(local, {}).send).toEqual(["notes/a"]);
    expect(diffManifests({}, local).expect).toEqual(["notes/a"]);
  });

  it("a tie in revision sends nothing in either direction", () => {
    const local = manifest({ "notes/a": { t: T, d: HS } });
    const remote = manifest({ "notes/a": { t: T, d: HS } });
    expect(diffManifests(local, remote)).toEqual({ send: [], expect: [] });
  });

  it("round-trips through the wire form with the field names of section 9", () => {
    const local = manifest({ timer: { t: T, d: HS }, "notes/bench": { t: 0, d: HS } });
    expect(manifestToWire(local)).toEqual({ timer: { t: T, d: HS }, "notes/bench": { t: 0, d: HS } });
  });
});
