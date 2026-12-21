import { useMemo, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { ConfirmAction, DefinitionFacts, DefinitionGrid, DefinitionPanel, EntityGrid, FormField, fieldProps, patternText, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import { CompanyRuleKindPanel, type CompanyRuleKindView } from './CompanyRulesPanel'
import { ruleWord } from './CompanyRuleParts'
import { companyRuleCommand, emptyRule, ruleKey, ruleShape, type RuleItem, type RuleKind } from './company-rule-api'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { useOnline } from './UatWorkspace'
import { session as readSession } from './api'
import { BilingualTextField } from './BilingualTextField'
import { englishWordingLabel, localizedText } from './bilingual-display'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Limanlar / Tedarikçiler / İş izni iş türleri / Zorunlu sertifikalar".
// These lists already exist as versioned company rules (CompanyRulePolicy PORT_LIST, SUPPLIER_LIST, PTW_WORK_TYPES, REQUIRED_CERTIFICATES):
// a record stores the code and the list version it used. The page opens on a grid of the entries; New / Edit / Delete change the draft version
// (suppliers: the version editor below the grid; the other lists: the side panel, see CompanyEntryGrid). Nothing changes for the records until another person approves the draft.
const copy = localizedCopy('CompanyListWorkspace_tsx_copy')
export type CompanyListPage = 'ports' | 'suppliers' | 'ptw-work-types' | 'required-certificates'
export const companyListKinds: Record<CompanyListPage, RuleKind> = { ports: 'PORT_LIST', suppliers: 'SUPPLIER_LIST', 'ptw-work-types': 'PTW_WORK_TYPES', 'required-certificates': 'REQUIRED_CERTIFICATES' }
const intro: Record<CompanyListPage, 'introPorts' | 'introSuppliers' | 'introPtw' | 'introCertificates'> = { ports: 'introPorts', suppliers: 'introSuppliers', 'ptw-work-types': 'introPtw', 'required-certificates': 'introCertificates' }
const fill = (text: string, values: Record<string, string | number>) => text.replace(/\{\{(\w+)\}\}/g, (all, name: string) => name in values ? String(values[name]) : all)

export function CompanyListWorkspace({ page }: { page: CompanyListPage }) {
  const [language] = useAppLanguage(), offline = useOnline(), kind = companyListKinds[page], c = copy[language]
  const base = '/app/' + page
  return <EntityWorkspace base={base} title={c.eyebrow} testId={page} className="company-list-workspace" notFound={c.notFound}>
    {({ session }) => <CompanyRuleKindPanel kind={kind} language={language} user={session} offline={offline} title={page} versionsInPanel={page !== 'suppliers'}>
      {view => <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={ruleWord(view.c, 'kind_' + kind)} description={<span>{c[intro[page]]}</span>}/>
        {page === 'suppliers' ? <CompanyListGrid page={page} kind={kind} view={view}/> : <CompanyEntryGrid page={page} kind={kind} view={view}/>}
      </>}
    </CompanyRuleKindPanel>}
  </EntityWorkspace>
}

function CompanyListGrid({ page, kind, view }: { page: CompanyListPage; kind: RuleKind; view: CompanyRuleKindView }) {
  const [language] = useAppLanguage(), c = copy[language], { approved, draft, list, disabled, run, edit } = view, rc = view.c
  const [query, setQuery] = useGridQueryState({ initial: { sort: 'key' } })
  const areas = ruleShape[kind].areas
  const rows = approved?.content.items ?? []
  const columns = useMemo<GridColumn<RuleItem>[]>(() => [
    { key: 'key', header: rc.entryCode, value: r => r.key, sortable: true },
    { key: 'text', header: rc.entryName, value: r => r.text === null ? null : localizedText(language, r.text, r.textEn), cell: r => r.text === null ? '—' : localizedText(language, r.text, r.textEn), sortable: true },
    ...(areas ? [{ key: 'area', header: rc.vessels, value: (r: RuleItem) => r.area, cell: (r: RuleItem) => r.area ? ruleWord(rc, 'ar_' + r.area) : '—',
      filter: { kind: 'select' as const, options: areas.map(a => ({ value: a, label: ruleWord(rc, 'ar_' + a) })) } }] : []),
  ], [rc, areas, language])
  // Another person's draft cannot be changed here; it is approved or withdrawn first (the server decides canEdit).
  const locked = !!draft && !draft.canEdit
  const remove = (row: RuleItem) => {
    const source = draft ?? approved
    if (!source) return
    const content = { ...source.content, items: source.content.items.filter(i => i.key !== row.key) }
    void run(companyRuleCommand('', { id: draft?.id ?? crypto.randomUUID(), kind, expectedVersion: draft?.version ?? null, content }))
  }
  const commands: GridCommand<RuleItem>[] = list.canDraft ? [
    { key: 'new', kind: 'new', disabledReason: () => locked ? c.draftLocked : disabled ? c.unavailable : null, run: () => edit() },
    { key: 'edit', kind: 'edit', disabledReason: () => locked ? c.draftLocked : disabled ? c.unavailable : null, run: () => edit() },
    { key: 'delete', kind: 'delete', selection: 'one', disabledReason: () => locked ? c.draftLocked : disabled ? c.unavailable : null,
      confirm: rows => fill(c.deleteConfirm, { code: rows[0]?.key ?? '' }), run: rows => remove(rows[0]) },
  ] : []
  return <>
    <p role="note" data-state="governed">{c.governance}</p>
    {approved
      ? <p role="status" data-state="in-use">{fill(c.inUse, { revision: approved.revision, date: approved.approvedAt ? formatInstant(approved.approvedAt) : '—' })}</p>
      : <p role="status" data-state="not-configured">{c.noneApproved}</p>}
    {draft && <p role="status" data-state="draft-waiting">{fill(c.draftWaiting, { revision: draft.revision, count: draft.content.items.length })}</p>}
    <EntityGrid id={page} label={ruleWord(rc, 'kind_' + kind)} mode="client" columns={columns} rows={rows} rowKey={r => r.key} rowLabel={r => `${r.key} ${r.text ?? ''}`}
      query={query} onQueryChange={setQuery} commands={commands} selection="single" exportName={page} emptyText={approved ? c.empty : c.noneApproved} language={language}/>
  </>
}

/**
 * DEF-GRID-20261215: ports, permit work types and required certificates with the standard commands on one entry: New, View, Edit, Delete.
 * The grid shows the entries in use together with what the open draft changes, so a new entry is visible at once. Every change goes into the draft
 * version; "Versions and approval" opens the whole list (title, basis, history and the approval by another person).
 */
type Entry = { item: RuleItem; state: 'APPROVED' | 'DRAFT' | 'changed' | 'removed' }
type Mode = { kind: 'view' | 'edit'; key: string } | { kind: 'new' } | { kind: 'versions' } | null
export function companyEntries(approved: readonly RuleItem[], draft: readonly RuleItem[] | null): Entry[] {
  if (!draft) return approved.map(item => ({ item, state: 'APPROVED' }))
  const same = (a: RuleItem, b: RuleItem) => a.text === b.text && (a.textEn ?? null) === (b.textEn ?? null) && a.area === b.area
  return [...draft.map((item): Entry => { const old = approved.find(a => a.key === item.key); return { item, state: !old ? 'DRAFT' : same(old, item) ? 'APPROVED' : 'changed' } }),
    ...approved.filter(a => !draft.some(d => d.key === a.key)).map((item): Entry => ({ item, state: 'removed' }))]
}

function CompanyEntryGrid({ page, kind, view }: { page: CompanyListPage; kind: RuleKind; view: CompanyRuleKindView }) {
  const [language] = useAppLanguage(), c = copy[language], { approved, draft, list, disabled, run, versions } = view, rc = view.c
  const pt = (key: string) => patternText('entity.' + key, undefined, language)
  const [mode, setMode] = useState<Mode>(null), areas = ruleShape[kind].areas, title = ruleWord(rc, 'kind_' + kind)
  const rows = useMemo(() => companyEntries(approved?.content.items ?? [], draft ? draft.content.items : null), [approved, draft])
  // Another person's draft cannot be changed here; it is approved or withdrawn first (the server decides canEdit).
  const blocked = draft && !draft.canEdit ? c.draftLocked : disabled ? c.unavailable : null
  const write = (change: (items: RuleItem[]) => RuleItem[]) => {
    const source = draft ?? approved, content = source?.content ?? emptyRule()
    setMode(null)
    void run(companyRuleCommand('', { id: draft?.id ?? crypto.randomUUID(), kind, expectedVersion: draft?.version ?? null, content: { ...content, items: change(content.items) } }))
  }
  const remove = (key: string) => write(items => items.filter(i => i.key !== key))
  const deleteText = (key: string) => fill(c.deleteConfirm, { code: key })
  const areaName = (area: string | null) => area ? ruleWord(rc, 'ar_' + area) : '—'
  const commands: GridCommand<Entry>[] = list.canDraft ? [
    { key: 'new', kind: 'new', disabledReason: () => blocked, run: () => setMode({ kind: 'new' }) },
    { key: 'edit', kind: 'edit', hidden: r => r.state === 'removed', disabledReason: () => blocked, run: picked => setMode({ kind: 'edit', key: picked[0].item.key }) },
    { key: 'delete', kind: 'delete', selection: 'one', hidden: r => r.state === 'removed', disabledReason: () => blocked, confirm: picked => deleteText(picked[0]?.item.key ?? ''), run: picked => remove(picked[0].item.key) },
  ] : []
  const badge = (r: Entry) => <Badge tone={r.state === 'APPROVED' ? 'success' : 'warning'} data-entry-state={r.state}>{r.state === 'changed' ? pt('changedInDraft') : r.state === 'removed' ? pt('removedInDraft') : ruleWord(rc, 'st_' + r.state)}</Badge>
  const row = mode && 'key' in mode ? rows.find(r => r.item.key === mode.key) ?? null : null, close = () => setMode(null), editable = list.canDraft && !blocked
  const panel = mode?.kind === 'versions' ? <DefinitionPanel title={pt('versions')} eyebrow={title} onClose={close} language={language} testId="company-list-versions"
        stage={draft ? 'review' : approved ? 'published' : 'unknown'} fourEyes={!!draft && list.canApprove}>{versions}</DefinitionPanel>
    : mode?.kind === 'new' && editable ? <EntryForm key="new" item={null} taken={rows.map(r => r.item.key)} areas={areas} rc={rc} title={title} onClose={close} onSave={item => write(items => [...items, item])}/>
    : mode?.kind === 'edit' && row && editable ? <EntryForm key={row.item.key} item={row.item} taken={[]} areas={areas} rc={rc} title={title} onClose={close} onSave={item => write(items => items.map(i => i.key === item.key ? item : i))}/>
    : row && <DefinitionPanel key={row.item.key} title={row.item.text === null ? row.item.key : localizedText(language, row.item.text, row.item.textEn)} eyebrow={title} code={row.item.key} onClose={close} language={language} testId="company-entry"
        actions={editable && row.state !== 'removed' ? <><Button type="button" variant="outline" onClick={() => setMode({ kind: 'edit', key: row.item.key })}>{pt('command.edit')}</Button>
          <ConfirmAction variant="destructive" label={pt('command.delete')} title={pt('command.delete')} description={deleteText(row.item.key)} onConfirm={() => remove(row.item.key)} language={language}/></> : undefined}>
        <DefinitionFacts items={[{ key: 'code', label: rc.entryCode, value: row.item.key }, { key: 'name', label: rc.entryName, value: row.item.text ?? '—' },
          ...(row.item.textEn ? [{ key: 'nameEn', label: englishWordingLabel(language, rc.entryName), value: row.item.textEn }] : []),
          ...(areas ? [{ key: 'area', label: rc.vessels, value: areaName(row.item.area) }] : []), { key: 'state', label: patternText('status', undefined, language), value: badge(row) }]}/>
        {blocked && list.canDraft && <p role="note">{blocked}</p>}</DefinitionPanel>
  return <>
    <p role="note" data-state="governed">{c.governance}</p>
    {approved
      ? <p role="status" data-state="in-use">{fill(c.inUse, { revision: approved.revision, date: approved.approvedAt ? formatInstant(approved.approvedAt) : '—' })}</p>
      : <p role="status" data-state="not-configured">{c.noneApproved}</p>}
    {draft && <p role="status" data-state="draft-waiting">{fill(c.draftWaiting, { revision: draft.revision, count: draft.content.items.length })}</p>}
    <DefinitionGrid id={page} label={title} language={language} rows={rows} rowKey={r => r.item.key} rowTitle={r => r.item.text === null ? r.item.key : localizedText(language, r.item.text, r.item.textEn)} titleHeader={rc.entryName} commands={commands}
      selected={row?.item.key ?? null} onSelect={key => setMode({ kind: 'view', key })} exportName={page} empty={approved ? c.empty : c.noneApproved} panel={panel}
      toolbar={<Button type="button" variant="outline" size="sm" aria-pressed={mode?.kind === 'versions'} onClick={() => setMode({ kind: 'versions' })}>{pt('versions')}</Button>}
      columns={[{ key: 'key', header: rc.entryCode, cell: r => r.item.key, value: r => r.item.key },
        ...(areas ? [{ key: 'area', header: rc.vessels, cell: (r: Entry) => areaName(r.item.area), value: (r: Entry) => r.item.area, filter: { kind: 'select' as const, options: areas.map(a => ({ value: a, label: ruleWord(rc, 'ar_' + a) })) } }] : []),
        { key: 'state', header: patternText('status', undefined, language), cell: badge }]}/>
  </>
}

/** One entry. The code of a saved entry is fixed, because saved records keep their link by it; the area is one closed choice of the list. */
function EntryForm({ item, taken, areas, rc, title, onClose, onSave }: { item: RuleItem | null; taken: readonly string[]; areas: readonly string[] | undefined; rc: CompanyRuleKindView['c']; title: string; onClose: () => void; onSave: (item: RuleItem) => void }) {
  const [language] = useAppLanguage(), [key, setKey] = useState(item?.key ?? ''), [text, setText] = useState(item?.text ?? ''), [textEn, setTextEn] = useState(item?.textEn ?? ''), [area, setArea] = useState(item?.area ?? '')
  const keyBad = !item && key !== '' && (!ruleKey.test(key) || taken.includes(key)), ready = (item !== null || key !== '' && !keyBad) && text.trim() !== '' && (!areas || area !== '')
  const label = patternText(item ? 'entity.command.edit' : 'entity.command.new', undefined, language)
  return <DefinitionPanel title={item ? item.text ?? item.key : label} eyebrow={title} code={item?.key} stage="draft" onClose={onClose} language={language} testId="company-entry-form">
    <form className="parameter-form" aria-label={`${label}: ${title}`} noValidate onSubmit={e => { e.preventDefault(); if (ready) onSave({ ...(item ?? { required: null, allowNotApplicable: null }), key, text: text.trim(), textEn: textEn.trim() || null, area: area || null }) }}>
      {!item && <FormField id="company-entry-code" label={rc.entryCode} required hint={rc.codeHint} error={keyBad ? rc.codeHint : null} language={language}>
        <input {...fieldProps('company-entry-code', keyBad ? rc.codeHint : null, true)} maxLength={40} value={key} onChange={e => setKey(e.target.value.toUpperCase())}/></FormField>}
      {/* UXF-08: the name with its English wording and "AI ile çevir" (company switch ai.translation.enabled). */}
      <BilingualTextField label={rc.entryName} language={language} csrf={async () => (await readSession(new AbortController().signal)).csrfToken ?? ''}
        tr={{ id: 'company-entry-name', value: text, onChange: setText, maxLength: 200, required: true }}
        en={{ id: 'company-entry-nameEn', value: textEn, onChange: setTextEn, maxLength: 200 }}/>
      {areas && <FormField id="company-entry-area" label={rc.vessels} required language={language}><select {...fieldProps('company-entry-area')} value={area} onChange={e => setArea(e.target.value)}>
        <option value="">{rc.p.choose}</option>{areas.map(a => <option key={a} value={a}>{ruleWord(rc, 'ar_' + a)}</option>)}</select></FormField>}
      <div className="definition-panel__actions"><Button type="submit" disabled={!ready}>{rc.r.save}</Button><Button type="button" variant="outline" onClick={onClose}>{patternText('entity.cancel', undefined, language)}</Button></div>
    </form>
  </DefinitionPanel>
}
