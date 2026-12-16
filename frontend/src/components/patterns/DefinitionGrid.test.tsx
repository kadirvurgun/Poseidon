import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage } from '../../i18n'
import { ConfirmAction, DefinitionGrid, DeleteRecord, DefinitionPanel, FormField, fieldProps, matchesSearch, useSuccessToast } from './DefinitionGrid'

// UAT2-DEFS-20261207: the definition grid pattern (PO 022 / 030 / 004). Synthetic rows only.
beforeEach(async () => { await changeAppLanguage('tr', false); localStorage.clear() })
afterEach(() => { vi.useRealTimers() })

type Row = { code: string; name: string; group: string; canRetire: boolean }
const rows: Row[] = [
  { code: 'FICTIONAL_A', name: 'Örnek liste A', group: 'safety', canRetire: true },
  { code: 'FICTIONAL_B', name: 'Örnek liste B', group: 'hr', canRetire: false },
]

function Host({ onRetire = vi.fn() }: { onRetire?: () => void }) {
  const [selected, setSelected] = useState<string | null>(null), [q, setQ] = useState(''), [cat, setCat] = useState('all')
  const shown = rows.filter(r => (cat === 'all' || r.group === cat) && matchesSearch(q, r.name, r.code)), row = rows.find(r => r.code === selected)
  return <DefinitionGrid id="t" label="Tanımlar" rows={shown} rowKey={r => r.code} rowTitle={r => r.name} rowMeta={r => r.code} titleHeader="Ad"
    columns={[{ key: 'g', header: 'Grup', cell: r => r.group }]} selected={selected} onSelect={setSelected}
    categories={[{ key: 'all', label: 'Tümü', count: rows.length }, { key: 'safety', label: 'Emniyet', count: 1 }]} category={cat} onCategory={setCat}
    search={q} onSearch={setQ} total={rows.length}
    panel={row && <DefinitionPanel title={row.name} code={row.code} stage="review" fourEyes onClose={() => setSelected(null)}
      actions={row.canRetire ? <ConfirmAction label="Emekliye ayır" variant="outline" onConfirm={onRetire}/> : undefined}><p>ayrıntı</p></DefinitionPanel>}/>
}

describe('DefinitionGrid', () => {
  it('filters by chip and search, opens the side panel on row click and closes it with Escape', async () => {
    const user = userEvent.setup()
    render(<Host/>)
    expect(screen.getAllByRole('row')).toHaveLength(3)
    await user.click(screen.getByRole('button', { name: /Emniyet/ }))
    expect(screen.getAllByRole('row')).toHaveLength(2)
    await user.click(screen.getByRole('button', { name: /Tümü/ }))
    await user.type(screen.getByRole('searchbox'), 'fictional_b')
    expect(screen.getAllByRole('row')).toHaveLength(2)
    await user.clear(screen.getByRole('searchbox'))
    await user.type(screen.getByRole('searchbox'), 'yok böyle')
    expect(within(screen.getByRole('table')).getByRole('status')).toHaveTextContent('Aramaya veya filtreye uyan kayıt yok.')
    await user.clear(screen.getByRole('searchbox'))
    // Clicking anywhere on the row opens the panel.
    await user.click(screen.getByText('safety'))
    const panel = screen.getByRole('complementary', { name: 'Örnek liste A' })
    expect(panel).toHaveTextContent('FICTIONAL_A')
    expect(within(panel).getByRole('note')).toHaveTextContent('Kendi önerinizi onaylayamazsınız')
    expect(screen.getByRole('button', { name: 'Örnek liste A' }).closest('tr')).toHaveAttribute('aria-current', 'true')
    fireEvent.keyDown(panel, { key: 'Escape' })
    expect(screen.queryByRole('complementary', { name: 'Örnek liste A' })).toBeNull()
    // The focus returns to the row the panel belonged to.
    expect(screen.getByRole('row', { name: 'Örnek liste A' })).toHaveFocus()
  })
  it('always offers View first in the row menu and opens the panel with it', async () => {
    const user = userEvent.setup(), remove = vi.fn(), select = vi.fn()
    render(<DefinitionGrid id="t" label="Tanımlar" rows={rows} rowKey={r => r.code} rowTitle={r => r.name} titleHeader="Ad" columns={[]} onSelect={select}
      commands={[{ key: 'd', kind: 'delete', run: remove, confirm: p => p[0].name + ' silinsin mi?' }, { key: 'e', kind: 'edit', run: vi.fn() }, { key: 'n', kind: 'new', run: vi.fn() }]}/>)
    expect(screen.getByRole('button', { name: 'Yeni' })).toBeVisible()
    const menu = within(screen.getByRole('row', { name: 'Örnek liste A' }))
    await user.click(menu.getByRole('button', { name: /işlem/i }))
    expect(menu.getAllByRole('listitem').map(i => i.textContent)).toEqual(['Görüntüle', 'Düzenle', 'Sil'])
    await user.click(menu.getByRole('button', { name: 'Sil' }))
    const question = screen.getByRole('alertdialog')
    expect(question).toHaveTextContent('Örnek liste A silinsin mi?')
    await user.click(within(question).getByRole('button', { name: 'Vazgeç' }))
    expect(remove).not.toHaveBeenCalled()
    expect(screen.getByRole('row', { name: 'Örnek liste A' })).toHaveFocus()
    await user.click(menu.getByRole('button', { name: /işlem/i })); await user.click(menu.getByRole('button', { name: 'Görüntüle' }))
    expect(select).toHaveBeenCalledWith('FICTIONAL_A')
  })
  it('names the record before a permanent delete and keeps a blocked delete visible with its reason', async () => {
    const user = userEvent.setup(), remove = vi.fn()
    const view = render(<DeleteRecord confirm="A · Örnek silinsin mi?" blocked={null} onDelete={remove}/>)
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    expect(screen.getByRole('alertdialog')).toHaveTextContent('A · Örnek silinsin mi?')
    expect(remove).not.toHaveBeenCalled()
    await user.click(within(screen.getByRole('alertdialog')).getAllByRole('button')[1])
    expect(remove).toHaveBeenCalledTimes(1)
    view.rerender(<DeleteRecord confirm="x" blocked="Kullanımda; pasife alın." onDelete={remove}/>)
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Sil' })).toHaveAttribute('title', 'Kullanımda; pasife alın.')
  })
  it('renders only the actions the server allows', async () => {
    const user = userEvent.setup()
    render(<Host/>)
    await user.click(screen.getByRole('button', { name: 'Örnek liste B' }))
    expect(screen.queryByRole('button', { name: 'Emekliye ayır' })).toBeNull()
  })
  it('asks for confirmation before an irreversible command and Cancel sends nothing', async () => {
    const user = userEvent.setup(), onRetire = vi.fn()
    render(<Host onRetire={onRetire}/>)
    await user.click(screen.getByRole('button', { name: 'Örnek liste A' }))
    await user.click(screen.getByRole('button', { name: 'Emekliye ayır' }))
    const dialog = screen.getByRole('alertdialog', { name: 'Bu işlem geri alınamaz' })
    await user.click(within(dialog).getByRole('button', { name: 'Vazgeç' }))
    expect(onRetire).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Emekliye ayır' }))
    await user.click(within(screen.getByRole('alertdialog')).getByRole('button', { name: 'Emekliye ayır' }))
    expect(onRetire).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('alertdialog')).toBeNull()
  })
})

describe('FormField and success toast', () => {
  it('puts the error next to its field and links it with aria-describedby', () => {
    render(<FormField id="f" label="Kod" required error="Geçersiz değer."><input {...fieldProps('f', 'Geçersiz değer.')}/></FormField>)
    const input = screen.getByLabelText(/Kod/)
    expect(input).toHaveAttribute('aria-invalid', 'true')
    expect(input).toHaveAttribute('aria-describedby', 'f-error')
    expect(document.getElementById('f-error')).toHaveTextContent('Geçersiz değer.')
  })
  it('shows a success message and hides it after 5 seconds', () => {
    vi.useFakeTimers()
    function T() { const toast = useSuccessToast(); return <><button type="button" onClick={() => toast.show('Taslak kaydedildi')}>go</button>{toast.node}</> }
    render(<T/>)
    fireEvent.click(screen.getByRole('button', { name: 'go' }))
    expect(screen.getByRole('status')).toHaveTextContent('Taslak kaydedildi')
    act(() => { vi.advanceTimersByTime(5001) })
    expect(screen.queryByRole('status')).toBeNull()
  })
  it('matches Turkish text without case or accent differences', () => {
    expect(matchesSearch('İZİN', 'izin türü')).toBe(true)
    expect(matchesSearch('gaz olcumu', 'Gaz ölçümü')).toBe(true)
    expect(matchesSearch('x', 'abc', null)).toBe(false)
  })
})
