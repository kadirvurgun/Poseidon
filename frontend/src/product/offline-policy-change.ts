import { localizedCopy } from '../i18n/messages'
import type { Locale } from '../i18n'
import { ApiError } from './api'

// OFF-09 QA fix: 403 offline_policy_denied on replay/renew of an existing enrollment means the approved tenant offline policy (or the
// operator policy) changed the effective policy of this module: the enrollment's fingerprint no longer matches. Waiting does not help,
// so it is never shown as a transient "still pending": the person is told to renew the enrollment (prepare again). Nothing is deleted;
// the queued records stay sealed on the device.
const copy = localizedCopy('OfflinePolicyChange_ts_copy')
export const offlinePolicyChangedCode = 'offline_policy_denied'
export const isOfflinePolicyChanged = (error: unknown): error is ApiError =>
  error instanceof ApiError && error.status === 403 && error.code === offlinePolicyChangedCode
export const offlinePolicyChangedStatus = (language: Locale) => copy[language].status
