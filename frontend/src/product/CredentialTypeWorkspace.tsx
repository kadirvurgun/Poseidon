import { useCallback, useState } from 'react'
import { useAppLanguage } from '../i18n'
import { localizedCopy, localizedText } from '../i18n/messages'
import { session as readSession, type Session } from './api'
import { navigateTo } from './app-navigation'
import { credentialTypeApi, parseCodes, parseDays, typeGroups, typeStates, type CredentialType } from './credential-type-api'
import { EnterpriseChrome } from './EnterpriseChrome'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { hrCommand } from './hr-api'
import { HrFieldErrors, HrForm, HrNotice, HrState, hrCopy, showTime, useHrCommand, useHrData, type Field } from './hr-shared'
import { useOnline } from './UatWorkspace'
import { ListGrid } from './ListGrid'
import { DefinitionPanel, type GridColumn } from '../components/patterns'

// STCW-02 (53.01 §9; PO-20261219-02 paragraph 79-99, 144-145): personnel document type catalog under Settings. HR/crewing drafts a type;
// another person publishes it (four eyes). Candidate STCW content is loaded as drafts and is never active until published.
export const typeCopy = localizedCopy('CredentialTypes_tsx_copy')
type Copy = (typeof typeCopy)['en']
const say = (c: Copy, key: string) => (c as Record<string, string>)[key] ?? key
const fill = (template: string, values: Record<string, string | number>) => template.replace(/\{\{\s*(\w+)\s*\}\}/g, (_, k: string) => String(values[k] ?? ''))
const base = '/app/credential-types'
const wanted = () => { const v = new URLSearchParams(window.location.search).get('type'); return v && /^[0-9a-fA-F-]{36}$/.test(v) ? v : null }
const yesNo = (c: Copy) => [['true', c.yes], ['false', c.no]] as const

function fields(c: Copy, x?: CredentialType): Field[] {
  return [
    { name: 'code', label: c.code, max: 40, hint: x ? c.codeFixed : c.codeHint, initial: x?.code ?? '', required: true },
    { name: 'name', label: c.name, max: 200, initial: x?.name ?? '', required: true },
    { name: 'group', label: c.group, kind: 'select', options: typeGroups.map(g => [g, say(c, 'group_' + g)] as const), initial: x?.group ?? 'Coc' },
    { name: 'stcwReference', label: c.stcwReference, max: 200, hint: c.referenceHint, initial: x?.stcwReference ?? '' },
    { name: 'noExpiryAllowed', label: c.noExpiryAllowed, kind: 'select', options: yesNo(c), initial: x ? String(x.noExpiryAllowed) : 'false' },
    { name: 'defaultValidityMonths', label: c.defaultValidityMonths, kind: 'number', min: 1, max: 240, hint: c.validityHint, initial: x?.defaultValidityMonths?.toString() ?? '' },
    { name: 'endorsementRequired', label: c.endorsementRequired, kind: 'select', options: yesNo(c), initial: x ? String(x.endorsementRequired) : 'false' },
    { name: 'noticeDays', label: c.noticeDays, max: 64, hint: c.noticeHint, initial: x?.noticeDays?.join(', ') ?? '' },
    { name: 'substitutes', label: c.substitutes, max: 500, hint: c.substitutesHint, initial: x?.substitutes.join(', ') ?? '' },
    { name: 'notes', label: c.notes, kind: 'area', max: 1000, initial: x?.notes ?? '' },
  ]
}
const body = (v: Record<string, string | null>) => ({ code: v.code, name: v.name, group: v.group, stcwReference: v.stcwReference,
  defaultValidityMonths: v.defaultValidityMonths ? Number(v.defaultValidityMonths) : null, noExpiryAllowed: v.noExpiryAllowed === 'true',
  endorsementRequired: v.endorsementRequired === 'true', noticeDays: parseDays(v.noticeDays), substitutes: parseCodes(v.substitutes), notes: v.notes })

export function CredentialTypeWorkspace() {
  const [lang, setLanguage] = useAppLanguage(), c = typeCopy[lang], title = c.title
  const t = { ...hrCopy[lang], ...Object.fromEntries(Object.entries(c).filter(([k]) => k.startsWith('code_') || k.startsWith('f_'))) }
  const [user, setUser] = useState<Session | null>(null), [reload, setReload] = useState(0), [open, setOpen] = useState<string | null>(wanted)
  const [state, setState] = useState<'' | typeof typeStates[number]>('')
  // QA-045 / QA-011 (UAT 29.12.2026): "New" opens the creation form as its own page (breadcrumb, Back to list) instead of a second,
  // folded creation area under the list; the STCW candidate loader sits on that page as well.
  const [creating, setCreating] = useState(false)
  const offline = useOnline(), refresh = useCallback(() => setReload(x => x + 1), [])
  const onDone = useCallback((id: string) => { history.replaceState(null, '', `${base}?type=${id}`); setCreating(false); setOpen(id); refresh() }, [refresh])
  const cmd = useHrCommand(user, offline, onDone), disabled = cmd.busy || offline || cmd.notice === 'uncertain'
  const list = useHrData(`credential-types:${reload}:${state}`, async signal => { setUser(await readSession(signal)); return credentialTypeApi.list(signal, state || undefined) })
  const data = list.data, current = data?.items.find(x => x.id === open) ?? null
  const status = (x: CredentialType, targetState: string, reason: string | null) =>
    void cmd.run(hrCommand('POST', `credential-types/${x.id}/status`, { expectedVersion: x.version, targetState, reason }))
  const validity = (x: CredentialType) => x.noExpiryAllowed ? c.noExpiry : x.defaultValidityMonths ? fill(c.months, { months: x.defaultValidityMonths }) : '—'
  const stateWord = (x: CredentialType) => say(c, 'state_' + x.state) + (x.provenance === 'CandidateUnverified' ? ` · ${c.candidate}` : '')
  const columns: GridColumn<CredentialType>[] = [
    { key: 'code', header: c.code, keep: true, value: x => x.code, sortable: true, filter: { kind: 'text' }, cell: x => <bdi>{x.code}</bdi> },
    { key: 'name', header: c.name, value: x => x.name, sortable: true, filter: { kind: 'text' } },
    { key: 'group', header: c.group, value: x => x.group, text: x => say(c, 'group_' + x.group), cell: x => say(c, 'group_' + x.group), sortable: true,
      filter: { kind: 'select', options: typeGroups.map(g => ({ value: g, label: say(c, 'group_' + g) })) } },
    { key: 'stcw', header: c.stcwReference, value: x => x.stcwReference ?? '', cell: x => x.stcwReference ?? '—', sortable: true },
    { key: 'validity', header: c.validity, value: validity, sortable: true },
    { key: 'state', header: c.status, value: x => x.state, text: stateWord, sortable: true,
      cell: x => <span className="state-badge" data-state={x.state} data-record={x.id}>{stateWord(x)}</span> },
  ]
  return <div className="product-shell enterprise-shell hr-workspace">
    <EnterpriseChrome session={user} language={lang} onLanguageChange={setLanguage} onNavigate={href => cmd.busy || navigateTo(href)} title={title} mainId="credential-types-main"/>
    <main id="credential-types-main" tabIndex={-1} aria-busy={list.loading || cmd.busy} data-testid="credential-types">
      <EnterprisePageHeader eyebrow={localizedText(lang, 'pairs.m_d3f1000000000009')} title={title} description={c.hint}/>
      {offline && <p role="alert" data-state="offline">{t.offline}</p>}
      <HrNotice t={t} cmd={cmd} offline={offline} reload={refresh}/>
      {/* UAT QA-023 (30.12.2026): a refused type names its fields (code, name, validity, notice days…), marked on the open form; a duplicate code (409) marks the code field. */}
      {!data ? <HrState t={t} loading={list.loading} error={list.error} retry={refresh}/> : <HrFieldErrors.Provider value={cmd.code === 'credential_type_code_duplicate' ? { ...cmd.errors, code: ['duplicate'] } : cmd.errors}>
        {/* PO6-D (PO UAT 23.12.2026 "Grid olmayan sayfalar · Belge türü kataloğu"): the catalog is the standard grid. The state choice asks the
            server; search, sort and the other filters act on the listed types. View opens the type beside the list with its own steps (edit,
            publish by another person, retire, cancel), which the server allows per type. */}
        <ListGrid id="credential-types-grid" label={title} language={lang} rows={data.items} columns={columns} rowKey={x => x.id} rowLabel={x => `${x.code} · ${x.name}`}
          onOpen={x => { setCreating(false); setOpen(x.id) }} openOnClick activeKey={open} exportName="credential-types" emptyText={<span data-state="empty">{c.empty}</span>}
          create={data.canCreate ? { label: c.add, run: () => { setOpen(null); setCreating(true) } } : null}
          toolbar={<label>{c.filterState}{' '}<select value={state} onChange={e => setState(e.target.value as typeof state)}>
            <option value="">{c.all}</option>{typeStates.map(s => <option key={s} value={s}>{say(c, 'state_' + s)}</option>)}</select></label>}
          panel={creating && data.canCreate ? <DefinitionPanel title={c.add} eyebrow={title} language={lang} onClose={() => setCreating(false)} testId="credential-type-new">
            <div id="credential-type-new-box"><HrForm t={t} id="credential-type-new" label={c.add} submit={c.saveDraft} disabled={disabled} fields={fields(c)} page onCancel={() => setCreating(false)}
              onSubmit={v => void cmd.run(hrCommand('POST', 'credential-types', { expectedVersion: null, ...body(v) }))}><p>{c.draftHint}</p></HrForm></div>
            {data.canLoadCandidates && <HrForm t={t} id="credential-type-candidates" label={c.loadCandidates} submit={c.loadCandidates} disabled={disabled} fields={[]}
              onSubmit={() => void cmd.run(hrCommand('POST', 'credential-types/candidates', { confirm: true }))}><p>{fill(c.candidatesHint, { count: data.candidateCount })}</p></HrForm>}
          </DefinitionPanel> : current ? <DefinitionPanel key={`${current.id}:${current.version}`} title={`${current.code} · ${current.name}`} eyebrow={title} language={lang} onClose={() => setOpen(null)} testId="credential-type-record">
            <TypeCard c={c} t={t} x={current} disabled={disabled} lang={lang}
              save={v => void cmd.run(hrCommand('PUT', `credential-types/${current.id}`, { expectedVersion: current.version, ...body(v) }))} status={status}/></DefinitionPanel> : null}/>
        <p className="form-section__description">{fill(c.defaultTiers, { days: data.defaultNoticeDays.join(' / ') })} {c.boundary}</p>
      </HrFieldErrors.Provider>}
    </main>
  </div>
}

function TypeCard({ c, t, x, disabled, lang, save, status }: { c: Copy; t: typeof hrCopy['en']; x: CredentialType; disabled: boolean; lang: string
  save: (v: Record<string, string | null>) => void; status: (x: CredentialType, state: string, reason: string | null) => void }) {
  return <section className="entity-card-section" aria-label={x.code} data-type={x.id}><h3><bdi>{x.code}</bdi> · {x.name}</h3>
    <dl className="hr-facts">
      <dt>{c.status}</dt><dd>{say(c, 'state_' + x.state)}</dd>
      <dt>{c.endorsementRequired}</dt><dd>{x.endorsementRequired ? c.yes : c.no}</dd>
      <dt>{c.noticeDays}</dt><dd>{x.noticeDays?.join(' / ') ?? c.tenantDefault}</dd>
      <dt>{c.substitutes}</dt><dd>{x.substitutes.length ? x.substitutes.join(', ') : '—'}</dd>
      <dt>{c.provenance}</dt><dd>{say(c, 'provenance_' + x.provenance)}</dd>
      <dt>{c.createdAt}</dt><dd>{showTime(lang, x.createdAt, null, t)}</dd>
      {x.approvedAt && <><dt>{c.approvedAt}</dt><dd>{showTime(lang, x.approvedAt, null, t)}</dd></>}
      {x.statusReason && <><dt>{c.reason}</dt><dd>{x.statusReason}</dd></>}
    </dl>
    {x.state === 'Draft' && !x.canPublish && <p data-state="four-eyes">{c.fourEyes}</p>}
    {x.canEdit && <HrForm t={t} id={`credential-type-edit-${x.id}`} label={c.edit} submit={c.saveDraft} disabled={disabled} fields={fields(c, x)} onSubmit={save}/>}
    {x.canPublish && <HrForm t={t} id={`credential-type-publish-${x.id}`} label={c.publish} submit={c.publish} disabled={disabled}
      fields={[{ name: 'reason', label: c.reason, kind: 'area', max: 500, required: true }]} onSubmit={v => status(x, 'Active', v.reason)}><p>{c.publishHint}</p></HrForm>}
    {x.canRetire && <HrForm t={t} id={`credential-type-retire-${x.id}`} label={c.retire} submit={c.retire} disabled={disabled}
      fields={[{ name: 'reason', label: c.reason, kind: 'area', max: 500, required: true }]} onSubmit={v => status(x, 'Retired', v.reason)}><p>{c.retireHint}</p></HrForm>}
    {x.canCancel && <HrForm t={t} id={`credential-type-cancel-${x.id}`} label={c.cancel} submit={c.cancel} disabled={disabled}
      fields={[{ name: 'reason', label: c.reason, kind: 'area', max: 500, required: true }]} onSubmit={v => status(x, 'Cancelled', v.reason)}/>}
  </section>
}
