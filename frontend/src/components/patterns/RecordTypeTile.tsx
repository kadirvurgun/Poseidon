import { patternText } from './text'
import { useAppLanguage } from '../../i18n'
import './patterns.css'

/** Record kinds with a short code in the presentation catalog (İZN, RSK, RMK ... in Turkish). */
export type RecordKind = 'permit' | 'risk' | 'nearMiss' | 'incident' | 'observation' | 'unsafe' | 'capa' | 'change' | 'idea' | 'defect' | 'workOrder' | 'event' | 'highRisk'
export type RecordTileTone = 'neutral' | 'info' | 'warning' | 'danger' | 'assistant' | 'unknown'
const kindTone: Record<RecordKind, RecordTileTone> = {
  permit: 'info', risk: 'warning', nearMiss: 'neutral', incident: 'danger', observation: 'neutral', unsafe: 'warning', capa: 'danger',
  change: 'assistant', idea: 'info', defect: 'warning', workOrder: 'info', event: 'neutral', highRisk: 'danger',
}

/**
 * DESIGN-D2-20261206 (Bugun, Arama, KayitListe): the three-letter record type tile. It repeats the record type that the
 * row already names in text, so it is decorative (aria-hidden) unless `announce` asks for an image with the type name.
 * The tone follows the record type, never the record state: a tile is never green "done".
 */
export function RecordTypeTile({ kind, tone, announce = false }: { kind: RecordKind; tone?: RecordTileTone; announce?: boolean }) {
  const [language] = useAppLanguage()
  const code = patternText('tile.' + kind, undefined, language), name = patternText('tileName.' + kind, undefined, language)
  return <span className="record-type-tile" data-kind={kind} data-tone={tone ?? kindTone[kind]} {...(announce ? { role: 'img', 'aria-label': name } : { 'aria-hidden': true })}>{code}</span>
}
