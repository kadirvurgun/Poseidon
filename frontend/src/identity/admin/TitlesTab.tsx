import { useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import { ConfirmAction, DefinitionFacts, DefinitionGrid, DefinitionPanel, DeleteRecord } from '../../components/patterns/DefinitionGrid'
import type { GridCommand } from '../../components/patterns/EntityGrid'
import { usePatternText } from '../../components/patterns/text'
import { RecordFormActions } from '../../components/patterns/RecordForm'
import type { Locale } from '../../i18n'
import { identityAdminApi, type JobTitle } from '../identity-admin-api'
import { identitySharedCopy } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead } from './admin-shared'
import { AboutNote } from '../../components/patterns/AboutNote'

// IDENTITY-LOCAL-01 "Ünvanlar": the tenant's job title catalog (shown on profiles). DEF-GRID-20261215: the standard definition
// grid with New / View / Edit / Deactivate or Activate / Delete. A title that an account carries is retired, never deleted
// (the server refuses with resource_in_use); it stays on those accounts but cannot be newly chosen.
export function TitlesTab({ language }: { language: Locale }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language], pt = usePatternText(language)
  const list = useRead(signal => identityAdminApi.jobTitles(signal), [])
  const cmd = useCommand()
  const [selected, setSelected] = useState<string | null>(null), [mode, setMode] = useState<'view' | 'edit' | 'new'>('view')
  const [code, setCode] = useState(''), [name, setName] = useState('')
  const codeOk = /^[A-Z][A-Z0-9_-]{1,39}$/.test(code), manage = !!list.value?.canManage
  const row = list.value?.items.find(x => x.id === selected) ?? null
  const show = (id: string) => { cmd.clear(); setMode('view'); setSelected(id) }
  const startNew = () => { cmd.clear(); setSelected(null); setCode(''); setName(''); setMode('new') }
  const startEdit = (title: JobTitle) => { cmd.clear(); setName(title.name); setSelected(title.id); setMode('edit') }
  const close = () => { setSelected(null); setMode('view') }
  const create = async () => {
    if (!codeOk || !name.trim()) return
    if (await cmd.run(signal => identityAdminApi.createJobTitle({ code, name: name.trim() }, signal), 'created') !== undefined) { close(); list.reload() }
  }
  const update = async (title: JobTitle, patch: { name?: string; status?: JobTitle['status'] }) => {
    if (await cmd.run(signal => identityAdminApi.updateJobTitle(title.id, { name: patch.name ?? title.name, status: patch.status ?? title.status, expectedVersion: title.version }, signal)) !== undefined) {
      setMode('view'); list.reload()
    }
  }
  const remove = async (title: JobTitle) => {
    if (await cmd.run(signal => identityAdminApi.deleteJobTitle(title.id, title.version, signal), 'deleted', pt('entity.deleted', { name: title.name })) !== undefined) { close(); list.reload() }
  }
  const named = (title: JobTitle | undefined) => ({ name: title ? `${title.name} (${title.code})` : '' })
  const commands: GridCommand<JobTitle>[] = manage ? [
    { key: 'new', kind: 'new', run: startNew },
    { key: 'edit', kind: 'edit', run: rows => startEdit(rows[0]) },
    { key: 'retire', kind: 'retire', selection: 'one', hidden: x => x.status === 'Retired', confirm: rows => pt('entity.retireConfirm', named(rows[0])), run: rows => update(rows[0], { status: 'Retired' }) },
    { key: 'activate', kind: 'activate', hidden: x => x.status === 'Active', confirm: rows => pt('entity.activateConfirm', named(rows[0])), run: rows => update(rows[0], { status: 'Active' }) },
    { key: 'delete', kind: 'delete', selection: 'one', confirm: rows => pt('entity.deleteConfirm', named(rows[0])), run: rows => remove(rows[0]) },
  ] : []
  const status = (x: JobTitle) => <Badge tone={x.status === 'Active' ? 'success' : 'neutral'}>{x.status === 'Active' ? t.status_Active : t.retired}</Badge>
  const nameField = <div className="form-field identity-field"><label htmlFor="title-name">{t.name}</label><input id="title-name" value={name} maxLength={200} required onChange={e => setName(e.target.value)}/></div>
  const panel = mode === 'new' && manage ? <DefinitionPanel title={t.titleCreate} eyebrow={t.tab_titles} language={language} onClose={close}>
      <form className="form-sheet identity-form" aria-label={t.titleCreate} onSubmit={e => { e.preventDefault(); void create() }}>
        <div className="form-grid"><div className="form-field identity-field"><label htmlFor="title-code">{t.code}</label>
          <input id="title-code" value={code} maxLength={40} onChange={e => setCode(e.target.value.toUpperCase())} aria-invalid={code !== '' && !codeOk} aria-describedby="title-code-hint"/>
          <small id="title-code-hint" className="identity-hint">{t.codeHint}</small></div>
        {nameField}</div>
        <RecordFormActions label={t.titleCreate} start={<Button type="button" variant="outline" onClick={close}>{shared.cancel}</Button>}
          submit={<Button type="submit" disabled={cmd.busy || !codeOk || !name.trim()}>{t.create}</Button>}/>
      </form></DefinitionPanel>
    : row && mode === 'edit' && manage ? <DefinitionPanel key={row.id + 'edit'} title={row.name} eyebrow={t.tab_titles} code={row.code} language={language} onClose={close}>
      <form className="form-sheet identity-form" aria-label={t.rename} onSubmit={e => { e.preventDefault(); if (name.trim()) void update(row, { name: name.trim() }) }}>
        <div className="form-grid">{nameField}</div>
        <RecordFormActions label={t.rename} start={<Button type="button" variant="outline" onClick={() => setMode('view')}>{shared.cancel}</Button>}
          submit={<Button type="submit" disabled={cmd.busy || !name.trim()}>{shared.save}</Button>}/>
      </form></DefinitionPanel>
    : row ? <DefinitionPanel key={row.id} title={row.name} eyebrow={t.tab_titles} code={row.code} language={language} onClose={close} testId="title-detail"
        actions={manage ? <>
          <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => startEdit(row)}>{pt('entity.command.edit')}</Button>
          {row.status === 'Active'
            ? <ConfirmAction variant="outline" language={language} disabled={cmd.busy} label={pt('entity.command.retire')} title={pt('entity.command.retire')} description={pt('entity.retireConfirm', named(row))} onConfirm={() => void update(row, { status: 'Retired' })}/>
            : <Button type="button" variant="outline" disabled={cmd.busy} onClick={() => void update(row, { status: 'Active' })}>{pt('entity.command.activate')}</Button>}
          <DeleteRecord confirm={pt('entity.deleteConfirm', named(row))} blocked={null} busy={cmd.busy} onDelete={() => void remove(row)} language={language}/>
        </> : undefined}>
        <DefinitionFacts items={[{ key: 'code', label: t.code, value: row.code }, { key: 'name', label: t.name, value: row.name }, { key: 'status', label: t.status, value: status(row) }]}/>
      </DefinitionPanel>
    : undefined
  return <div className="identity-section identity-section--grid" data-testid="identity-titles">
    <AboutNote><p>{t.titlesIntro}</p></AboutNote>
    <CommandNotice state={cmd} language={language} t={t} onReload={list.reload}/>
    <ReadState loading={list.loading && !list.value} error={list.error} language={language} onRetry={list.reload}/>
    {list.value && <DefinitionGrid id="identity-titles" label={t.tab_titles} language={language} rows={list.value.items} rowKey={x => x.id} rowTitle={x => x.name} titleHeader={t.name}
      columns={[{ key: 'code', header: t.code, cell: x => x.code },
        { key: 'status', header: t.status, value: x => x.status, cell: status, filter: { kind: 'select', options: [{ value: 'Active', label: t.status_Active }, { value: 'Retired', label: t.retired }] } }]}
      selected={selected} onSelect={show} commands={commands} empty={t.titlesEmpty} exportName="unvanlar" panel={panel}/>}
  </div>
}
