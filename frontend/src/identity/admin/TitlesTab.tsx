import { useState } from 'react'
import { Button } from '../../components/ui/button'
import { Badge } from '../../components/ui/badge'
import type { Locale } from '../../i18n'
import { identityAdminApi, type JobTitle } from '../identity-admin-api'
import { identitySharedCopy } from '../identity-ui'
import { CommandNotice, ReadState, identityAdminCopy, useCommand, useRead } from './admin-shared'

// IDENTITY-LOCAL-01 "Ünvanlar": the tenant's job title catalog (shown on profiles). Titles are never deleted; a retired title
// stays on the accounts that carry it but cannot be newly chosen.
export function TitlesTab({ language }: { language: Locale }) {
  const t = identityAdminCopy[language], shared = identitySharedCopy[language]
  const list = useRead(signal => identityAdminApi.jobTitles(signal), [])
  const cmd = useCommand()
  const [code, setCode] = useState(''), [name, setName] = useState('')
  const [editing, setEditing] = useState<{ id: string; name: string } | null>(null)
  const codeOk = /^[A-Z][A-Z0-9_-]{1,39}$/.test(code)
  const create = async () => {
    if (!codeOk || !name.trim()) return
    if (await cmd.run(signal => identityAdminApi.createJobTitle({ code, name: name.trim() }, signal), 'created') !== undefined) { setCode(''); setName(''); list.reload() }
  }
  const update = async (row: JobTitle, patch: { name?: string; status?: 'Active' | 'Retired' }) => {
    if (await cmd.run(signal => identityAdminApi.updateJobTitle(row.id, { name: patch.name ?? row.name, status: patch.status ?? row.status, expectedVersion: row.version }, signal)) !== undefined) {
      setEditing(null); list.reload()
    }
  }
  return <div className="identity-section" data-testid="identity-titles">
    <p>{t.titlesIntro}</p>
    <CommandNotice state={cmd} language={language} t={t} onReload={list.reload}/>
    <ReadState loading={list.loading} error={list.error} language={language} onRetry={list.reload}/>
    {list.value && <>
      {list.value.items.length === 0 ? <p data-state="empty">{t.titlesEmpty}</p> : <table className="identity-table">
        <thead><tr><th scope="col">{t.code}</th><th scope="col">{t.name}</th><th scope="col">{t.status}</th><th scope="col"><span className="sr-only">{t.actions}</span></th></tr></thead>
        <tbody>{list.value.items.map(row => <tr key={row.id} data-title={row.id}>
          <td><code>{row.code}</code></td>
          <td>{editing?.id === row.id
            ? <form onSubmit={e => { e.preventDefault(); if (editing.name.trim()) void update(row, { name: editing.name.trim() }) }} className="identity-actions">
                <label className="sr-only" htmlFor={`title-name-${row.id}`}>{t.name}</label>
                <input id={`title-name-${row.id}`} value={editing.name} maxLength={200} onChange={e => setEditing({ id: row.id, name: e.target.value })}/>
                <Button type="submit" size="sm" disabled={cmd.busy}>{shared.save}</Button>
                <Button type="button" size="sm" variant="outline" onClick={() => setEditing(null)}>{shared.cancel}</Button></form>
            : row.name}</td>
          <td><Badge tone={row.status === 'Active' ? 'success' : 'neutral'}>{row.status === 'Active' ? t.status_Active : t.retired}</Badge></td>
          <td>{list.value!.canManage && editing?.id !== row.id && <span className="identity-actions">
            <Button type="button" size="sm" variant="outline" disabled={cmd.busy} onClick={() => setEditing({ id: row.id, name: row.name })}>{t.rename}</Button>
            <Button type="button" size="sm" variant="outline" disabled={cmd.busy} onClick={() => void update(row, { status: row.status === 'Active' ? 'Retired' : 'Active' })}>
              {row.status === 'Active' ? t.retire : t.reactivate}</Button></span>}</td>
        </tr>)}</tbody></table>}
      {list.value.canManage && <form className="identity-form" aria-label={t.titleCreate} onSubmit={e => { e.preventDefault(); void create() }}>
        <h3>{t.titleCreate}</h3>
        <div className="identity-field"><label htmlFor="title-code">{t.code}</label>
          <input id="title-code" value={code} maxLength={40} onChange={e => setCode(e.target.value.toUpperCase())} aria-invalid={code !== '' && !codeOk} aria-describedby="title-code-hint"/>
          <small id="title-code-hint" className="identity-hint">{t.codeHint}</small></div>
        <div className="identity-field"><label htmlFor="title-name">{t.name}</label><input id="title-name" value={name} maxLength={200} onChange={e => setName(e.target.value)}/></div>
        <div className="identity-actions"><Button type="submit" disabled={cmd.busy || !codeOk || !name.trim()}>{t.create}</Button></div>
      </form>}
    </>}
  </div>
}
