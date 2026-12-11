import { act, renderHook } from '@testing-library/react'
import { afterEach, describe, expect, it, vi } from 'vitest'
import { entityHref, readEntityRoute, useCommandKey, useEntityRoute, useServerList } from './EntityWorkspace'
import { defaultGridQuery } from '../components/patterns'
import { ApiError } from './api'

const id = '0f8fad5b-d9cb-469f-a165-70867728950e'

describe('UX-02 list/record address rule', () => {
  it('reads list, new, record, edit and record action under one base', () => {
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groups')).toEqual({ view: 'list' })
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groups/')).toEqual({ view: 'list' })
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groups/new')).toEqual({ view: 'new' })
    expect(readEntityRoute('/app/fleet-groups', `/app/fleet-groups/${id.toUpperCase()}`)).toEqual({ view: 'record', id, edit: false, action: null })
    expect(readEntityRoute('/app/fleet-groups', `/app/fleet-groups/${id}/edit`)).toEqual({ view: 'record', id, edit: true, action: null })
    expect(readEntityRoute('/app/fleet-groups', `/app/fleet-groups/${id}`, '?action=retire')).toEqual({ view: 'record', id, edit: false, action: 'retire' })
  })
  it('refuses foreign paths, non-GUID ids, /new/edit and unsafe actions', () => {
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groupsx')).toBeNull()
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groups/abc')).toBeNull()
    expect(readEntityRoute('/app/fleet-groups', '/app/fleet-groups/new/edit')).toBeNull()
    expect(readEntityRoute('/app/fleet-groups', `/app/fleet-groups/${id}/delete`)).toBeNull()
    expect(readEntityRoute('/app/fleet-groups', `/app/fleet-groups/${id}`, '?action=<script>')).toEqual({ view: 'record', id, edit: false, action: null })
  })
  it('writes the address back for every view', () => {
    const base = '/app/vessel-types'
    for (const route of [{ view: 'list' }, { view: 'new' }, { view: 'record', id, edit: true, action: null }, { view: 'record', id, edit: false, action: 'retire' }] as const)
      expect(readEntityRoute(base, ...(entityHref(base, route).split('?') as [string, string?]).map((part, i) => i ? '?' + part : part) as [string, string?])).toEqual(route)
  })
})

describe('UX-02 shell hooks', () => {
  afterEach(() => { history.replaceState(null, '', '/'); vi.restoreAllMocks() })

  it('moves inside the page without a reload, follows Back, and reloads while a form is dirty', () => {
    history.replaceState(null, '', '/app/fleet-groups?q=north')
    const assign = vi.fn()
    vi.spyOn(window, 'location', 'get').mockReturnValue({ ...window.location, href: 'http://localhost/app/fleet-groups?q=north', pathname: '/app/fleet-groups', search: '?q=north', assign } as Location)
    const { result } = renderHook(() => useEntityRoute('/app/fleet-groups'))
    expect(result.current.route).toEqual({ view: 'list' })
    act(() => result.current.go(`/app/fleet-groups/${id}`))
    expect(result.current.route).toEqual({ view: 'record', id, edit: false, action: null })
    expect(assign).not.toHaveBeenCalled()
    act(() => result.current.setDirty(true))
    act(() => result.current.go('/app/fleet-groups'))
    expect(assign).toHaveBeenCalledWith('/app/fleet-groups')
  })

  it('keeps the same Idempotency-Key for the same payload until the command is done', () => {
    const { result } = renderHook(() => useCommandKey())
    const first = result.current.keyFor('{"a":1}')
    expect(result.current.keyFor('{"a":1}')).toBe(first)
    const other = result.current.keyFor('{"a":2}')
    expect(other).not.toBe(first)
    result.current.done()
    expect(result.current.keyFor('{"a":2}')).not.toBe(other)
  })

  it('keeps the last good page under a load error and retries on demand', async () => {
    const load = vi.fn().mockResolvedValueOnce({ total: 1 }).mockRejectedValueOnce(new ApiError(503, 'unavailable')).mockResolvedValueOnce({ total: 2 })
    const query = defaultGridQuery
    const { result, rerender } = renderHook(({ q }) => useServerList(q, load), { initialProps: { q: query } })
    await vi.waitFor(() => expect(result.current.data).toEqual({ total: 1 }))
    rerender({ q: { ...query, page: 2 } })
    await vi.waitFor(() => expect(result.current.failed).toBe(true))
    expect(result.current.data).toEqual({ total: 1 })
    expect(result.current.error?.status).toBe(503)
    act(() => result.current.retry())
    await vi.waitFor(() => expect(result.current.data).toEqual({ total: 2 }))
    expect(result.current.failed).toBe(false)
  })
})
