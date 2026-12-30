import { describe, expect, it } from "vitest";
import { nextRoute } from "../../renderer/shell/shellModel";

const screens = [{ id: "headset" }, { id: "assistant" }];

describe("nextRoute", () => {
  it("counts every navigation, so going to the same item again can be told apart", () => {
    const first = nextRoute({ screen: "headset", itemId: null, seq: 0 }, "assistant", "abc", screens);
    expect(first).toEqual({ screen: "assistant", itemId: "abc", seq: 1 });
    expect(nextRoute(first, "assistant", "abc", screens)).toEqual({ screen: "assistant", itemId: "abc", seq: 2 });
  });
});
