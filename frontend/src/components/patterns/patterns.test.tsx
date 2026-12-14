import { readFileSync } from 'node:fs'
import { dirname, join } from 'node:path'
import { fileURLToPath } from 'node:url'
import { act, fireEvent, render, screen, within } from '@testing-library/react'
import userEvent from '@testing-library/user-event'
import { useState } from 'react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { changeAppLanguage, locales } from '../../i18n'
import { presentationText } from '../../i18n/presentation'
import { ApiError } from '../../product/api'
import { DataTable, DataTableBulkBar } from './DataTable'
import { FieldError, RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, fieldErrorItems, fieldErrorText, invalidProps } from './RecordForm'
import { RecordTypeTile } from './RecordTypeTile'
import { SegmentedControl } from './SegmentedControl'
import { StepProgress, linearSteps } from './StepProgress'
import { UndoToast, undoDurationMs } from './UndoToast'

// DESIGN-D2-20261206: shared record patterns (KayitListe, KayitForm, Durumlar, EkranKaliplari).
beforeEach(async () => { await changeAppLanguage('tr', false); localStorage.clear() })
afterEach(() => { vi.useRealTimers() })

describe('SegmentedControl', () => {
  it('is a radio group with one tab stop; arrows, Home and End move and select, disabled options are skipped', async () => {
    const onChange = vi.fn()
    function Host() { const [v, setV] = useState<'a' | 'b' | 'c' | 'd'>('a'); return <SegmentedControl label="Yoğunluk" value={v} onChange={x => { onChange(x); setV(x) }}
      options={[{ value: 'a', label: 'A' }, { value: 'b', label: 'B', disabled: true }, { value: 'c', label: 'C' }, { value: 'd', label: 'D' }]}/> }
    render(<Host/>)
    const group = screen.getByRole('radiogroup', { name: 'Yoğunluk' })
    const radios = within(group).getAllByRole('radio')
    expect(radios.map(r => r.tabIndex)).toEqual([0, -1, -1, -1])
    expect(radios[0]).toHaveAttribute('aria-checked', 'true')
    radios[0].focus()
    fireEvent.keyDown(radios[0], { key: 'ArrowRight' })
    expect(onChange).toHaveBeenLastCalledWith('c')
    expect(document.activeElement).toBe(radios[2])
    fireEvent.keyDown(radios[2], { key: 'End' }); expect(onChange).toHaveBeenLastCalledWith('d')
    fireEvent.keyDown(radios[3], { key: 'ArrowRight' }); expect(onChange).toHaveBeenLastCalledWith('a')
    fireEvent.keyDown(radios[0], { key: 'ArrowLeft' }); expect(onChange).toHaveBeenLastCalledWith('d')
    await userEvent.setup().click(screen.getByRole('radio', { name: 'C' }))
    expect(screen.getByRole('radio', { name: 'C' })).toHaveAttribute('aria-checked', 'true')
  })
})

describe('StepProgress', () => {
  it('marks the current step with aria-current and names every state in text, not colour alone', () => {
    render(<StepProgress label="İzin adımları" steps={linearSteps(['a', 'b', 'c', 'd'], 'c', k => k.toUpperCase())}/>)
    const group = screen.getByRole('group', { name: 'İzin adımları' })
    expect(group).toHaveTextContent('Adım 3 / 4')
    expect(group).toHaveTextContent('2 / 4 adım tamamlandı')
    const items = within(group).getAllByRole('listitem')
    expect(items.map(i => i.getAttribute('data-state'))).toEqual(['done', 'done', 'current', 'todo'])
    expect(items[2]).toHaveAttribute('aria-current', 'step')
    expect(items[0]).toHaveTextContent('(tamamlandı)')
    expect(items[3]).toHaveTextContent('(sırada)')
  })
  it('never counts an unknown stage as done (UNKNOWN is not converted to a finished step)', () => {
    const steps = linearSteps(['a', 'b'], 'zzz' as 'a', k => k)
    expect(steps.map(s => s.state)).toEqual(['unknown', 'unknown'])
    render(<StepProgress label="Akış" steps={steps}/>)
    expect(screen.getByRole('group', { name: 'Akış' })).toHaveTextContent('0 / 2 adım tamamlandı')
    expect(screen.getAllByText('(durumu bilinmiyor)', { exact: false })).toHaveLength(2)
  })
  it('renders navigation buttons only when steps are selectable', async () => {
    const onSelect = vi.fn()
    render(<StepProgress label="Ekranlar" steps={[{ key: 'x', label: 'Başvuru', state: 'current' }, { key: 'y', label: 'Onay', state: 'todo', disabled: true }]} onSelect={onSelect}/>)
    expect(screen.getByRole('navigation', { name: 'Ekranlar' })).toBeInTheDocument()
    await userEvent.setup().click(screen.getByRole('button', { name: /Başvuru/ }))
    expect(onSelect).toHaveBeenCalledWith('x')
    expect(screen.getByRole('button', { name: /Onay/ })).toBeDisabled()
  })
})

describe('RecordTypeTile', () => {
  it('is decorative by default and an image with the type name on request, in the selected language', async () => {
    const { rerender } = render(<RecordTypeTile kind="permit"/>)
    const tile = document.querySelector('.record-type-tile')!
    expect(tile).toHaveAttribute('aria-hidden', 'true')
    expect(tile.textContent).toBe('İZN')
    rerender(<RecordTypeTile kind="risk" announce/>)
    expect(screen.getByRole('img', { name: 'Risk değerlendirmesi' })).toHaveTextContent('RSK')
    await act(() => changeAppLanguage('en', false))
    rerender(<RecordTypeTile kind="permit" announce/>)
    expect(screen.getByRole('img', { name: 'Permit to work' })).toHaveTextContent('PTW')
  })
})

describe('UndoToast', () => {
  it('offers undo for 6 seconds, pauses while focused, and closes on Escape', () => {
    vi.useFakeTimers()
    const onUndo = vi.fn(), onClose = vi.fn()
    const { unmount } = render(<UndoToast message="Filtre kaldırıldı" onUndo={onUndo} onClose={onClose}/>)
    expect(screen.getByRole('status')).toHaveTextContent('Filtre kaldırıldı')
    act(() => { vi.advanceTimersByTime(undoDurationMs - 1) }); expect(onClose).not.toHaveBeenCalled()
    act(() => { vi.advanceTimersByTime(1) }); expect(onClose).toHaveBeenCalledTimes(1)
    unmount(); onClose.mockReset()
    render(<UndoToast message="x" onUndo={onUndo} onClose={onClose}/>)
    const undo = screen.getByRole('button', { name: 'Geri al' })
    act(() => { undo.focus() })
    act(() => { vi.advanceTimersByTime(undoDurationMs * 3) }); expect(onClose).not.toHaveBeenCalled()
    fireEvent.click(undo); expect(onUndo).toHaveBeenCalledTimes(1); expect(onClose).toHaveBeenCalledTimes(1)
    onClose.mockReset()
    fireEvent.keyDown(screen.getByRole('status'), { key: 'Escape' }); expect(onClose).toHaveBeenCalledTimes(1)
  })
})

describe('DataTable', () => {
  const table = <table><thead><tr><th>Kayıt</th></tr></thead><tbody><tr data-selected="true"><td>R-1</td></tr><tr><td>R-2</td></tr></tbody></table>
  it('keeps the table as the direct child of a labelled, focusable scroll region (U-12 scroller)', () => {
    render(<DataTable id="t1" label="Emniyet kayıtları">{table}</DataTable>)
    const region = screen.getByRole('region', { name: 'Emniyet kayıtları (kaydırılabilir tablo)' })
    expect(region.firstElementChild?.tagName).toBe('TABLE')
    expect(region).toHaveAttribute('tabindex', '0')
  })
  it('switches comfortable / compact density from the view options and keeps it on this device', async () => {
    const user = userEvent.setup()
    const { unmount } = render(<DataTable id="t2" label="L">{table}</DataTable>)
    const frame = document.querySelector('[data-slot="data-table"]')!
    expect(frame).toHaveAttribute('data-density', 'comfortable')
    // DESIGN-01: the density switch lives in the view-options popover of the toolbar.
    await user.click(screen.getByRole('button', { name: 'Görünüm seçenekleri' }))
    await user.click(screen.getByRole('radio', { name: 'Sıkı' }))
    expect(frame).toHaveAttribute('data-density', 'compact')
    expect(JSON.parse(localStorage.getItem('poseidon.view.t2')!)).toEqual({ density: 'compact' })
    unmount()
    render(<DataTable id="t2" label="L">{table}</DataTable>)
    expect(document.querySelector('[data-slot="data-table"]')).toHaveAttribute('data-density', 'compact')
  })
  it('removes a filter chip and offers a local undo only when the removal is reversible', async () => {
    const user = userEvent.setup(), onRemove = vi.fn(), onRestore = vi.fn(), onRemoveOnly = vi.fn()
    render(<DataTable id="t3" label="L" chips={[{ key: 'a', label: 'Durum: Açık', onRemove, onRestore }, { key: 'b', label: 'Gemi: A', onRemove: onRemoveOnly }]}>{table}</DataTable>)
    const chips = screen.getByRole('list', { name: 'Etkin filtreler' })
    await user.click(within(chips).getByRole('button', { name: 'Durum: Açık filtresini kaldır' }))
    expect(onRemove).toHaveBeenCalledTimes(1)
    expect(screen.getByRole('status')).toHaveTextContent('Filtre kaldırıldı: Durum: Açık')
    await user.click(screen.getByRole('button', { name: 'Geri al' }))
    expect(onRestore).toHaveBeenCalledTimes(1)
    await user.click(within(chips).getByRole('button', { name: 'Gemi: A filtresini kaldır' }))
    expect(onRemoveOnly).toHaveBeenCalledTimes(1)
    expect(screen.queryByRole('button', { name: 'Geri al' })).toBeNull()
  })
  it('saves the current view locally and offers it back when the view differs', async () => {
    const user = userEvent.setup(), apply = vi.fn()
    const { rerender } = render(<DataTable id="t4" label="L" savedView={{ current: 'workType=HOT', apply }}>{table}</DataTable>)
    expect(screen.queryByRole('button', { name: 'Kayıtlı görünümü aç' })).toBeNull()
    await user.click(screen.getByRole('button', { name: 'Görünümü kaydet' }))
    expect(screen.getByText('Görünüm yalnız bu cihazda kaydedildi')).toBeInTheDocument()
    rerender(<DataTable id="t4" label="L" savedView={{ current: '', apply }}>{table}</DataTable>)
    await user.click(screen.getByRole('button', { name: 'Kayıtlı görünümü aç' }))
    expect(apply).toHaveBeenCalledWith('workType=HOT')
  })
  it('shows the bulk bar only while rows are selected', async () => {
    const onClear = vi.fn()
    const { rerender } = render(<DataTableBulkBar count={0} onClear={onClear}><button>Dışa aktar</button></DataTableBulkBar>)
    expect(screen.queryByRole('region', { name: 'Toplu işlemler' })).toBeNull()
    rerender(<DataTableBulkBar count={3} onClear={onClear}><button>Dışa aktar</button></DataTableBulkBar>)
    expect(screen.getByRole('region', { name: 'Toplu işlemler' })).toHaveTextContent('3 kayıt seçildi')
    await userEvent.setup().click(screen.getByRole('button', { name: 'Seçimi temizle' }))
    expect(onClear).toHaveBeenCalled()
  })
})

describe('RecordForm', () => {
  it('maps server field codes to words, links the summary to the fields and never shows a raw code', () => {
    const errors = { 'fields.endAt': ['end_before_start'], title: ['required'] }
    expect(fieldErrorText(errors, 'endAt')).toBe(presentationText('problem.field.order', undefined, 'tr'))
    expect(fieldErrorText(errors, 'missing')).toBeNull()
    const items = fieldErrorItems(errors, p => p === 'title' ? 'Başlık' : 'Bitiş', p => 'f-' + p)
    render(<RecordForm label="İzin formu" title="Temel bilgiler" errors={items} errorAttempt={1}>
      <label htmlFor="f-title">Başlık</label><input id="f-title" {...invalidProps(fieldErrorText(errors, 'title'), 'f-title-error')}/>
      <FieldError id="f-title-error" message={fieldErrorText(errors, 'title')}/>
    </RecordForm>)
    const summary = screen.getByRole('group', { name: '2 alanı düzeltin' })
    expect(within(summary).getAllByRole('link').map(a => a.getAttribute('href'))).toEqual(['#f-fields.endAt', '#f-title'])
    expect(summary).not.toHaveTextContent('end_before_start')
    expect(screen.getByLabelText('Başlık')).toHaveAttribute('aria-invalid', 'true')
    expect(screen.getByLabelText('Başlık')).toHaveAccessibleDescription(/!/)
  })
  it('reuses the shared request problem notice: a 409 offers load-latest and keeps the draft', async () => {
    const reload = vi.fn()
    render(<RecordForm label="F" problem={{ kind: 'request', error: new ApiError(409, 'version_conflict'), onReloadLatest: reload }}><p>gövde</p></RecordForm>)
    const alert = screen.getByRole('alert')
    expect(alert).toHaveAttribute('data-problem', 'conflict')
    await userEvent.setup().click(within(alert).getByRole('button', { name: presentationText('problem.conflictReload', undefined, 'tr') }))
    expect(reload).toHaveBeenCalled()
    expect(screen.getByText('gövde')).toBeInTheDocument()
  })
  it('reuses the uncertain-outcome panel and separates draft from submit in the action row', () => {
    render(<RecordForm label="F" status={{ text: 'Taslak', tone: 'unknown' }} policyNote problem={{ kind: 'uncertain', busy: false, onCheck: () => {} }}
      aside={<RecordSummaryPanel title="Kontroller" items={[{ key: 'a', text: 'Gaz ölçümü zorunlu', tone: 'warning' }, { key: 'b', text: 'Eğitim durumu', tone: 'unknown' }]}/>}>
      <RecordFormSection title="Temel bilgiler"><p>alanlar</p></RecordFormSection>
      <RecordFormActions start={<button>Geri</button>} draft={<button>Taslağı kaydet</button>} submit={<button disabled>Gönder</button>}/>
    </RecordForm>)
    expect(screen.getByTestId('uncertain-outcome')).toBeInTheDocument()
    expect(screen.getByRole('region', { name: 'Temel bilgiler' })).toBeInTheDocument()
    expect(screen.getByText(/Taslak eksik alanlarla kaydedilebilir/)).toBeInTheDocument()
    const aside = screen.getByRole('complementary', { name: 'Özet ve kontroller' })
    expect(within(aside).getByText('Eğitim durumu').parentElement).toHaveTextContent('(bilinmiyor)')
    expect(within(aside).getByText('Eğitim durumu').closest('li')).toHaveAttribute('data-tone', 'unknown')
    expect(screen.getByRole('button', { name: 'Gönder' })).toBeDisabled()
    expect(screen.getByRole('button', { name: 'Taslağı kaydet' })).toBeEnabled()
  })
})

describe('pattern words', () => {
  it('exist in every locale with the same placeholders', async () => {
    const here = dirname(fileURLToPath(import.meta.url))
    const en = JSON.parse(readFileSync(join(here, '../../i18n/presentation/en.json'), 'utf8')).pattern as Record<string, unknown>
    for (const locale of locales) {
      const value = JSON.parse(readFileSync(join(here, `../../i18n/presentation/${locale}.json`), 'utf8')).pattern as Record<string, unknown>
      expect(Object.keys(value).sort(), locale).toEqual(Object.keys(en).sort())
      expect(presentationText('pattern.undo', undefined, locale)).not.toBe('pattern.undo')
    }
  })
  it('keeps the table scroller compatible with the U-12 rule (position:relative is not overridden)', () => {
    const here = dirname(fileURLToPath(import.meta.url))
    const css = readFileSync(join(here, 'patterns.css'), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '')
    expect(css).not.toMatch(/data-table__scroll[^{]*\{[^}]*position\s*:/)
    expect(css).not.toMatch(/data-table__scroll[^{]*\{[^}]*overflow/)
  })
})
