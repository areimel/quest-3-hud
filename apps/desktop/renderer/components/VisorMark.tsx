/** The product mark: a curved visor with a centre reticle. */
export function VisorMark({ className }: { className?: string }) {
  return (
    <svg viewBox="0 0 28 16" fill="none" stroke="currentColor" strokeWidth="1.5" aria-hidden="true" className={className}>
      <path d="M1 5C9 1 19 1 27 5V11C19 15 9 15 1 11Z" />
      <circle cx="14" cy="8" r="1.5" fill="currentColor" stroke="none" />
    </svg>
  );
}
