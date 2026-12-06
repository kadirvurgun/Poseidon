/** POSEIDON brand mark: a trident over a wave line. Drawn on the 24 px icon grid so it sits like the menu icons; colours follow currentColor. */
export function PoseidonMark({ className }: { className?: string }) {
  return <svg className={className} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true" focusable="false">
    <path d="M12 3v14"/><path d="M9.5 5.5 12 3l2.5 2.5"/><path d="M6 5v3a6 6 0 0 0 12 0V5"/><path d="M4.5 6.5 6 5l1.5 1.5"/><path d="M16.5 6.5 18 5l1.5 1.5"/>
    <path d="M2.5 21c1.6-1.2 3.2-1.2 4.8 0s3.2 1.2 4.8 0 3.2-1.2 4.8 0 3.2 1.2 4.8 0" opacity=".65"/>
  </svg>
}
