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
    expect(applyGridQuery(ships, columns, { ...defaultGridQuery, q: 'ROMORKOR' }).map(s => s.id)).toEqual(['b'])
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
    expect(lines[1]).toBe('"\'=HYPERLINK(""http://x"")";Ship;1')
    expect(lines[2]).toBe('"A; B";Tug;')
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
    const edit = () => within(toolbar).getByRole('button', { name: 'Düzenle' }), del = () => within(toolbar).getByRole('button', { name: 'Sil' })
    expect(within(toolbar).getByRole('group', { name: '1 kayıt seçildi' })).toBeInTheDocument()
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
    expect((await blob.text()).replace(/^\uFEFF/, '').split('\r\n')).toEqual(['Ad;Tür;GT', 'Boğaz;Tug;300'])
    click.mockRestore()
  })

  it('has every grid word in all 17 locales', () => {
    const keys = ['commands', 'command.new', 'command.view', 'command.edit', 'command.delete', 'command.retire', 'command.export', 'selectOne', 'onlyOne', 'confirm',
      'cancel', 'retry', 'search', 'searchPlaceholder', 'columnFilters', 'clearFilters', 'loading', 'range', 'pageSize', 'paging', 'first', 'previous', 'next', 'last',
      'pageOf', 'selectAll', 'select', 'filterColumn', 'all', 'noMatch', 'empty', 'selectRow', 'rowHint', 'columns', 'rowActions', 'rowActionsHeader']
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
