import { Component, Fragment, type ErrorInfo, type ReactNode } from "react";
import { TriangleAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { EmptyState } from "../components/EmptyState";
import { fire } from "./ipcSafe";

interface Props {
  /** The boundary clears itself when this changes (the screen id). */
  resetKey: string;
  onHome(): void;
  children: ReactNode;
}
interface State { error: Error | null; attempt: number; key: string }

export class ErrorBoundary extends Component<Props, State> {
  state: State = { error: null, attempt: 0, key: this.props.resetKey };

  static getDerivedStateFromError(error: Error): Partial<State> { return { error }; }

  static getDerivedStateFromProps(props: Props, state: State): Partial<State> | null {
    return props.resetKey !== state.key ? { error: null, key: props.resetKey } : null;
  }

  componentDidCatch(error: Error, _info: ErrorInfo) {
    const line = `${this.props.resetKey}: ${error.stack ?? error.message}`.slice(0, 2000);
    fire(() => window.app.invoke("log:write", "error", line), "Writing the log");
  }

  /** Clears the error and remounts the screen. */
  private retry() {
    this.setState({ error: null, attempt: this.state.attempt + 1 });
  }

  render() {
    const { error, attempt } = this.state;
    if (error) {
      return (
        <div className="error-screen flex min-h-full flex-col p-8">
          <EmptyState icon={TriangleAlert} message={`This screen stopped working: ${error.message || "unknown error"}. Your saved data is not affected.`}>
            <div className="flex gap-2">
              <Button onClick={() => this.retry()}>Reload this screen</Button>
              <Button variant="ghost" onClick={() => { this.retry(); this.props.onHome(); }}>Go to Headset</Button>
            </div>
          </EmptyState>
        </div>
      );
    }
    // Changing the key remounts the screen, so "Reload this screen" starts it from scratch.
    return <Fragment key={attempt}>{this.props.children}</Fragment>;
  }
}
