import { useId } from 'react'

/** POSEIDON brand mark: a gold trident over the sea inside a compass ring, on its own navy tile (same artwork as /favicon.svg). */
export function PoseidonMark({ className }: { className?: string }) {
  const id = useId().replace(/:/g, '')
  return <svg className={className} viewBox="0 0 64 64" aria-hidden="true" focusable="false">
  <defs>
    <linearGradient id={`${id}-bg`} x1="0" y1="0" x2="1" y2="1"><stop offset="0" stopColor="#123456"/><stop offset="1" stopColor="#07111f"/></linearGradient>
    <linearGradient id={`${id}-gold`} x1="0" y1="0" x2="0" y2="1"><stop offset="0" stopColor="#ffd98a"/><stop offset="1" stopColor="#e8931c"/></linearGradient>
    <linearGradient id={`${id}-sea`} x1="0" y1="0" x2="1" y2="0"><stop offset="0" stopColor="#38bdf8"/><stop offset="1" stopColor="#7dd3fc"/></linearGradient>
  </defs>
  <rect width="64" height="64" rx="15" fill={`url(#${id}-bg)`}/>
  <rect x=".75" y=".75" width="62.5" height="62.5" rx="14.25" fill="none" stroke="#7dd3fc" strokeOpacity=".28" strokeWidth="1.5"/>
  <circle cx="32" cy="31" r="22" fill="none" stroke="#7dd3fc" strokeOpacity=".22" strokeWidth="1.2"/>
  <path d="M32 7.5v3M8.5 31h3M52.5 31h3" stroke="#7dd3fc" strokeOpacity=".45" strokeWidth="1.4" strokeLinecap="round"/>
  <g fill={`url(#${id}-gold)`}>
    <path d="M32 9.5l4.6 9.2-4.6-2.3-4.6 2.3z"/>
    <rect x="30.5" y="15" width="3" height="31" rx="1.5"/>
    <path d="M19 12.5l3.6 7.4-3.6-1.7-3.6 1.7z"/>
    <path d="M45 12.5l3.6 7.4-3.6-1.7-3.6 1.7z"/>
    <path d="M17.5 18.5h3v6.2c0 5.4 4.4 8.8 11.5 8.8s11.5-3.4 11.5-8.8v-6.2h3v6.2c0 7.4-5.9 11.8-14.5 11.8s-14.5-4.4-14.5-11.8z"/>
    <rect x="26" y="38.5" width="12" height="2.6" rx="1.3"/>
  </g>
  <path d="M10 47.5c3.7-2.6 7.3-2.6 11 0s7.3 2.6 11 0 7.3-2.6 11 0 7.3 2.6 11 0" fill="none" stroke={`url(#${id}-sea)`} strokeWidth="3" strokeLinecap="round"/>
  <path d="M15 54c3-2 6-2 9 0s6 2 9 0 6-2 9 0 4.5 1.6 7 .6" fill="none" stroke="#38bdf8" strokeOpacity=".5" strokeWidth="2.2" strokeLinecap="round"/>
  </svg>
}
