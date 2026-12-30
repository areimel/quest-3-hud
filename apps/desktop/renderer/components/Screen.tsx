import type { ReactNode } from "react";

interface Props {
  title: string;
  description?: string;
  /** Buttons for the whole screen, at the right of the heading. */
  actions?: ReactNode;
  children: ReactNode;
}

/** Every screen's frame: heading, actions, the visor arc (the headset's bent display) and the content. */
export function Screen({ title, description, actions, children }: Props) {
  return (
    <div className="flex min-h-full flex-col px-8 pt-6 pb-8">
      <header className="flex items-end gap-4">
        <div className="min-w-0">
          <h1 className="text-2xl font-semibold tracking-wide">{title}</h1>
          {description && <p className="mt-1 text-muted-foreground">{description}</p>}
        </div>
        {actions && <div className="ml-auto flex gap-2">{actions}</div>}
      </header>
      <svg viewBox="0 0 1000 16" preserveAspectRatio="none" fill="none" aria-hidden="true" className="mt-3 mb-5 h-4 w-full shrink-0 text-signal">
        <path d="M0 13Q500 -7 1000 13" stroke="currentColor" strokeOpacity="0.35" vectorEffect="non-scaling-stroke" />
        <path d="M500 0V7" stroke="currentColor" vectorEffect="non-scaling-stroke" />
      </svg>
      <div className="flex min-h-0 flex-1 flex-col gap-4">{children}</div>
    </div>
  );
}
