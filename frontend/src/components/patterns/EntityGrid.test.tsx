import { DateTimeText } from '../DateTimeText'
import { Badge } from '../ui/badge'
import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../../i18n'
import { hasPresentationText } from '../../i18n/presentation'
import { EntityGrid, applyGridQuery, defaultGridQuery, gridCsv, readGridQuery, writeGridQuery, useGridQueryState, type GridColumn, type GridCommand, type GridQuery } from './EntityGrid'

// UX-01 (docs/analysis/product-ux-gap-20261211.md §2.2): the standard list grid.
type Ship = { id: string; name: string; kind: 'Ship' | 'Tug'; gt: number | null }
const ships: Ship[] = [
  { id: 'a', name: 'Poseidon Ege', kind: 'Ship', gt: 12000 },
  { id: 'b', name: 'Römorkör Kartal', kind: 'Tug', gt: 450 },
  { id: 'c', name: 'Çanakkale Yıldızı', kind: 'Ship', gt: null },
  { id: 'd', name: 'Boğaz', kind: 'Tug', gt: 300 },
]
const columns: GridColumn<Ship>[] = [
  { key: 'name', header: 'Ad', value: s => s.name, sortable: true, filter: { kind: 'text' } },
  { key: 'kind', header: 'Tür', value: s => s.kind, sortable: true, filter: { kind: 'select', options: [{ value: 'Ship', label: 'Gemi' }, { value: 'Tug', label: 'Römorkör' }] } },
  { key: 'gt', header: 'GT', value: s => s.gt, sortable: true, align: 'end' },
]
const names = () => screen.getAllByRole('row').slice(1).map(r => r.getAttribute('aria-label')).filter(Boolean)

beforeEach(async () => { await changeAppLanguage('tr', false); localStorage.clear(); window.history.replaceState(null, '', '/app/vessels') })

describe('applyGridQuery', () => {
  it('searches without case or Turkish diacritics, filters by select value and sorts with empty values last', () => {
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, q: 'canakkale' }).map(s => s.id)).toEqual(['c'])
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, q: 'ROMORKOR' }).map(s => s.id)).toEqual(['b', 'd'])
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, filters: { kind: 'Tug' } }).map(s => s.id)).toEqual(['b', 'd'])
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, sort: 'gt', dir: 'asc' }).map(s => s.id)).toEqual(['d', 'b', 'a', 'c'])
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, sort: 'gt', dir: 'desc' }).map(s => s.id)).toEqual(['a', 'b', 'd', 'c'])
  })
})

describe('gridCsv', () => {
  it('writes a BOM, semicolon separated header and rows, quotes separators and neutralises formula cells', () => {
    const csv = gridCsv([{ id: 'x', name: '=HYPERLINK("http://x")', kind: 'Ship', gt: 1 }, { id: 'y', name: 'A; B', kind: 'Tug', gt: null }] as Ship[], columns)
    expect(csv.startsWith('\uFEFF')).toBe(true)
    const lines = csv.slice(1).split('\r\n')
    expect(lines[0]).toBe('Ad;Tür;GT')
    expect(lines[1]).toBe('"\'=HYPERLINK(""http://x"")";Gemi;1')
    expect(lines[2]).toBe('"A; B";Römorkör;')
  })
  it('keeps a negative number a number and guards everything else that could start a formula', () => {
    const one = (name: string) => gridCsv([{ id: 'x', name, kind: 'Ship', gt: null }] as Ship[], [columns[0]]).slice(1).split('\r\n').slice(1).join('\r\n')
    // A cell with a comma is in quotes, as every other one; the spreadsheet still reads a number.
    const quoted = (text: string) => text.includes(',') ? `"${text}"` : text
    for (const number of ['-5', '-5,2', '-5.2', '-0,0001', '5', '5,2']) expect(one(number)).toBe(quoted(number))
    for (const text of ['-', '-5+3', '-5-3', '-A1', '--5', '-5,2,1', '-5 mt', '-5%', '=5', '+5', '+905550000000', '@SUM(A1)', '\t-5']) expect(one(text)).toBe(quoted("'" + text))
    for (const text of ['\r=1', '-5\n=1', '-5\n']) expect(one(text)).toBe(`"'${text}"`)
  })
  it('exports a negative number of a numeric column as it is', () => {
    expect(gridCsv([{ id: 'x', name: 'A', kind: 'Ship', gt: -5.2 }] as Ship[], columns).split('\r\n')[1]).toMatch(/;-5[.,]2$/)
  })
})

describe('search, text filters and CSV use what the reader sees', () => {
  type Job = { vesselId: string; vessel: string; state: string; result: string; at: string | null; day: string; count: number; note: string }
  const north = 'b0000000-0000-4000-8000-00000000000a', south = 'a0000000-0000-4000-8000-00000000000b'
  const jobs: Job[] = [
    { vesselId: south, vessel: 'RM-2 · Zeytin', state: 'DRAFT', result: 'FAIL', at: '2026-12-10T09:30:00Z', day: '2026-12-10', count: 1200, note: '=1+1' },
    { vesselId: north, vessel: 'MV-1 · Anadolu', state: 'CRITICAL', result: 'PASS', at: null, day: '2026-11-05', count: 5, note: 'x' }]
  const Mark = ({ code }: { code: string }) => <b>{code}</b>
  const state: Record<string, string> = { DRAFT: 'Taslak', CRITICAL: '=Kritik' }, result: Record<string, string> = { FAIL: 'Kaldı', PASS: 'Geçti' }
  const cols: GridColumn<Job>[] = [
    { key: 'vessel', header: 'Gemi', value: r => r.vesselId, sortable: true, filter: { kind: 'select', options: jobs.map(j => ({ value: j.vesselId, label: j.vessel })) } },
    { key: 'state', header: 'Durum', value: r => r.state, cell: r => <Badge tone="neutral">{state[r.state]}</Badge> },
    { key: 'result', header: 'Sonuç', value: r => r.result, text: r => result[r.result], cell: r => <Mark code={r.result}/>, filter: { kind: 'text' } },
    { key: 'at', header: 'Zaman', value: r => r.at, cell: r => <DateTimeText value={r.at} language="tr" empty="—"/>, filter: { kind: 'text' } },
    { key: 'day', header: 'Gün', value: r => r.day },
    { key: 'count', header: 'Adet', value: r => r.count, cell: r => `${r.count} adet` },
    { key: 'note', header: 'Not', value: r => r.note },
  ]
  const find = (q: string, filters: Record<string, string> = {}) => applyGridQuery(jobs, cols, { ...defaultGridQuery, q, filters }, 'tr').map(j => j.vessel.slice(0, 4))
  it('finds a vessel by its name and code, never by its identifier', () => {
    expect(find('zeytin')).toEqual(['RM-2']); expect(find('mv-1')).toEqual(['MV-1'])
    for (const id of [south, south.slice(0, 8), '4000-8000']) expect(find(id), id).toEqual([])
    const bare: GridColumn<Job>[] = [{ key: 'id', header: 'Kimlik', value: r => r.vesselId }]
    expect(applyGridQuery(jobs, bare, { ...defaultGridQuery, q: 'a0000000' })).toEqual([])
    // The choice still compares the identifier itself.
    expect(find('', { vessel: north })).toEqual(['MV-1'])
  })
  it('sorts the vessel by code and name, every other column by its value', () => {
    const order = (sort: string) => applyGridQuery(jobs, cols, { ...defaultGridQuery, sort }, 'tr').map(j => j.vessel.slice(0, 4))
    expect(order('vessel')).toEqual(['MV-1', 'RM-2']); expect(order('count')).toEqual(['MV-1', 'RM-2']); expect(order('day')).toEqual(['MV-1', 'RM-2'])
  })
  it('finds a state by its word and by its code, in the search and in a text filter', () => {
    for (const q of ['taslak', 'DRAFT', 'kaldı']) expect(find(q), q).toEqual(['RM-2'])
    for (const wanted of ['Geçti', 'PASS']) expect(find('', { result: wanted }), wanted).toEqual(['MV-1'])
  })
  it('finds a date in the shown form and in ISO', () => {
    for (const q of ['10.12.2026', '2026-12-10']) { expect(find(q), q).toEqual(['RM-2']); expect(find('', { at: q }), q).toEqual(['RM-2']) }
    expect(find('05.11.2026')).toEqual(['MV-1'])
    // QA-037: every language other than Turkish shows a day as "10 Dec 2026"; the search finds that shown form.
    expect(applyGridQuery(jobs, cols, { ...defaultGridQuery, q: '10 Dec 2026' }, 'en-GB')).toHaveLength(1)
  })
  it('writes the words into the CSV, keeps dates ISO and numbers plain, and guards a label as well', () => {
    const [head, first, second] = gridCsv(jobs, cols, 'tr').slice(1).split('\r\n')
    expect(head).toBe('Gemi;Durum;Sonuç;Zaman;Gün;Adet;Not')
    expect(first).toBe("RM-2 · Zeytin;Taslak;Kaldı;2026-12-10T09:30:00Z;2026-12-10;1200;'=1+1")
    expect(second).toBe("MV-1 · Anadolu;'=Kritik;Geçti;;2026-11-05;5;x")
  })
})

describe('grid query in the address', () => {
  it('round-trips search, sort, page, page size and column filters and keeps foreign parameters', () => {
    const query: GridQuery = { q: 'ege', sort: 'name', dir: 'desc', page: 3, pageSize: 50, filters: { kind: 'Ship' } }
    const search = writeGridQuery('?vessel=v1', query)
    expect(new URLSearchParams(search).get('vessel')).toBe('v1')
    expect(readGridQuery(search)).toEqual(query)
    expect(writeGridQuery('?q=old&page=2', defaultGridQuery)).toBe('')
  })
  it('rejects invalid page and page size values', () => {
    const q = readGridQuery('?page=-4&pageSize=999&dir=sideways')
    expect(q.page).toBe(1); expect(q.pageSize).toBe(25); expect(q.dir).toBe('asc')
  })
  it('useGridQueryState restores the query from the address and writes changes without a new history entry', async () => {
    window.history.replaceState(null, '', '/app/vessels?q=kartal')
    const length = window.history.length
    function Host() {
      const [query, setQuery] = useGridQueryState()
      return <EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} query={query} onQueryChange={setQuery}/>
    }
    render(<Host/>)
    expect(names()).toEqual(['Römorkör Kartal'])
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tür' }))
    expect(new URLSearchParams(window.location.search).get('sort')).toBe('kind')
    expect(window.history.length).toBe(length)
  })
})

describe('EntityGrid', () => {
  it('sorts from the header: ascending, descending, then unsorted, announced with aria-sort', async () => {
    const user = userEvent.setup()
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    const header = screen.getByRole('columnheader', { name: /Ad/ })
    expect(header).toHaveAttribute('aria-sort', 'none')
    await user.click(within(header).getByRole('button'))
    expect(header).toHaveAttribute('aria-sort', 'ascending')
    expect(names()).toEqual(['Boğaz', 'Çanakkale Yıldızı', 'Poseidon Ege', 'Römorkör Kartal'])
    await user.click(within(header).getByRole('button'))
    expect(header).toHaveAttribute('aria-sort', 'descending')
    expect(names()[0]).toBe('Römorkör Kartal')
    await user.click(within(header).getByRole('button'))
    expect(header).toHaveAttribute('aria-sort', 'none')
    expect(names()).toEqual(ships.map(s => s.name))
  })

  it('searches, filters by column, shows the filter as a removable chip and an empty-result message', async () => {
    const user = userEvent.setup()
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    await user.click(screen.getByRole('button', { name: 'Filtre' }))
    await user.selectOptions(screen.getByRole('combobox', { name: 'Tür filtresi' }), 'Tug')
    expect(names()).toEqual(['Römorkör Kartal', 'Boğaz'])
    expect(screen.getByText('Tür: Römorkör')).toBeInTheDocument()
    await user.type(screen.getByRole('searchbox', { name: 'Ara' }), 'zzz')
    expect(screen.getByText('Aramaya veya filtreye uyan kayıt yok.')).toBeInTheDocument()
    await user.clear(screen.getByRole('searchbox', { name: 'Ara' }))
    await user.click(screen.getByRole('button', { name: 'Tür: Römorkör filtresini kaldır' }))
    expect(names()).toHaveLength(4)
  })

  it('pages the client list and reports the range', async () => {
    const user = userEvent.setup()
    const many = Array.from({ length: 30 }, (_, i) => ({ id: String(i), name: 'Gemi ' + String(i).padStart(2, '0'), kind: 'Ship' as const, gt: i }))
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={many} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(screen.getByText('1–25 / 30 kayıt')).toBeInTheDocument()
    expect(names()).toHaveLength(25)
    await user.click(screen.getByRole('button', { name: 'Sonraki' }))
    expect(screen.getByText('26–30 / 30 kayıt')).toBeInTheDocument()
    expect(screen.getByText('Sayfa 2 / 2')).toBeInTheDocument()
    expect(screen.getByRole('button', { name: 'Sonraki' })).toBeDisabled()
    await user.selectOptions(screen.getByRole('combobox', { name: 'Sayfa başına' }), '50')
    expect(names()).toHaveLength(30)
  })

  it('shows record commands for the selection, explains why a command is disabled and confirms delete before running it', async () => {
    const user = userEvent.setup()
    const created = vi.fn(), edited = vi.fn(), deleted = vi.fn()
    const commands: GridCommand<Ship>[] = [
      { key: 'new', kind: 'new', run: created },
      { key: 'edit', kind: 'edit', run: rows => edited(rows.map(r => r.id)) },
      { key: 'delete', kind: 'delete', disabledReason: rows => rows.some(r => r.kind === 'Ship') ? 'Kullanılan gemi silinemez; pasife alın.' : null,
        confirm: rows => `${rows.length} kayıt silinsin mi?`, run: rows => deleted(rows.map(r => r.id)) },
    ]
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} commands={commands}/>)
    const toolbar = screen.getByRole('toolbar', { name: 'Kayıt işlemleri' })
    // DESIGN-01: with nothing selected the toolbar holds only the commands that need no selection (New).
    expect(within(toolbar).queryByRole('button', { name: 'Düzenle' })).not.toBeInTheDocument()
    await user.click(within(toolbar).getByRole('button', { name: 'Yeni' }))
    expect(created).toHaveBeenCalledWith([])

    await user.click(screen.getByRole('checkbox', { name: 'Poseidon Ege kaydını seç' }))
    const group = () => screen.getByRole('group', { name: /kayıt seçildi$/ }), edit = () => within(group()).getByRole('button', { name: 'Düzenle' }), del = () => within(group()).getByRole('button', { name: 'Sil' })
    expect(group()).toHaveAccessibleName('1 kayıt seçildi')
    expect(edit()).toBeEnabled()
    expect(del()).toBeDisabled(); expect(del()).toHaveAttribute('title', 'Kullanılan gemi silinemez; pasife alın.')
    await user.click(edit())
    expect(edited).toHaveBeenCalledWith(['a'])

    await user.click(screen.getByRole('checkbox', { name: 'Poseidon Ege kaydını seç' }))
    await user.click(screen.getByRole('checkbox', { name: 'Römorkör Kartal kaydını seç' }))
    await user.click(screen.getByRole('checkbox', { name: 'Boğaz kaydını seç' }))
    expect(edit()).toBeDisabled(); expect(edit()).toHaveAttribute('title', 'Yalnız bir kayıt seçin')
    await user.click(del())
    const confirm = screen.getByRole('alertdialog', { name: 'Sil' })
    expect(confirm).toHaveTextContent('2 kayıt silinsin mi?')
    expect(deleted).not.toHaveBeenCalled()
    await user.click(within(confirm).getByRole('button', { name: 'Onayla' }))
    expect(deleted).toHaveBeenCalledWith(['b', 'd'])
    expect(screen.queryByRole('alertdialog')).not.toBeInTheDocument()
  })

  it('offers the record commands of one row in its row menu, with the same disabled reasons and confirmation', async () => {
    const user = userEvent.setup()
    const edited = vi.fn(), deleted = vi.fn()
    const commands: GridCommand<Ship>[] = [
      { key: 'edit', kind: 'edit', run: rows => edited(rows.map(r => r.id)) },
      { key: 'delete', kind: 'delete', disabledReason: rows => rows.some(r => r.kind === 'Ship') ? 'Kullanılan gemi silinemez; pasife alın.' : null,
        confirm: rows => `${rows.length} kayıt silinsin mi?`, run: rows => deleted(rows.map(r => r.id)) },
    ]
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} commands={commands}/>)
    await user.click(screen.getByRole('button', { name: 'Poseidon Ege işlemleri' }))
    expect(screen.getByRole('button', { name: 'Sil' })).toBeDisabled()
    await user.click(screen.getByRole('button', { name: 'Düzenle' }))
    expect(edited).toHaveBeenCalledWith(['a'])
    await user.click(screen.getByRole('button', { name: 'Boğaz işlemleri' }))
    await user.keyboard('{Escape}')
    expect(screen.getByRole('button', { name: 'Boğaz işlemleri' })).toHaveAttribute('aria-expanded', 'false')
    expect(screen.getByRole('button', { name: 'Boğaz işlemleri' })).toHaveFocus()
    await user.click(screen.getByRole('button', { name: 'Boğaz işlemleri' }))
    await user.click(screen.getByRole('button', { name: 'Sil' }))
    expect(screen.getByRole('alertdialog', { name: 'Sil' })).toHaveTextContent('1 kayıt silinsin mi?')
    await user.click(screen.getByRole('button', { name: 'Onayla' }))
    expect(deleted).toHaveBeenCalledWith(['d'])
  })

  it('hides a column from the view options and shows an empty value as a dash', async () => {
    const user = userEvent.setup()
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    await user.click(screen.getByRole('button', { name: 'Görünüm seçenekleri' }))
    await user.click(screen.getByRole('checkbox', { name: 'Tür' }))
    expect(screen.queryByRole('columnheader', { name: /Tür/ })).not.toBeInTheDocument()
    // DESIGN-02: the view options hold the columns only; there is no row-density switch.
    expect(screen.queryByRole('radio', { name: 'Sıkı' })).not.toBeInTheDocument()
  })

  it('selects all rows of the page from the header checkbox', async () => {
    const user = userEvent.setup()
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    await user.click(screen.getByRole('checkbox', { name: 'Sayfadaki tüm kayıtları seç' }))
    expect(screen.getByText('4 kayıt seçildi')).toBeInTheDocument()
    await user.click(screen.getByRole('checkbox', { name: 'Sayfadaki tüm kayıtları seç' }))
    expect(screen.queryByText('4 kayıt seçildi')).not.toBeInTheDocument()
  })

  it('opens a row with double-click or Enter, selects with Space and moves with the arrow keys', async () => {
    const opened = vi.fn()
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} onOpen={s => opened(s.id)}/>)
    const row = screen.getByRole('row', { name: 'Römorkör Kartal' })
    fireEvent.doubleClick(within(row).getByText('450'))
    expect(opened).toHaveBeenLastCalledWith('b')
    row.focus()
    fireEvent.keyDown(row, { key: 'Enter' })
    expect(opened).toHaveBeenCalledTimes(2)
    fireEvent.keyDown(row, { key: ' ' })
    expect(within(row).getByRole('checkbox')).toBeChecked()
    fireEvent.keyDown(row, { key: 'ArrowDown' })
    expect(document.activeElement).toBe(screen.getByRole('row', { name: 'Çanakkale Yıldızı' }))
    expect(screen.getByText('Kaydı açmak için satıra çift tıklayın veya Enter tuşuna basın.')).toBeInTheDocument()
  })

  it('in server mode shows the server total and asks the screen for the next page instead of slicing', async () => {
    const user = userEvent.setup()
    const asked: GridQuery[] = []
    function Host() {
      const [query, setQuery] = useState<GridQuery>(defaultGridQuery)
      return <EntityGrid id="v" label="Gemiler" mode="server" total={60} columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}
        query={query} onQueryChange={q => { asked.push(q); setQuery(q) }}/>
    }
    render(<Host/>)
    expect(screen.getByText('1–25 / 60 kayıt')).toBeInTheDocument()
    expect(names()).toHaveLength(4)
    await user.click(screen.getByRole('button', { name: 'Son' }))
    expect(asked.at(-1)?.page).toBe(3)
    await user.type(screen.getByRole('searchbox', { name: 'Ara' }), 'e')
    expect(asked.at(-1)).toMatchObject({ q: 'e', page: 1 })
    expect(names()).toHaveLength(4)
  })

  it('keeps the last rows under a load error and offers a retry; shows the empty text when there are no records', async () => {
    const retry = vi.fn()
    const { rerender } = render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} error="Liste yüklenemedi." onRetry={retry}/>)
    expect(screen.getByRole('alert')).toHaveTextContent('Liste yüklenemedi.')
    expect(names()).toHaveLength(4)
    await userEvent.setup().click(screen.getByRole('button', { name: 'Tekrar dene' }))
    expect(retry).toHaveBeenCalled()
    rerender(<EntityGrid id="v" label="Gemiler" columns={columns} rows={[]} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(screen.getByText('Henüz kayıt yok.')).toBeInTheDocument()
  })

  it('exports the filtered rows as CSV when an export name is given', async () => {
    const user = userEvent.setup()
    const create = vi.fn(() => 'blob:x'); const revoke = vi.fn()
    Object.assign(URL, { createObjectURL: create, revokeObjectURL: revoke })
    const click = vi.spyOn(HTMLAnchorElement.prototype, 'click').mockImplementation(() => {})
    render(<EntityGrid id="v" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} exportName="gemiler"/>)
    await user.type(screen.getByRole('searchbox', { name: 'Ara' }), 'boğaz')
    await act(async () => { await user.click(screen.getByRole('button', { name: 'Dışa aktar' })) })
    expect(click).toHaveBeenCalled()
    const blob = (create.mock.calls[0] as unknown as [Blob])[0]
    expect([...new Uint8Array(await blob.arrayBuffer()).slice(0, 3)]).toEqual([0xEF, 0xBB, 0xBF])
    expect((await blob.text()).replace(/^\uFEFF/, '').split('\r\n')).toEqual(['Ad;Tür;GT', 'Boğaz;Römorkör;300'])
    click.mockRestore()
  })

  it('has every grid word in all 17 locales', () => {
    const keys = ['commands', 'command.new', 'command.view', 'command.edit', 'command.delete', 'command.retire', 'command.export', 'selectOne', 'onlyOne', 'confirm',
      'cancel', 'retry', 'search', 'searchPlaceholder', 'columnFilters', 'clearFilters', 'loading', 'range', 'pageSize', 'paging', 'first', 'previous', 'next', 'last',
      'pageOf', 'selectAll', 'select', 'filterColumn', 'all', 'noMatch', 'empty', 'selectRow', 'rowHint', 'columns', 'rowActions', 'rowActionsHeader', 'moreFields']
    for (const locale of locales) for (const key of keys) expect(hasPresentationText('pattern.entity.' + key, locale), `${locale} ${key}`).toBe(true)
  })
})

describe('commands of a row', () => {
  it('keeps one order whatever the screen passes and leaves out a command that the row hides', async () => {
    const user = userEvent.setup(), command = (kind: GridCommand<Ship>['kind'], hidden?: (s: Ship) => boolean): GridCommand<Ship> => ({ key: kind, kind, run: vi.fn(), hidden })
    render(<EntityGrid id="o" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}
      commands={[command('delete'), command('activate', s => s.kind === 'Ship'), command('retire', s => s.kind === 'Tug'), command('edit'), command('view')]}/>)
    for (const [name, expected] of [['Poseidon Ege', ['view', 'edit', 'retire', 'delete']], ['Boğaz', ['view', 'edit', 'activate', 'delete']]] as const) {
      const row = within(screen.getByRole('row', { name }))
      await user.click(row.getByRole('button', { name: /işlem/i }))
      expect(row.getAllByRole('listitem').map(i => i.querySelector('button')!.dataset.command)).toEqual(expected)
      await user.keyboard('{Escape}')
    }
  })
})

// LIST-GRID-20261216: a list narrower than its columns (tablet, side panel) keeps the marked columns in the row.
describe('columns that do not fit', () => {
  const layout = (room: number) => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(room)
    vi.spyOn(HTMLElement.prototype, 'scrollWidth', 'get').mockImplementation(function (this: HTMLElement) { return this.querySelectorAll('.entity-grid__head > th').length * 100 })
  }
  const withState = [...columns.slice(0, 2), { ...columns[2], filter: { kind: 'text' as const } }, { key: 'state', header: 'Durum', value: () => 'Taslak', keep: true }]
  const heads = () => screen.getAllByRole('columnheader').map(h => h.textContent)
  afterEach(() => { vi.restoreAllMocks() })
  it('moves the last columns that are not marked into the detail of the row', async () => {
    const user = userEvent.setup(); layout(400)
    render(<EntityGrid id="k" label="Gemiler" columns={withState} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(heads()).toEqual(['', 'Ayrıntı', 'Ad', 'Durum'])
    const row = screen.getByRole('row', { name: 'Boğaz' }), more = within(row).getByRole('button', { name: 'Boğaz için diğer alanlar' })
    expect(more).toHaveAttribute('aria-expanded', 'false'); await user.click(more)
    expect(more).toHaveAttribute('aria-expanded', 'true')
    expect([...row.nextElementSibling!.querySelectorAll('dt, dd')].map(x => x.textContent)).toEqual(['Tür', 'Tug', 'GT', '300'])
    // The arrow keys go from record to record, not into the detail; a moved column can still be filtered.
    row.focus(); await user.keyboard('{ArrowDown}'); expect(document.activeElement).toHaveAttribute('data-row-key')
    await user.click(screen.getByRole('button', { name: 'Filtre' })); expect(screen.getByRole('searchbox', { name: /^GT/ })).toBeInTheDocument()
  })
  it('wraps the marked columns when they alone are still too wide', () => {
    layout(200); const { container } = render(<EntityGrid id="k" label="Gemiler" columns={withState} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(heads()).toEqual(['', 'Ayrıntı', 'Ad', 'Durum'])
    expect(container.querySelector('.entity-grid')).toHaveAttribute('data-tight')
  })
  it('leaves everything in place when there is room or when no column is marked', () => {
    layout(900); const { unmount } = render(<EntityGrid id="k" label="Gemiler" columns={withState} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(heads()).toEqual(['', 'Ad', 'Tür', 'GT', 'Durum']); unmount(); vi.restoreAllMocks(); layout(200)
    render(<EntityGrid id="k" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(heads()).toEqual(['', 'Ad', 'Tür', 'GT'])
  })
})

// DEF-GRID-20261215 (PO: the design must be responsive): at phone width a row is one labelled block and still a table row.
describe('phone layout', () => {
  beforeEach(() => { vi.stubGlobal('matchMedia', (media: string) => ({ media, matches: media.includes('640px'), addEventListener: vi.fn(), removeEventListener: vi.fn() })) })
  afterEach(() => { vi.unstubAllGlobals() })
  it('labels every value, keeps the table roles, sorts with a list and opens a row with one tap', async () => {
    const user = userEvent.setup(), open = vi.fn()
    const { container } = render(<EntityGrid id="p" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} onOpen={open}/>)
    expect(container.querySelector('[data-slot="entity-grid"]')).toHaveAttribute('data-stacked', 'true')
    expect(screen.getAllByRole('columnheader', { name: 'GT' })).toHaveLength(1)
    const row = screen.getByRole('row', { name: 'Boğaz' })
    expect(within(row).getAllByRole('cell').slice(1).map(c => c.getAttribute('data-label'))).toEqual(['Ad', 'Tür', 'GT'])
    // No invisible sort buttons in the hidden header: the toolbar has the sort list instead.
    expect(screen.queryByRole('button', { name: 'GT' })).toBeNull()
    await user.selectOptions(screen.getByRole('combobox', { name: 'Sırala' }), 'asc:gt')
    expect(names()).toEqual(['Boğaz', 'Römorkör Kartal', 'Poseidon Ege', 'Çanakkale Yıldızı'])
    await user.click(within(row).getByText('300'))
    expect(open).toHaveBeenCalledTimes(1)
    await user.click(within(row).getByRole('checkbox'))
    expect(open).toHaveBeenCalledTimes(1)
  })
})

// LIST-GRID-20261216: the commands of the selection never take part in the layout, so the second click of a double click meets the same row.
describe('the place of the selection', () => {
  const commands: GridCommand<Ship>[] = [{ key: 'new', kind: 'new', run: vi.fn() }, { key: 'view', kind: 'view', run: vi.fn() }]
  const show = (onOpen = vi.fn()) => { render(<EntityGrid id="p" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} commands={commands} onOpen={onOpen}/>); return onOpen }
  const room = (free: number) => {
    vi.spyOn(HTMLElement.prototype, 'clientWidth', 'get').mockReturnValue(free)
    vi.spyOn(HTMLElement.prototype, 'offsetWidth', 'get').mockReturnValue(300)
  }
  afterEach(() => { vi.restoreAllMocks() })
  it('lies over the toolbar when the free space is too narrow and takes the covered controls out of reach until it ends', async () => {
    const user = userEvent.setup(); room(100); show()
    const search = screen.getByRole('searchbox', { name: 'Ara' }).closest('.data-table__toolbar > *')!
    await user.click(screen.getByRole('checkbox', { name: /Boğaz/ }))
    const bar = document.querySelector('.data-table__toolbar-spacer > .data-table__selection')!
    expect(bar).toHaveAttribute('data-cover'); expect(search).toHaveAttribute('inert')
    await user.click(within(bar as HTMLElement).getByRole('button', { name: 'Seçimi temizle' }))
    expect(document.querySelector('.data-table__selection')).toBeNull(); expect(search).not.toHaveAttribute('inert')
  })
  it('stands in the free space of the line when there is room', async () => {
    const user = userEvent.setup(); room(800); show()
    await user.click(screen.getByRole('checkbox', { name: /Boğaz/ }))
    expect(document.querySelector('.data-table__selection')).not.toHaveAttribute('data-cover'); expect(document.querySelector('[inert]')).toBeNull()
  })
  it('opens the row on a double click', async () => {
    const onOpen = show(); await userEvent.setup().dblClick(screen.getByRole('cell', { name: 'Boğaz' }))
    expect(onOpen).toHaveBeenCalledWith(expect.objectContaining({ name: 'Boğaz' }))
  })
})

describe('the toolbar of a phone', () => {
  afterEach(() => { vi.unstubAllGlobals() })
  it('puts the commands of the selection, and what they ask, after the pager instead of over the toolbar', async () => {
    vi.stubGlobal('matchMedia', () => ({ matches: true, addEventListener: () => {}, removeEventListener: () => {} }))
    const user = userEvent.setup(), run = vi.fn()
    render(<EntityGrid id="b" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} commands={[{ key: 'delete', kind: 'delete', confirm: () => 'Silinsin mi?', run }]}/>)
    expect(document.querySelector('.entity-grid__bottom')).toBeEmptyDOMElement()
    await user.click(screen.getByRole('checkbox', { name: /Boğaz/ }))
    const bar = document.querySelector<HTMLElement>('.entity-grid__bottom-bar')!, pager = document.querySelector('.entity-grid__pager')!
    expect(pager.compareDocumentPosition(bar) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy()
    expect(document.querySelector('.data-table__selection')).toBeNull(); expect(document.querySelector('[inert]')).toBeNull()
    await user.click(within(bar).getByRole('button', { name: 'Sil' }))
    expect(within(document.querySelector<HTMLElement>('.entity-grid__bottom-bar')!).getByRole('alertdialog')).toHaveTextContent('Silinsin mi?'); expect(run).not.toHaveBeenCalled()
    await user.click(screen.getByRole('button', { name: 'Vazgeç' }))
    await user.click(screen.getByRole('button', { name: 'Seçimi temizle' }))
    expect(document.querySelector('.entity-grid__bottom')).toBeEmptyDOMElement()
  })
  it('keeps search, Filter, New and the vessel in sight and counts every filter that is set behind the Filter button', async () => {
    vi.stubGlobal('matchMedia', () => ({ matches: true, addEventListener: () => {}, removeEventListener: () => {} }))
    const user = userEvent.setup()
    render(<EntityGrid id="m" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name} exportName="g" commands={[{ key: 'new', kind: 'new', run: vi.fn() }]}
      scope={<select aria-label="Gemi"><option>Tümü</option></select>} toolbar={<select aria-label="Filo"><option value="">Tümü</option><option value="n">Kuzey</option></select>}/>)
    const filter = screen.getByRole('button', { name: /^Filtre/ })
    expect(filter).toHaveAttribute('aria-expanded', 'false')
    for (const name of ['Ara', 'Gemi']) expect(screen.getByLabelText(name)).toBeVisible()
    expect(within(screen.getByRole('toolbar', { name: 'Kayıt işlemleri' })).getByRole('button', { name: 'Yeni' })).toBeVisible()
    expect(screen.queryByRole('button', { name: 'Dışa aktar' })).toBeNull(); expect(screen.queryByRole('combobox', { name: 'Filo' })).toBeNull()
    await user.click(filter)
    expect(document.getElementById(filter.getAttribute('aria-controls')!)).toBeVisible(); expect(screen.getByRole('button', { name: 'Dışa aktar' })).toBeVisible()
    await user.selectOptions(screen.getByRole('combobox', { name: 'Filo' }), 'n')
    expect(filter).toHaveAccessibleName('Filtre 1')
    await user.click(filter); expect(filter).toHaveAccessibleName('Filtre 1'); expect(screen.queryByRole('combobox', { name: 'Filo' })).toBeNull()
  })
})


// UAT 29.12.2026 (docs: POSEIDON_UAT_denetim_raporu §3): QA-012, QA-027, QA-038, QA-040.
describe('UAT 29.12.2026 list behaviour', () => {
  it('QA-012: restores search, page size and page when the list is opened again at its bare address', () => {
    function List() { const [query] = useGridQueryState(); return <output>{query.q}|{query.page}|{query.pageSize}</output> }
    function Writer() { const [query, setQuery] = useGridQueryState(); return <button type="button" onClick={() => setQuery({ ...query, q: 'DEMO', page: 2, pageSize: 10 })}>write</button> }
    const first = render(<Writer/>)
    fireEvent.click(screen.getByRole('button', { name: 'write' }))
    first.unmount()
    // "Listeye dön" goes to the record and back to the list address without its query.
    window.history.replaceState(null, '', '/app/vessels/1'); window.history.replaceState(null, '', '/app/vessels')
    render(<List/>)
    expect(document.querySelector('output')).toHaveTextContent('DEMO|2|10')
    expect(window.location.search).toContain('q=DEMO')
  })
  it('QA-012: the address wins over the kept query, and a grid without an address query keeps its own by id', async () => {
    const user = userEvent.setup()
    const first = render(<EntityGrid id="kept" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    await user.type(screen.getByRole('searchbox', { name: 'Ara' }), 'Boğaz')
    first.unmount()
    render(<EntityGrid id="kept" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(screen.getByRole('searchbox', { name: 'Ara' })).toHaveValue('Boğaz')
    expect(names()).toEqual(['Boğaz'])
  })
  type Wide = { id: string; a: string; b: string; c: string; d: string; e: string; f: string; g: string; state: string }
  const wide: Wide[] = [{ id: '1', a: 'A1', b: 'B1', c: 'C1', d: 'D1', e: 'E1', f: 'F1', g: 'G1', state: 'Açık' }]
  const wideColumns: GridColumn<Wide>[] = [
    { key: 'a', header: 'A', value: r => r.a }, { key: 'state', header: 'Durum', value: r => r.state }, { key: 'b', header: 'B', value: r => r.b }, { key: 'c', header: 'C', value: r => r.c },
    { key: 'd', header: 'D', value: r => r.d }, { key: 'e', header: 'E', value: r => r.e }, { key: 'f', header: 'F', value: r => r.f, defaultHidden: false }, { key: 'g', header: 'G', value: r => r.g }]
  it('QA-027: a wide grid shows six columns, the status last beside the row commands, and the rest in the column chooser', async () => {
    render(<EntityGrid id="wide" label="Geniş" columns={wideColumns} rows={wide} rowKey={r => r.id} rowLabel={r => r.a}
      commands={[{ key: 'view', kind: 'view', run: () => undefined }]}/>)
    const headers = screen.getAllByRole('columnheader').filter(h => !h.matches('.entity-grid__check, .entity-grid__row-actions')).map(h => h.textContent)
    // E and G wait in the chooser (G from the end first; F is marked to stay); the status moves last.
    expect(headers).toEqual(['A', 'B', 'C', 'D', 'F', 'Durum'])
    expect(screen.getByRole('columnheader', { name: 'Durum' })).toHaveClass('entity-grid__status')
    // The search still covers a column out of sight.
    await userEvent.setup().type(screen.getByRole('searchbox', { name: 'Ara' }), 'G1')
    expect(names()).toEqual(['A1'])
  })
  it('QA-040: offers no separate sort choice beside the sortable column headers and puts the column filters in one row', async () => {
    render(<EntityGrid id="sorting" label="Gemiler" columns={columns} rows={ships} rowKey={s => s.id} rowLabel={s => s.name}/>)
    expect(document.querySelector('.entity-grid__sort-select')).toBeNull()
    await userEvent.setup().click(screen.getByRole('button', { name: /Filtre/ }))
    const row = document.querySelector('.entity-grid__filter-row') as HTMLElement
    expect(row).not.toBeNull()
    expect(within(row).getByRole('combobox', { name: /Tür/ })).toBeInTheDocument()
    expect(document.querySelector('thead .entity-grid__filters')).toBeNull()
  })
  it('QA-038: an empty list says "no records yet", keeps a note that says more and offers New once, in the toolbar, where creating is allowed', async () => {
    const run = vi.fn()
    const { unmount } = render(<EntityGrid id="empty" label="Gemiler" columns={columns} rows={[]} rowKey={s => s.id} rowLabel={s => s.name} emptyText="Kayıt yok."
      commands={[{ key: 'new', kind: 'new', run }]}/>)
    const cell = document.querySelector('.entity-grid__empty') as HTMLElement
    expect(within(cell).getByRole('status')).toHaveTextContent('Henüz kayıt yok.')
    expect(cell).not.toHaveTextContent('Kayıt yok.Kayıt yok.')
    expect(cell.querySelector('.entity-grid__empty-note')).toBeNull()
    expect(within(cell).queryByRole('button')).toBeNull()
    await userEvent.setup().click(screen.getByRole('button', { name: /Yeni/ }))
    expect(run).toHaveBeenCalled()
    unmount()
    render(<EntityGrid id="empty-note" label="Gemiler" columns={columns} rows={[]} rowKey={s => s.id} rowLabel={s => s.name} emptyText="Durum bilinmiyor; sıfır değildir."/>)
    expect(document.querySelector('.entity-grid__empty-note')).toHaveTextContent('Durum bilinmiyor; sıfır değildir.')
    expect(screen.queryByRole('button', { name: /Yeni/ })).toBeNull()
  })
  it('UAT-QA-031: an empty text shows its first sentence and keeps what follows in a closed About note of the empty cell', () => {
    render(<EntityGrid id="empty-about" label="Sertifikalar" columns={columns} rows={[]} rowKey={s => s.id} rowLabel={s => s.name}
      emptyText="Bu sayfada yetkili sertifika satırı yok. Tam veya uyumlu envanter varsayılmaz."/>)
    const cell = document.querySelector('.entity-grid__empty') as HTMLElement
    expect(cell.querySelector('.entity-grid__empty-note')).toHaveTextContent(/^Bu sayfada yetkili sertifika satırı yok\.$/)
    const about = cell.querySelector('details[data-slot="about-note"]') as HTMLDetailsElement
    expect(about).not.toBeNull(); expect(about.open).toBe(false)
    expect(about).toHaveTextContent('Tam veya uyumlu envanter varsayılmaz.')
  })
})
