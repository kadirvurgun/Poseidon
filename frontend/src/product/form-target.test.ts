import { describe, expect, it } from 'vitest'
import { formHref, splitFormHref } from './form-target'
import { readLocation } from './workspace-location'

// PO6-A item 6 (PO UAT 23.12.2026): Edit in the row menu of sources and requirements did nothing. The row asks for `#edit`; the address
// reader refused the address with the form part, so the shell did not move. The shell now reads the address without it.
describe('form part of a row action address', () => {
  const id = '11111111-1111-4111-8111-111111111111'
  it('splits the form part off and keeps a plain address whole', () => {
    expect(splitFormHref(formHref(`/app/sources/${id}`, 'edit'))).toEqual({ address: `/app/sources/${id}`, form: '#edit' })
    expect(splitFormHref('/app/requirements')).toEqual({ address: '/app/requirements', form: '' })
  })
  it('reads the register address of a row once the form part is off', () => {
    for (const tab of ['sources', 'requirements']) {
      const href = formHref(`/app/${tab}/${id}`, 'edit')
      expect(readLocation(href).invalid).toBeTruthy()
      const read = readLocation(splitFormHref(href).address); expect(read.invalid).toBeFalsy(); expect(read.tab).toBe(tab)
    }
  })
})
