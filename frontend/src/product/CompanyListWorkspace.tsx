import { useMemo } from 'react'
import { EntityGrid, useGridQueryState, type GridColumn, type GridCommand } from '../components/patterns'
import { useAppLanguage } from '../i18n'
import { localizedCopy } from '../i18n/messages'
import { formatInstant } from '../lib/datetime'
import { CompanyRuleKindPanel, type CompanyRuleKindView } from './CompanyRulesPanel'
import { ruleWord } from './CompanyRuleParts'
import { companyRuleCommand, ruleShape, type RuleItem, type RuleKind } from './company-rule-api'
import { PurchasingLink } from './PurchasingLink'
import { EntityWorkspace } from './EntityWorkspace'
import { EnterprisePageHeader } from './EnterprisePatterns'
import { useOnline } from './UatWorkspace'

// MD-03 (docs/analysis/product-ux-gap-20261211.md §3): "Tanımlamalar › Limanlar / Tedarikçiler / İş izni iş türleri / Zorunlu sertifikalar".
// These lists already exist as versioned company rules (CompanyRulePolicy PORT_LIST, SUPPLIER_LIST, PTW_WORK_TYPES, REQUIRED_CERTIFICATES):
// a record stores the code and the list version it used. The page opens on a grid of the entries in use; New / Edit open the draft
// version below the grid, Delete removes the entry from a draft. Nothing changes for the records until another person approves the draft.
const copy = localizedCopy('CompanyListWorkspace_tsx_copy')
export type CompanyListPage = 'ports' | 'suppliers' | 'ptw-work-types' | 'required-certificates'
export const companyListKinds: Record<CompanyListPage, RuleKind> = { ports: 'PORT_LIST', suppliers: 'SUPPLIER_LIST', 'ptw-work-types': 'PTW_WORK_TYPES', 'required-certificates': 'REQUIRED_CERTIFICATES' }
const intro: Record<CompanyListPage, 'introPorts' | 'introSuppliers' | 'introPtw' | 'introCertificates'> = { ports: 'introPorts', suppliers: 'introSuppliers', 'ptw-work-types': 'introPtw', 'required-certificates': 'introCertificates' }
const fill = (text: string, values: Record<string, string | number>) => text.replace(/\{\{(\w+)\}\}/g, (all, name: string) => name in values ? String(values[name]) : all)

export function CompanyListWorkspace({ page }: { page: CompanyListPage }) {
  const [language] = useAppLanguage(), offline = useOnline(), kind = companyListKinds[page], c = copy[language]
  const base = '/app/' + page
  return <EntityWorkspace base={base} title={c.eyebrow} testId={page} className="company-list-workspace" notFound={c.notFound}>
    {({ session, go }) => <CompanyRuleKindPanel kind={kind} language={language} user={session} offline={offline} title={page}>
      {view => <>
        <EnterprisePageHeader eyebrow={c.eyebrow} title={ruleWord(view.c, 'kind_' + kind)} description={<span>{c[intro[page]]}</span>}/>
        {page === 'suppliers' && <PurchasingLink to="supplier-master" go={go}/>}
        <CompanyListGrid page={page} kind={kind} view={view}/>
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
    { key: 'text', header: rc.entryName, value: r => r.text, cell: r => r.text ?? '—', sortable: true },
    ...(areas ? [{ key: 'area', header: rc.vessels, value: (r: RuleItem) => r.area, cell: (r: RuleItem) => r.area ? ruleWord(rc, 'ar_' + r.area) : '—',
      filter: { kind: 'select' as const, options: areas.map(a => ({ value: a, label: ruleWord(rc, 'ar_' + a) })) } }] : []),
  ], [rc, areas])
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
