import { render, screen } from '@testing-library/react'
import { describe, expect, it } from 'vitest'
import { StateMessage } from './state-message'
import type { StateKind } from './state-message'

// DESIGN-SHELL-20261205 (Durumlar): shared state message keeps tone, role and UNKNOWN semantics fixed per kind.
describe('StateMessage', () => {
  it('announces a failure as an alert with the support reference as secondary text', () => {
    render(<StateMessage kind="error" title="Kaydedilemedi" supportCode="63bc93ba · 503"><p>Bilgileriniz bu cihazda korundu.</p></StateMessage>)
    const alert = screen.getByRole('alert')
    expect(alert).toHaveAttribute('data-kind', 'error')
    expect(alert).toHaveTextContent('Kaydedilemedi')
    expect(alert).toHaveTextContent('Bilgileriniz bu cihazda korundu.')
    expect(alert.querySelector('.state-message-support')).toHaveTextContent('63bc93ba · 503')
  })

  it.each<[StateKind, 'alert' | 'status' | null]>([
    ['warning', 'alert'], ['info', 'status'], ['success', 'status'], ['unknown', 'status'], ['offline', 'status'], ['loading', 'status'],
    ['empty', null], ['denied', null], ['not-found', null],
  ])('%s uses the %s live role', (kind, role) => {
    const { container } = render(<StateMessage kind={kind} title={`T-${kind}`} />)
    const node = container.querySelector('[data-slot="state-message"]')!
    expect(node.getAttribute('role')).toBe(role)
    expect(node).toHaveAttribute('data-kind', kind)
  })

  it('keeps UNKNOWN its own kind (never success) and marks loading busy', () => {
    const { container } = render(<><StateMessage kind="unknown" title="Bilinmiyor" /><StateMessage kind="loading" title="Yükleniyor" /></>)
    const [unknown, loading] = container.querySelectorAll('[data-slot="state-message"]')
    expect(unknown).toHaveAttribute('data-kind', 'unknown')
    expect(unknown).not.toHaveAttribute('data-kind', 'success')
    expect(loading).toHaveAttribute('aria-busy', 'true')
    expect(unknown).not.toHaveAttribute('aria-busy')
  })

  it('renders the next-step actions and centres page-level empty states', () => {
    render(<StateMessage kind="empty" title="Henüz kayıt yok" actions={<button type="button">İlk kaydı oluştur</button>} />)
    expect(screen.getByRole('button', { name: 'İlk kaydı oluştur' })).toBeInTheDocument()
    expect(screen.getByText('Henüz kayıt yok').closest('[data-slot="state-message"]')).toHaveClass('state-message-centred')
  })
})
