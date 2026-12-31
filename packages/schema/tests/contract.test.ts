import { describe, expect, it } from "vitest";
import * as c from "../src/contract.ts";
import { picturesWantSchema, syncRejectDocSchema } from "../src/link/messages.ts";
import * as revisions from "../src/link/revisions.ts";
import raw from "../hud-contract.json" with { type: "json" };

describe("contract lists written in TypeScript", () => {
  it("match the enums", () => {
    expect({
      TimerMode: c.TIMER_MODES,
      PomodoroPhase: c.POMODORO_PHASES,
      TimerEventKind: c.TIMER_EVENT_KINDS,
      TemperatureUnit: c.TEMPERATURE_UNITS,
      FollowMode: c.FOLLOW_MODES,
      SectionId: c.SECTION_IDS,
      FlowAxis: c.FLOW_AXES,
      SectionAnchor: c.SECTION_ANCHORS,
      DescribeStatus: c.DESCRIBE_STATUSES,
      EffectLevel: c.EFFECT_LEVELS,
    }).toEqual(raw.enums);
  });

  it("match the protocol lists", () => {
    expect(c.DOCUMENT_KINDS).toEqual(raw.protocol.documentKinds);
    expect(c.MESSAGE_TYPES).toEqual(raw.protocol.messageTypes);
    expect(c.HANDSHAKE_MODES).toEqual(raw.protocol.handshakeModes);
    expect(c.ERROR_CODES).toEqual(raw.protocol.errorCodes);
    expect(c.REJECT_CODES).toEqual(raw.protocol.rejectCodes);
  });

  it("match the lists of the phone link", () => {
    expect(c.PEER_KINDS).toEqual(raw.protocol.peerKinds);
    expect(c.PHONE_DOCUMENT_KINDS).toEqual(raw.protocol.phoneDocumentKinds);
    expect(c.SENSOR_GROUPS).toEqual(raw.protocol.sensorGroups);
    expect(c.SENSOR_GROUPS).toEqual(Object.keys(c.sensorFields));
    expect(c.LOCATION_RATES).toEqual(raw.protocol.locationRates);
    expect(c.COMPASS_ACCURACIES).toEqual(raw.sensorFields.heading.accuracy.values);
    expect(c.PHONE_NETWORKS).toEqual(raw.sensorFields.signal.network.values);
    expect(c.PHONE_GENERATIONS).toEqual(raw.sensorFields.signal.generation.values);
    expect(c.phoneOps).toEqual(raw.phoneOps);
    for (const kind of c.PHONE_DOCUMENT_KINDS) expect(c.DOCUMENT_KINDS).toContain(kind);
  });

  it("match the ids of widgets, sections, themes, profiles and modes", () => {
    expect(c.WIDGET_IDS).toEqual(raw.widgets.map((widget) => widget.id));
    expect(c.SECTION_IDS).toEqual(raw.layout.sections.map((section) => section.id));
    expect(c.THEME_IDS).toEqual(raw.themes.order);
    expect(c.SHIPPED_PROFILE_IDS).toEqual(raw.shippedProfiles.order);
    expect(c.VISOR_MODE_IDS).toEqual(raw.visorModes.order);
    expect(c.SLOT_FORMS).toEqual(Object.keys(raw.flagEnums.SlotSize).filter((k) => k !== "None" && k !== "Any"));
  });

  it("use only known forms, flows and anchors", () => {
    for (const widget of c.widgets) {
      for (const form of widget.forms) expect(widget.minSizes[form]).toBeDefined();
      for (const option of Object.values(widget.options)) {
        if (option.labels) expect(Object.keys(option.labels)).toEqual(option.values);
      }
    }
    for (const section of c.sections) {
      expect(c.SLOT_FORMS).toContain(section.form);
      expect(c.FLOW_AXES).toContain(section.flow);
      expect(c.SECTION_ANCHORS).toContain(section.anchor);
    }
  });
});

describe("protocol limits", () => {
  it("are the ones the revision rules use", () => {
    expect(revisions.MAX_REVISION_TIME).toBe(raw.protocol.maxRevisionMs);
    expect(revisions.MAX_FUTURE_SKEW_MS).toBe(raw.protocol.maxFutureSkewMs);
    expect(revisions.TOMBSTONE_TTL_MS).toBe(raw.protocol.tombstoneLifetimeMs);
    expect(revisions.TOMBSTONE_LIMIT).toBe(raw.protocol.maxTombstones);
  });

  it("bound wanted pictures and reject messages in the message schemas", () => {
    const want = (count: number) =>
      picturesWantSchema.safeParse({ type: "pictures.want", ids: new Array<string>(count).fill("a") }).success;
    expect(want(raw.protocol.maxWantedPictures)).toBe(true);
    expect(want(raw.protocol.maxWantedPictures + 1)).toBe(false);

    const rejected = (length: number) =>
      syncRejectDocSchema.safeParse({
        id: "timer",
        rev: { t: 1, d: "pc_0000000000000001" },
        code: "invalid",
        message: "a".repeat(length),
      }).success;
    expect(rejected(raw.protocol.maxRejectMessageLength)).toBe(true);
    expect(rejected(raw.protocol.maxRejectMessageLength + 1)).toBe(false);
  });
});
