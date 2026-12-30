// The terminal, behind an interface so that tests can stand in for it.
import { createInterface } from "node:readline";

export interface Io {
  /** True when a person can be asked a question. */
  readonly stdinIsTty: boolean;
  write(text: string): void;
  writeError(text: string): void;
  /** All of stdin, to its end. */
  readStdin(): Promise<string>;
  ask(question: string): Promise<string>;
  /** Like `ask`, without showing what is typed. */
  askSecret(question: string): Promise<string>;
  /** Calls `listener` at the first Ctrl-C; a second one ends the program. */
  onInterrupt(listener: () => void): () => void;
}

async function readStdin(): Promise<string> {
  const chunks: Buffer[] = [];
  for await (const chunk of process.stdin) chunks.push(chunk as Buffer);
  return Buffer.concat(chunks).toString("utf8");
}

function ask(question: string): Promise<string> {
  const reader = createInterface({ input: process.stdin, output: process.stderr });
  return new Promise((resolve) => {
    // Ctrl-C and end of input both count as no answer.
    reader.on("SIGINT", () => reader.close());
    reader.on("close", () => resolve(""));
    reader.question(question, (answer) => {
      resolve(answer);
      reader.close();
    });
  });
}

/** Raw mode turns the terminal's echo off; the line editing needed for a pasted key is done here. */
function askSecret(question: string): Promise<string> {
  const input = process.stdin;
  process.stderr.write(question);
  input.setRawMode(true);
  input.setEncoding("utf8");
  input.resume();
  return new Promise((resolve) => {
    let typed = "";
    const finish = (value: string) => {
      input.off("data", onData);
      input.setRawMode(false);
      input.pause();
      process.stderr.write("\n");
      resolve(value);
    };
    const onData = (chunk: string) => {
      for (const char of chunk) {
        if (char === "\r" || char === "\n" || char === "\u0004") return finish(typed);
        if (char === "\u0003") return finish("");
        if (char === "\u007f" || char === "\b") typed = typed.slice(0, -1);
        else if (char >= " ") typed += char;
      }
    };
    input.on("data", onData);
  });
}

export function processIo(): Io {
  return {
    stdinIsTty: process.stdin.isTTY === true,
    write: (text) => void process.stdout.write(text),
    writeError: (text) => void process.stderr.write(text),
    readStdin,
    ask,
    askSecret,
    onInterrupt(listener) {
      process.once("SIGINT", listener);
      return () => void process.off("SIGINT", listener);
    },
  };
}
