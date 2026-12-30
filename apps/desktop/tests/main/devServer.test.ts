import { describe, expect, it } from "vitest";
import { devServerUrl } from "../../electron/devServer";

describe("devServerUrl", () => {
  const env = { VITE_DEV_SERVER_URL: "http://localhost:5173" };
  it("is read in development only", () => {
    expect(devServerUrl(false, env)).toBe("http://localhost:5173");
    expect(devServerUrl(true, env)).toBeUndefined();
  });
  it("treats an empty value as unset", () => {
    expect(devServerUrl(false, { VITE_DEV_SERVER_URL: "" })).toBeUndefined();
    expect(devServerUrl(false, {})).toBeUndefined();
  });
});
