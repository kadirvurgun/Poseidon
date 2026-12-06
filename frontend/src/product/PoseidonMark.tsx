/**
 * POSEIDON brand mark: a "P" monogram whose stem is cut like a ship's bow, over an amber hull line, on a navy tile.
 * Flat two-colour artwork, the same as /favicon.svg and the Keycloak login mark.
 */
export function PoseidonMark({ className }: { className?: string }) {
  return <svg className={className} viewBox="0 0 64 64" aria-hidden="true" focusable="false">
    <rect width="64" height="64" rx="14" style={{ fill: 'var(--poseidon-mark-tile)' }}/>
    <rect x=".5" y=".5" width="63" height="63" rx="13.5" fill="none" strokeOpacity=".14" style={{ stroke: 'var(--poseidon-mark-ink)' }}/>
    <path style={{ fill: 'var(--poseidon-mark-ink)' }} fillRule="evenodd" d="M18 11h16a14 14 0 0 1 0 28h-7v9.5l-9-5.5zM27 19v12h6.5a6 6 0 0 0 0-12z"/>
    <path style={{ fill: 'var(--poseidon-mark-hull)' }} d="M14 51.5h36l-3.2 4.5H17.2z"/>
  </svg>
}
