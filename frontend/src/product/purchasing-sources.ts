import { useEffect, useState } from 'react'
import { criticalSpareApi, type Requisition as SpareProposal } from './critical-spares-api'
import { workOrderApi } from './work-order-api'

// NP-12: what a requisition or an issue from stock can refer to on a vessel. A reader without the right to see proposals or work orders gets an empty
// choice; the server checks the reference again.
export function useWorkOrderChoices(vessel: string | null): (readonly [string, string])[] {
  const [choices, setChoices] = useState<{ vessel: string; rows: (readonly [string, string])[] } | null>(null)
  useEffect(() => {
    if (vessel === null) return
    const controller = new AbortController()
    workOrderApi.list(vessel, 0, controller.signal).then(page => { if (!controller.signal.aborted) setChoices({ vessel, rows: page.items.map(w => [w.id, [w.fields.work_order_no.value, w.fields.description.value].filter(Boolean).join(' · ') || w.id.slice(0, 8)] as const) }) })
      .catch(() => { /* No right to read work orders: nothing to choose. */ })
    return () => controller.abort()
  }, [vessel])
  return choices?.vessel === vessel ? choices.rows : []
}
export function useSpareProposals(vessel: string | null): SpareProposal[] {
  const [found, setFound] = useState<{ vessel: string; rows: SpareProposal[] } | null>(null)
  useEffect(() => {
    if (vessel === null) return
    const controller = new AbortController()
    criticalSpareApi.requisitions(vessel, 0, controller.signal).then(page => { if (!controller.signal.aborted) setFound({ vessel, rows: page.items.filter(p => p.state !== 'REJECTED') }) })
      .catch(() => { /* No right to read proposals: nothing to choose. */ })
    return () => controller.abort()
  }, [vessel])
  return found?.vessel === vessel ? found.rows : []
}
