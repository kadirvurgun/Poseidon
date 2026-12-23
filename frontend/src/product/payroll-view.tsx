import { useMemo } from 'react'
import { useAppLanguage, type Locale } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { financeCopy, type FinanceCopy } from './finance-view'
import type { PayrollLine, PayrollStatement } from './payroll-api'
import { Amount, purchasingCopy, Section, Table, word } from './purchasing-view'

// NP-14: the words of the payroll pages on top of the shared purchasing and finance words. An amount the server could not work out is shown as
// unknown with its reasons, never as zero; nothing here calculates a wage, a tax or a contribution.
export const payrollCopy = localizedCopy('Payroll_tsx_copy')
export type PayrollCopy = FinanceCopy & (typeof payrollCopy)[Locale]
export function usePayrollLanguage() {
  const [language] = useAppLanguage()
  return useMemo(() => ({ language, c: { ...purchasingCopy[language], ...financeCopy[language], ...payrollCopy[language] } as PayrollCopy }), [language])
}
export const fill = (template: string, values: Record<string, string | number>) => Object.entries(values).reduce((s, [k, v]) => s.replace(`{{${k}}}`, () => String(v)), template)
export const periodText = (year: number, month: number, language: Locale) => new Intl.DateTimeFormat(language, { month: 'long', year: 'numeric', timeZone: 'UTC' }).format(new Date(Date.UTC(year, month - 1, 1)))
/** An amount of the statement currency that may be unknown. */
export function PayAmount({ value, currency, language, c }: { value: string | null | undefined; currency: string | null | undefined; language: Locale; c: PayrollCopy }) {
  return value != null && currency ? <Amount value={value} currency={currency} language={language}/> : <span data-state="UNKNOWN">{c.unknown}</span>
}
/** Why a figure is not known: one sentence per reason the server gave. */
export function UnknownReasons({ reasons, c }: { reasons: readonly string[]; c: PayrollCopy }) {
  if (reasons.length === 0) return null
  return <div role="note" data-state="UNKNOWN" className="purchasing-context"><p><strong>{c.unknownTitle}</strong> {c.unknownNote}</p>
    <ul>{reasons.map(r => <li key={r} data-reason={r}>{word(c, r, 'u_')}</li>)}</ul></div>
}
/** The MLC monthly account (Std A2.2.2): what is due, what is paid, additional payments and the exchange rate used, line by line. */
export function AccountView({ row, c, language }: { row: PayrollStatement; c: PayrollCopy; language: Locale }) {
  const money = (value: string | null | undefined) => <PayAmount value={value} currency={row.currency} language={language} c={c}/>
  const rate = (l: PayrollLine) => l.originalCurrency === row.currency ? '—' : l.rate === null ? <span data-state="UNKNOWN">{c.noRate}</span> : `${l.rate} (${l.rateOn ?? ''}, ${l.rateSource ?? ''})`
  return <>
    <UnknownReasons reasons={row.unknown} c={c}/>
    <Section id="pay-totals" title={c.totals}><dl className="vessel-registry__facts">
      {([[c.daysOnBoard, row.daysOnBoard === null ? <span data-state="UNKNOWN">{c.unknown}</span> : fill(c.ofDays, { days: row.daysOnBoard, total: row.daysInMonth })], [c.gross, money(row.gross)], [c.earnings, money(row.earnings)], [c.deductions, money(row.deductions)],
        [c.reimbursed, money(row.reimbursed)], [c.net, money(row.net)]] as const).map(([term, value]) => <div key={term}><dt>{term}</dt><dd>{value}</dd></div>)}</dl>
      <p className="vessel-registry__hint">{c.noTaxNote}</p></Section>
    <Section id="pay-lines" title={c.lines}><Table label={c.lines} head={[c.line, c.kindLabel, c.description, c.original, c.rateUsed, c.amount]}>{row.lines.map(l => <tr key={l.lineNo} data-kind={l.kind}>
      <td>{l.lineNo}</td><td>{word(c, l.kind, 'k_')}<br/><small>{word(c, l.source, 'src_')}{l.days !== null ? ` · ${fill(c.ofDays, { days: l.days, total: row.daysInMonth })}` : ''}</small></td><td>{l.description}</td>
      <td><Amount value={l.original} currency={l.originalCurrency} language={language}/></td><td>{rate(l)}</td><td>{money(l.amount)}</td></tr>)}</Table></Section>
  </>
}
