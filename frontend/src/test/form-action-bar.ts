// PO6-D test helper (shared by the regression tests of the form action standard).
// PO6-D form action standard (docs/design/form-actions-standard.md): the one bar of a form, in the order Cancel · (Save draft) · Save,
// fixed to the bottom of the window and a direct child of its form.
export function standardBar(scope: ParentNode = document) {
  const bars = [...scope.querySelectorAll<HTMLElement>('.record-form-actions--sticky')]
  if (bars.length !== 1) throw new Error('expected one sticky form action bar, found ' + bars.length)
  const bar = bars[0]
  return { bar, order: [...bar.querySelectorAll('button')].filter(b => !b.closest('.record-form-actions__note')).map(b => b.textContent?.trim()), inForm: bar.parentElement?.tagName === 'FORM' }
}
