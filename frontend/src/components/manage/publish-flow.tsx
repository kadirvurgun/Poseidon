import { StepProgress, type ProgressStep, type StepState } from '../patterns/StepProgress'
import type { Locale } from '../../i18n'
import { useManageCopy } from './manage-copy'

/**
 * DESIGN-D6-20261206 (Ayarlar / Parametreler "○ Taslak → ◷ Onay → ✓ Yayında"): where one definition revision is, from server
 * facts only. `none` = nothing prepared yet; `unknown` leaves every step unknown (never "published").
 */
export type PublishStage = 'none' | 'draft' | 'review' | 'scheduled' | 'published' | 'unknown'
const states: Record<PublishStage, [StepState, StepState, StepState]> = {
  none: ['todo', 'todo', 'todo'], draft: ['current', 'todo', 'todo'], review: ['done', 'current', 'todo'],
  scheduled: ['done', 'done', 'current'], published: ['done', 'done', 'done'], unknown: ['unknown', 'unknown', 'unknown'],
}
export function publishSteps(stage: PublishStage, c: { flowDraft: string; flowApproval: string; flowPublished: string; flowScheduledHint: string }): ProgressStep[] {
  const [draft, approval, published] = states[stage]
  return [{ key: 'draft', label: c.flowDraft, state: draft }, { key: 'approval', label: c.flowApproval, state: approval },
    { key: 'published', label: c.flowPublished, state: published, hint: stage === 'scheduled' ? c.flowScheduledHint : undefined }]
}
export function PublishFlow({ stage, language }: { stage: PublishStage; language?: Locale }) {
  const c = useManageCopy(language)
  return <div className="publish-flow" data-stage={stage}><StepProgress label={c.flowLabel} steps={publishSteps(stage, c)} showBar={false} language={language}/></div>
}
