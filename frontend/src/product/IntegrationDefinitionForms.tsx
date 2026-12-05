import { useState } from 'react'
import { Button } from '../components/ui/button'
import { EnterpriseActions } from './EnterprisePatterns'
import { authTypes, connectorTypes, criticalities, definitionCode, directions, emptyConnector, emptyMapping, errorPolicies, limits, protocols, sampleStates, scheduleModes, sourcePath, sourceTypes, stepChoices, stepKey, targetSchemas,
  type Connector, type ConnectorContent, type ConnectorOptions, type MappingContent, type MappingEntry, type MappingOptions, type SampleValue, type SourceField, type Target } from './integration-definition-api'
import { authName, definitionState, protocolName, schemaName, stepName, targetName, type IntegrationCopy } from './integration-definition-view'
import { personName } from './management-review-view'
import { textOrNull } from './risk-api'
import { RiskField } from './RiskWorkspaceParts'
import { name, word } from './technical-screens-view'
import { SystemValue } from '../components/CodeLabel'

// Every field of a connector draft may stay empty; the server lists what a review would still need. No answer is preset.
export type FormProps = { x: IntegrationCopy; busy: boolean; onCancel: () => void }
type Pair = readonly [string, string]
export const tidy = (value: string | null) => value === null ? null : textOrNull(value.trim())
export function Choice({ label, value, options, onChange, x, hint }: { label: string; value: string | null; options: readonly Pair[]; onChange: (value: string | null) => void; x: IntegrationCopy; hint?: string }) {
  return <RiskField label={label} hint={hint}><select value={value ?? ''} onChange={e => onChange(textOrNull(e.target.value))}><option value="">{x.t.notSet}</option>{options.map(([id, text]) => <option key={id} value={id}>{text}</option>)}</select></RiskField>
}
export const Save = ({ x, busy, ready = true, onCancel, onSave }: FormProps & { ready?: boolean; onSave: () => void }) =>
  <EnterpriseActions><Button variant="outline" disabled={busy} onClick={onCancel}>{x.r.cancel}</Button><Button disabled={busy || !ready} onClick={onSave}>{x.r.save}</Button></EnterpriseActions>
const Code = ({ value, onChange, x }: { value: string; onChange: (value: string) => void; x: IntegrationCopy }) =>
  <RiskField label={x.m.shortCode} hint={x.m.shortCodeHint}><input value={value} maxLength={50} required onChange={e => onChange(e.target.value)}/></RiskField>
type Create = FormProps & { onSave: (body: Record<string, unknown>) => void }

export function ConnectorCreate({ options, x, busy, onCancel, onSave }: Create & { options: ConnectorOptions }) {
  const [id] = useState(() => crypto.randomUUID()), [companyId, setCompany] = useState(options.companies.length === 1 ? options.companies[0].id : null), [code, setCode] = useState(''), [title, setTitle] = useState('')
  return <section className="risk-panel risk-editor" aria-label={x.i.newConnector}><h2>{x.i.newConnector}</h2>
    <Choice label={x.m.company} value={companyId} x={x} options={options.companies.map(c => [c.id, name(c.code, c.name)])} onChange={setCompany}/>
    <Code value={code} onChange={setCode} x={x}/><RiskField label={x.i.name}><input value={title} maxLength={200} onChange={e => setTitle(e.target.value)}/></RiskField>
    <Save x={x} busy={busy} ready={companyId !== null && definitionCode.test(code)} onCancel={onCancel} onSave={() => onSave({ id, companyId, code, content: { ...emptyConnector(), name: tidy(title) } })}/>
  </section>
}

export function ConnectorEditor({ record, options, x, busy, onCancel, onSave }: FormProps & { record: Connector; options?: ConnectorOptions; onSave: (content: ConnectorContent) => void }) {
  const { i } = x, [c, setContent] = useState(() => structuredClone(record.content)), set = (patch: Partial<ConnectorContent>) => setContent(current => ({ ...current, ...patch })), file = c.protocol === 'CONTROLLED_FILE'
  // A stored person or address that is no longer offered stays selectable, so that saving another field does not remove it.
  const known = [...(options?.people ?? [])], kept = record.content.ownerId
  if (kept && !known.some(p => p.id === kept)) known.push(record.head.people.find(p => p.id === kept) ?? { id: kept, roles: [] })
  const addresses: Pair[] = (options?.endpoints ?? []).filter(e => e.companyId === record.head.company.id).map(e => [e.code, `${e.code} · ${e.address}`]), stored = record.content.endpointPolicyCode
  if (stored && !addresses.some(([code]) => code === stored)) addresses.push([stored, `${stored} · ${i.ab_endpoint_not_listed}`])
  const secret = (patch: Partial<NonNullable<ConnectorContent['secretRef']>>) => { const next = { secretId: c.secretRef?.secretId ?? '', versionRef: c.secretRef?.versionRef ?? '', ...patch }; set({ secretRef: next.secretId || next.versionRef ? next : null }) }
  const seconds = c.schedule?.intervalSeconds ?? 0, ready = (!c.secretRef || !!c.secretRef.secretId.trim() && !!c.secretRef.versionRef.trim()) && (c.schedule?.mode !== 'INTERVAL' || Number.isInteger(seconds) && seconds >= 60 && seconds <= 86400)
  return <><p className="risk-note">{x.m.personNote}</p>
    <RiskField label={i.name}><input value={c.name ?? ''} maxLength={200} onChange={e => set({ name: textOrNull(e.target.value) })}/></RiskField>
    <Choice label={i.connectorType} value={c.connectorType} x={x} options={connectorTypes.map(v => [v, word(i, 'ct_', v)])} onChange={connectorType => set({ connectorType })}/>
    <Choice label={i.direction} value={c.direction} x={x} options={directions.map(v => [v, word(i, 'dir_', v)])} onChange={direction => set({ direction })}/>
    <Choice label={i.protocol} value={c.protocol} x={x} options={protocols.map(v => [v, protocolName(v, x)])} onChange={protocol => set({ protocol })}/>
    <Choice label={i.authType} value={c.authType} x={x} options={authTypes.map(v => [v, authName(v, x)])} onChange={authType => set({ authType })}/>
    {(!file || c.endpointPolicyCode) && <Choice label={i.endpoint} value={c.endpointPolicyCode} x={x} options={addresses} hint={addresses.length ? undefined : i.ab_endpoint_allow_list} onChange={endpointPolicyCode => set({ endpointPolicyCode })}/>}
    {(!file || c.secretRef) && <><p className="risk-note">{i.secretHint}</p>
      <RiskField label={i.secretId}><input value={c.secretRef?.secretId ?? ''} maxLength={250} autoComplete="off" spellCheck={false} onChange={e => secret({ secretId: e.target.value })}/></RiskField>
      <RiskField label={i.secretVersion}><input value={c.secretRef?.versionRef ?? ''} maxLength={10} autoComplete="off" onChange={e => secret({ versionRef: e.target.value })}/></RiskField></>}
    <fieldset className="risk-rating"><legend>{i.domains}</legend>{targetSchemas.map(d => <label key={d} className="risk-check"><input type="checkbox" checked={c.domainCodes.includes(d)}
      onChange={e => set({ domainCodes: targetSchemas.filter(v => v === d ? e.target.checked : c.domainCodes.includes(v)) })}/>{schemaName(d, x)}</label>)}</fieldset>
    <Choice label={i.schedule} value={c.schedule?.mode ?? null} x={x} options={scheduleModes.map(v => [v, word(i, 'sch_', v)])} onChange={mode => set({ schedule: mode ? { mode, intervalSeconds: null } : null })}/>
    {c.schedule?.mode === 'INTERVAL' && <RiskField label={i.interval} hint="60–86400"><input type="number" min={60} max={86400} step={1} value={c.schedule.intervalSeconds ?? ''}
      onChange={e => set({ schedule: { mode: 'INTERVAL', intervalSeconds: e.target.value ? Number(e.target.value) : null } })}/></RiskField>}
    <Choice label={i.criticality} value={c.criticality} x={x} options={criticalities.map(v => [v, word(i, 'cr_', v)])} onChange={criticality => set({ criticality })}/>
    <Choice label={x.e.owner} value={c.ownerId} x={x} options={known.map(p => [p.id, personName(p.id, known, x)])} onChange={ownerId => set({ ownerId })}/>
    <RiskField label={x.notes}><textarea rows={3} value={c.notes ?? ''} maxLength={4000} onChange={e => set({ notes: textOrNull(e.target.value) })}/></RiskField>
    <Save x={x} busy={busy} ready={ready} onCancel={onCancel} onSave={() => onSave({ ...c, name: tidy(c.name), notes: tidy(c.notes), secretRef: c.secretRef && { secretId: c.secretRef.secretId.trim(), versionRef: c.secretRef.versionRef.trim() } })}/></>
}

export function MappingCreate({ options, x, busy, onCancel, onSave }: Create & { options: MappingOptions }) {
  const [id] = useState(() => crypto.randomUUID()), [connectorId, setConnector] = useState<string | null>(null), [code, setCode] = useState(''), [target, setTarget] = useState<string | null>(null)
  return <section className="risk-panel risk-editor" aria-label={x.i.newMapping}><h2>{x.i.newMapping}</h2>
    <Choice label={x.i.connector} value={connectorId} x={x} options={options.connectors.map(c => [c.id, `${name(c.code, c.name)} · ${definitionState(c.state, x)}`])} onChange={setConnector}/>
    <Code value={code} onChange={setCode} x={x}/>
    <Choice label={x.i.target} value={target} x={x} options={options.targets.map(t => [t.code, schemaName(t.code, x)])} onChange={setTarget}/>
    <Save x={x} busy={busy} ready={connectorId !== null && target !== null && definitionCode.test(code)} onCancel={onCancel} onSave={() => { if (target) onSave({ id, connectorId, code, content: emptyMapping(target) }) }}/>
  </section>
}

// The source fields are a closed list that a person declares; each target field is filled from that list through the closed steps.
export function MappingEditor({ content, target, x, busy, onCancel, onSave }: FormProps & { content: MappingContent; target: Target; onSave: (content: MappingContent) => void }) {
  const { i, r: t } = x, [c, setContent] = useState(() => structuredClone(content)), set = (patch: Partial<MappingContent>) => setContent(current => ({ ...current, ...patch }))
  const [path, setPath] = useState(''), [type, setType] = useState<string | null>(null), paths = c.sourceFields.map(f => f.path), used = (p: string) => c.identityPaths.includes(p) || c.entries.some(e => e.sourcePaths.includes(p))
  const field = (key: string, patch: Partial<SourceField>) => set({ sourceFields: c.sourceFields.map(f => f.path === key ? { ...f, ...patch } : f) })
  const entry = (key: string, patch: Partial<MappingEntry>) => set({ entries: c.entries.map(e => e.targetField === key ? { ...e, ...patch } : e) })
  const chosen = (e: MappingEntry, sourcePaths: string[]) => entry(e.targetField, { sourcePaths, separator: sourcePaths.length > 1 ? e.separator : null, defaultValue: sourcePaths.length ? e.defaultValue : null })
  const free = target.fields.filter(f => f.writable && !c.entries.some(e => e.targetField === f.key)), label = (key: string) => targetName(key, x) + (target.fields.some(f => f.key === key && f.required) ? ` · ${t.required}` : '')
  return <>
    <h3>{i.sourceFields}</h3>
    {c.sourceFields.map(f => <div key={f.path} className="risk-rating" role="group" aria-label={f.path}><SystemValue value={f.path}/> · {word(i, 'ty_', f.type)}
      <label className="risk-check"><input type="checkbox" checked={f.stable} disabled={c.identityPaths.includes(f.path)} onChange={e => field(f.path, { stable: e.target.checked })}/>{i.stable}</label>
      <label className="risk-check"><input type="checkbox" checked={c.identityPaths.includes(f.path)} disabled={!f.stable || !c.identityPaths.includes(f.path) && c.identityPaths.length >= limits.identity}
        onChange={e => set({ identityPaths: e.target.checked ? [...c.identityPaths, f.path] : c.identityPaths.filter(p => p !== f.path) })}/>{i.identity}</label>
      <Button variant="outline" size="sm" disabled={used(f.path)} aria-label={`${t.remove}: ${f.path}`} onClick={() => set({ sourceFields: c.sourceFields.filter(v => v.path !== f.path) })}>{t.remove}</Button></div>)}
    {c.sourceFields.length < limits.sourceFields && <fieldset className="risk-rating"><legend>{i.addSourceField}</legend>
      <RiskField label={i.path} hint={i.pathHint}><input value={path} maxLength={530} spellCheck={false} onChange={e => setPath(e.target.value)}/></RiskField>
      <Choice label={i.type} value={type} x={x} options={sourceTypes.map(v => [v, word(i, 'ty_', v)])} onChange={setType}/>
      <Button variant="outline" disabled={!sourcePath.test(path) || paths.includes(path) || type === null} onClick={() => { if (type) { set({ sourceFields: [...c.sourceFields, { path, type, stable: false }] }); setPath(''); setType(null) } }}>{i.addSourceField}</Button></fieldset>}
    <h3>{i.entries}</h3>
    {c.entries.map(e => { const defaultable = target.fields.some(f => f.key === e.targetField && f.defaultable)
      return <fieldset key={e.targetField} className="risk-rating"><legend>{label(e.targetField)}</legend>
        {e.sourcePaths.length > 0 && <ul>{e.sourcePaths.map(p => <li key={p}><SystemValue value={p}/> <Button variant="outline" size="sm" aria-label={`${t.remove}: ${p}`} onClick={() => chosen(e, e.sourcePaths.filter(v => v !== p))}>{t.remove}</Button></li>)}</ul>}
        {e.literal === null && e.sourcePaths.length < limits.joined && <RiskField label={i.sourceField}><select value="" onChange={v => { if (v.target.value) chosen(e, [...e.sourcePaths, v.target.value]) }}><option value="">{x.t.notSet}</option>
          {paths.filter(p => !e.sourcePaths.includes(p)).map(p => <option key={p} value={p}>{p}</option>)}</select></RiskField>}
        {e.sourcePaths.length > 1 && <RiskField label={i.separator}><input value={e.separator ?? ''} maxLength={10} onChange={v => entry(e.targetField, { separator: v.target.value === '' ? null : v.target.value })}/></RiskField>}
        {defaultable && e.sourcePaths.length === 0 && <RiskField label={i.literal}><input value={e.literal ?? ''} maxLength={200} onChange={v => entry(e.targetField, { literal: textOrNull(v.target.value) })}/></RiskField>}
        {defaultable && e.sourcePaths.length > 0 && <RiskField label={i.defaultValue}><input value={e.defaultValue ?? ''} maxLength={200} onChange={v => entry(e.targetField, { defaultValue: textOrNull(v.target.value) })}/></RiskField>}
        {e.steps.length > 0 && <ol aria-label={i.addStep}>{e.steps.map((s, n) => <li key={n}>{stepName(s, x)} <Button variant="outline" size="sm" aria-label={`${t.remove}: ${stepName(s, x)}`} onClick={() => entry(e.targetField, { steps: e.steps.filter((_, k) => k !== n) })}>{t.remove}</Button></li>)}</ol>}
        {e.steps.length < limits.steps && <RiskField label={i.addStep}><select value="" onChange={v => { if (Object.hasOwn(stepChoices, v.target.value)) entry(e.targetField, { steps: [...e.steps, stepChoices[v.target.value]] }) }}><option value="">{x.t.notSet}</option>
          {Object.values(stepChoices).map(s => <option key={stepKey(s)} value={stepKey(s)}>{stepName(s, x)}</option>)}</select></RiskField>}
        <Choice label={i.errorPolicy} value={textOrNull(e.errorPolicy)} x={x} options={errorPolicies.map(v => [v, word(i, 'ep_', v)])} onChange={v => entry(e.targetField, { errorPolicy: v ?? '' })}/>
        <RiskField label={x.notes}><input value={e.notes ?? ''} maxLength={4000} onChange={v => entry(e.targetField, { notes: textOrNull(v.target.value) })}/></RiskField>
        <Button variant="outline" size="sm" onClick={() => set({ entries: c.entries.filter(v => v.targetField !== e.targetField) })}>{t.remove}: {targetName(e.targetField, x)}</Button></fieldset> })}
    {c.entries.length < limits.entries && free.length > 0 && <RiskField label={i.addEntry}><select value="" onChange={v => { if (v.target.value) set({ entries: [...c.entries, { targetField: v.target.value, sourcePaths: [], literal: null, separator: null, steps: [], defaultValue: null, errorPolicy: '', notes: null }] }) }}>
      <option value="">{x.t.notSet}</option>{free.map(f => <option key={f.key} value={f.key}>{label(f.key)}</option>)}</select></RiskField>}
    <Save x={x} busy={busy} ready={c.entries.every(e => e.errorPolicy !== '')} onCancel={onCancel} onSave={() => onSave({ ...c, entries: c.entries.map(e => ({ ...e, notes: tidy(e.notes) })) })}/></>
}

// A field that is not in the message and a field that is sent empty are two different inputs, so the person says which one it is.
export function SampleForm({ fields, x, busy, onRun }: { fields: SourceField[]; x: IntegrationCopy; busy: boolean; onRun: (values: SampleValue[]) => void }) {
  const { i } = x, [values, setValues] = useState<SampleValue[]>(() => fields.map(f => ({ path: f.path, state: 'MISSING', value: null })))
  const set = (path: string, patch: Partial<SampleValue>) => setValues(current => current.map(v => v.path === path ? { ...v, ...patch } : v))
  return <>{values.map(v => <fieldset key={v.path} className="risk-rating"><legend>{v.path}</legend>
      <RiskField label={x.status}><select value={v.state} onChange={e => { const state = e.target.value as SampleValue['state']; set(v.path, { state, value: state === 'VALUE' ? '' : null }) }}>{sampleStates.map(s => <option key={s} value={s}>{word(i, 'sv_', s)}</option>)}</select></RiskField>
      {v.state === 'VALUE' && <RiskField label={i.sv_VALUE}><input value={v.value ?? ''} maxLength={2000} autoComplete="off" onChange={e => set(v.path, { value: e.target.value })}/></RiskField>}</fieldset>)}
    <EnterpriseActions><Button variant="outline" disabled={busy} onClick={() => onRun(values)}>{i.checkNow}</Button></EnterpriseActions></>
}
