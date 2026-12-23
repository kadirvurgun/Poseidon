import { beforeEach, describe, expect, it } from 'vitest'
import { changeAppLanguage } from '../i18n'
import { ApiError } from './api'
import { isOfflinePolicyChanged, offlinePolicyChangedStatus } from './offline-policy-change'

// OFF-09 QA: 403 offline_policy_denied on an existing enrollment is "policy changed — renew", never a transient wait.
describe('offline policy change', () => {
  beforeEach(async () => { await changeAppLanguage('tr', false) })
  it('recognises only the 403 offline_policy_denied answer', () => {
    expect(isOfflinePolicyChanged(new ApiError(403, 'offline_policy_denied'))).toBe(true)
    expect(isOfflinePolicyChanged(new ApiError(403, 'permission_denied'))).toBe(false)
    expect(isOfflinePolicyChanged(new ApiError(409, 'offline_policy_denied'))).toBe(false)
    expect(isOfflinePolicyChanged(new Error('offline_policy_denied'))).toBe(false)
  })
  it('tells the person to renew and that queued records stay on the device', () => {
    expect(offlinePolicyChangedStatus('tr')).toMatch(/yenileyin/)
    expect(offlinePolicyChangedStatus('en')).toMatch(/Renew the offline enrollment.*stay on this device/)
  })
})
