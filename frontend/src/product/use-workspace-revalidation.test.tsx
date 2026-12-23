import { act, renderHook } from '@testing-library/react'
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { hiddenRevalidationMs, requestWorkspaceRevalidation, useRevalidationPending, useWorkspaceRevalidation, visibleRevalidationMs } from './use-workspace-revalidation'

// DESIGN-02 (PO 14.12.2026: "sayfa ~20 saniyede bir yenileniyor"): workspaces re-read only after a long absence, after a
// reconnect, every 15 minutes while visible, or on an explicit request. Session revocation stays a server check on every request.
let visibility: DocumentVisibilityState = 'visible'
const setVisibility = (value: DocumentVisibilityState) => { visibility = value; document.dispatchEvent(new Event('visibilitychange')) }
const setOnline = (value: boolean) => { Object.defineProperty(navigator, 'onLine', { configurable: true, value }); window.dispatchEvent(new Event(value ? 'online' : 'offline')) }

describe('useWorkspaceRevalidation', () => {
  beforeEach(() => {
    vi.useFakeTimers()
    visibility = 'visible'
    vi.spyOn(document, 'visibilityState', 'get').mockImplementation(() => visibility)
    Object.defineProperty(navigator, 'onLine', { configurable: true, value: true })
  })
  afterEach(() => { vi.useRealTimers(); vi.restoreAllMocks() })

  it('does not revalidate on window focus or a minute of use', () => {
    const { result } = renderHook(() => useWorkspaceRevalidation())
    act(() => { window.dispatchEvent(new Event('focus')) })
    act(() => { vi.advanceTimersByTime(60_000) })
    act(() => { vi.advanceTimersByTime(5 * 60_000) })
    expect(result.current).toBe(0)
  })

  it('does not revalidate when the tab returns after a short absence', () => {
    const { result } = renderHook(() => useWorkspaceRevalidation())
    act(() => setVisibility('hidden'))
    act(() => { vi.advanceTimersByTime(hiddenRevalidationMs - 1000) })
    act(() => setVisibility('visible'))
    expect(result.current).toBe(0)
  })

  it('revalidates when the tab returns after being hidden for five minutes or more', () => {
    const { result } = renderHook(() => useWorkspaceRevalidation())
    act(() => setVisibility('hidden'))
    act(() => { vi.advanceTimersByTime(hiddenRevalidationMs) })
    expect(result.current).toBe(0)
    act(() => setVisibility('visible'))
    expect(result.current).toBe(1)
  })

  it('revalidates on reconnect only after the connection was lost', () => {
    const { result } = renderHook(() => useWorkspaceRevalidation())
    act(() => setOnline(true))
    expect(result.current).toBe(0)
    act(() => setOnline(false))
    expect(result.current).toBe(0)
    act(() => setOnline(true))
    expect(result.current).toBe(1)
  })

  it('revalidates every 15 minutes while visible and not while hidden', () => {
    const { result } = renderHook(() => useWorkspaceRevalidation())
    act(() => { vi.advanceTimersByTime(visibleRevalidationMs) })
    expect(result.current).toBe(1)
    visibility = 'hidden'
    act(() => { vi.advanceTimersByTime(visibleRevalidationMs) })
    expect(result.current).toBe(1)
  })

  it('revalidates on an explicit request and stops listening after unmount', () => {
    const { result, unmount } = renderHook(() => useWorkspaceRevalidation())
    act(() => requestWorkspaceRevalidation())
    expect(result.current).toBe(1)
    unmount()
    expect(() => requestWorkspaceRevalidation()).not.toThrow()
  })
})

describe('useRevalidationPending', () => {
  it('is pending from a new epoch until a new source arrives', () => {
    const first = { id: 1 }, second = { id: 2 }
    const { result, rerender } = renderHook(({ source, epoch }) => useRevalidationPending(source, epoch), { initialProps: { source: first as object | null, epoch: 0 } })
    expect(result.current).toBe(false)
    rerender({ source: first, epoch: 1 })
    expect(result.current).toBe(true)
    rerender({ source: second, epoch: 1 })
    expect(result.current).toBe(false)
  })
})
