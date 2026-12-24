import { useCallback, useState } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from '../components/patterns'
import { Button } from '../components/ui/button'
import { useAppLanguage } from '../i18n'
import { navigateTo } from './app-navigation'
import { EntityBackLink, EntityWorkspace, useServerList } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { PersonRef } from './person-directory'
import { deliveryStates, dueNoticeApi, dueSources, type DueReminder, type NoticeDelivery } from './due-notice-api'
import { day, deliveryName, detailName, dueNoticeCopy, dueNoticeFailure, fill, roleName, stepName, when, word, type DueNoticeCopy } from './due-notice-shared'

// NP-03: what became of every reminder. Addresses, record contents and links are never shown here; a reminder that nobody may
// read and an e-mail this server cannot send are named as such, never as delivered.
const base = '/app/due-notices/deliveries'
const tone = (state: NoticeDelivery['state']) => state === 'SENT' ? 'success' : state === 'FAILED' || state === 'NOT_CONFIGURED' ? 'danger' : state === 'QUEUED' ? 'warning' : 'neutral'
// REST-BACKEND-20261224: RULE = passed on by a company escalation rule (Definitions › Notification escalation rules).
const levelNote = (c: DueNoticeCopy, level: DueReminder['level']) => level === 'ESCALATION' ? ` · ${c.escalated}` : level === 'RULE' ? ` · ${c.byRule}` : ''
function Outcome({ c, r }: { c: DueNoticeCopy; r: DueReminder }) {
  if (r.state === 'NO_RECIPIENT') return <span data-slot="badge" data-tone="danger">{c.noRecipient}</span>
  const groups = new Map<string, { state: NoticeDelivery['state']; n: number }>()
  for (const s of deliveryStates) for (const d of r.deliveries.filter(d => d.state === s)) { const name = deliveryName(c, d.channel, d.state); groups.set(name, { state: s, n: (groups.get(name)?.n ?? 0) + 1 }) }
  return <>{[...groups].map(([name, x]) => <span key={name} data-slot="badge" data-tone={tone(x.state)}>{name}: {x.n}</span>)}</>
}

export function DueNoticeDeliveries() {
  const [language] = useAppLanguage(), c = dueNoticeCopy(language)
  return <EntityWorkspace base={base} title={c.deliveriesTitle} testId="due-notice-deliveries" className="classification-workspace" notFound={c.notFound}>
    {() => <>
      <EnterprisePageHeader eyebrow={c.eyebrow} title={c.deliveriesTitle} description={<span>{c.deliveriesIntro}</span>}/>
      <EntityBackLink href="/app/due-notices" label={c.openRules} go={navigateTo}/>
      <Deliveries c={c}/>
    </>}
  </EntityWorkspace>
}

function Deliveries({ c }: { c: DueNoticeCopy }) {
  const [language] = useAppLanguage()
  const [query, setQuery] = useGridQueryState({}), [open, setOpen] = useState<DueReminder | null>(null)
  const load = useCallback((q: GridQuery, signal: AbortSignal) => dueNoticeApi.reminders(q, signal), [])
  const list = useServerList(query, load)
  const subject = (r: DueReminder) => [word(c, 'src_' + r.source), detailName(c, r.detail)].filter(Boolean).join(' · ')
  const columns: GridColumn<DueReminder>[] = [
    { key: 'raisedAt', header: c.raisedAt, value: r => when(r.raisedAt) },
    { key: 'vessel', header: c.vessel, value: r => r.vesselName ?? '—', filter: { kind: 'select', options: (list.data?.vessels ?? []).map(v => ({ value: v.id, label: v.name })) } },
    { key: 'source', header: c.source, value: subject, filter: { kind: 'select', options: dueSources.map(value => ({ value, label: word(c, 'src_' + value) })) } },
    { key: 'dueDate', header: c.dueDate, value: r => r.withheld ? c.withheld : r.dueDate ? day(r.dueDate, language) : c.needsReview },
    { key: 'step', header: c.timing, value: r => (r.step === null ? c.withheld : stepName(c, r.step)) + levelNote(c, r.level) },
    { key: 'state', header: c.status, value: r => r.state, cell: r => <Outcome c={c} r={r}/>,
      filter: { kind: 'select', options: [...deliveryStates.map(value => ({ value: value as string, label: value === 'SENT' ? `${c.ds_IN_APP_SENT} / ${c.ds_SENT}` : word(c, 'ds_' + value) })), { value: 'NO_RECIPIENT', label: c.noRecipient }] } },
  ]
  const commands: GridCommand<DueReminder>[] = [{ key: 'view', kind: 'view', run: rows => setOpen(rows[0]) }]
  return <>
    {list.data?.emailState === 'NOT_CONFIGURED' && <p role="status" data-state="email-not-configured" className="vessel-registry__hint">{c.emailNotConfigured}</p>}
    <EntityGrid id="due-notice-deliveries" label={c.deliveriesTitle} mode="server" columns={columns} rows={list.data?.items ?? []} total={list.data?.total ?? 0} rowKey={r => r.id} rowLabel={r => `${subject(r)} ${r.vesselName ?? ''}`}
      query={query} onQueryChange={q => { setOpen(null); setQuery(q) }} commands={commands} selection="single" onOpen={setOpen} loading={list.loading} error={list.failed ? dueNoticeFailure(c, list.error) : null}
      onRetry={list.retry} emptyText={c.empty} language={language}/>
    {open && <section className="vessel-registry__section" aria-label={subject(open)} data-reminder={open.id}><h2>{subject(open)}{open.vesselName && <> · <bdi>{open.vesselName}</bdi></>}</h2>
      {open.withheld && <p role="note" data-state="withheld">{c.withheldHint}</p>}
      <p>{open.dueDate ? `${day(open.dueDate, language)} · ` : ''}{open.step === null ? c.withheld : stepName(c, open.step)}{levelNote(c, open.level)} · <bdi>{open.ruleName ?? c.noName}</bdi> ({c.revision} {open.ruleRevision})</p>
      {open.state === 'NO_RECIPIENT' ? <p role="status">{open.level === 'RULE' ? c.byRuleNoTarget : c.noRecipientHint}</p> : <ul>{open.deliveries.map(d => <li key={d.id} data-delivery={d.state}>
        <PersonRef id={d.recipientId} locale={language}/>{d.roles.length > 0 && ` (${d.roles.map(r => roleName(c, r)).join(', ')})`} · {word(c, 'ch_' + d.channel)} · <span data-slot="badge" data-tone={tone(d.state)}>{deliveryName(c, d.channel, d.state)}</span>
        {d.completedAt && <> · {when(d.completedAt)}</>}{d.errorCode && <> · {word(c, 'er_' + d.errorCode)}</>}{d.nextAttemptAt && <> · {fill(c.nextAttempt, { date: when(d.nextAttemptAt), n: d.attempts })}</>}</li>)}</ul>}
      <div className="vessel-registry__actions"><Button size="sm" variant="outline" onClick={() => setOpen(null)}>{c.close}</Button></div>
    </section>}
  </>
}
