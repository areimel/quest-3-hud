import { isValidElement, type ReactNode } from "react";
import { describe, expect, it, vi } from "vitest";
import { ErrorBoundary } from "../../renderer/shell/ErrorBoundary";

type Props = { children?: ReactNode; onClick?(): void };

/** The first element of the rendered tree whose only child is this text. */
function find(node: ReactNode, text: string): Props | null {
  if (Array.isArray(node)) return node.map((n) => find(n, text)).find(Boolean) ?? null;
  if (!isValidElement<Props>(node)) return null;
  return node.props.children === text ? node.props : find(node.props.children, text);
}

describe("ErrorBoundary", () => {
  it("clears the error on Go to Headset, even when that is the screen already open", () => {
    const onHome = vi.fn();
    const boundary = new ErrorBoundary({ resetKey: "headset", onHome, children: null });
    boundary.state = { error: new Error("boom"), attempt: 0, key: "headset" };
    boundary.setState = (next) => { boundary.state = { ...boundary.state, ...(next as object) }; };
    find(boundary.render(), "Go to Headset")!.onClick!();
    expect(onHome).toHaveBeenCalled();
    expect(boundary.state).toMatchObject({ error: null, attempt: 1 });
  });
});
