import { useCallback, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { StateMessage } from '../components/ui/state-message'
import { hasPersonalAppearance, resetToTenantAppearance } from '../theme/appearance-store'
import { ApiError } from './api'
import { EnterpriseActions } from './EnterprisePatterns'
import { configApi, modes, palettes, type Branding } from './config-reports-api'
import { ConfigShell, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigView } from './ConfigShell'
import { publishTenantBranding } from './tenant-branding'

// v6 system-branding (Ayarlar design "Marka ve görünüm"). File storage is closed in UAT: no logo upload, URL or inline SVG. The tenant chooses its
// name, a short text mark and the default palette and mode of the product themes; a person's own appearance choice still overrides the default.
const paths = ['/app/system-branding'] as const

export function BrandingWorkspace() {
  const [, navigate] = useConfigLocation(paths)
  const load = useCallback((signal: AbortSignal) => configApi.branding(signal), [])
  return <ConfigShell titleKey="pairs.m_c0f1a2b3c4d5e602" description={t => t.brandingDescription} load={load} onNavigate={navigate} tabs={() => []}>
    {(data, view) => <BrandingForm key={`${data.revision}`} data={data} view={view}/>}
  </ConfigShell>
}

function BrandingForm({ data, view }: { data: Branding; view: ConfigView }) {
  const { t, language, user } = view
  const [displayName, setDisplayName] = useState(data.displayName ?? ''), [shortName, setShortName] = useState(data.shortName ?? '')
  const [palette, setPalette] = useState<string>(data.palette), [mode, setMode] = useState<string>(data.mode)
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [message, setMessage] = useState<string | null>(null), [busy, setBusy] = useState(false)
  const [personal, setPersonal] = useState(hasPersonalAppearance)
  const save = async () => {
    if (!user.csrfToken) return
    setBusy(true); setErrors({}); setMessage(null)
    try {
      const saved = await configApi.saveBranding({ expectedVersion: data.version, displayName: displayName.trim(), shortName: shortName.trim(), palette, mode }, user.csrfToken, crypto.randomUUID())
      publishTenantBranding(saved); setMessage(t.brandingSaved); view.reload()
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const err = (path: string) => fieldError(t, errors, path)
  return <div className="config-layout">
    <form className="form-sheet form-sheet--card config-form" onSubmit={e => { e.preventDefault(); void save() }} aria-labelledby="branding-title">
      <h2 id="branding-title">{t.brandingForm}</h2>
      <p className="config-meta">{data.configured ? fill(t.brandingRevision, { revision: data.revision, date: when(data.savedAt, language)! }) : t.brandingDefault}</p>
      {message && <p role={Object.keys(errors).length || message !== t.brandingSaved ? 'alert' : 'status'}>{message}</p>}
      <fieldset className="form-grid" disabled={!data.canEdit || busy || view.offline}>
        <div className="form-field"><label htmlFor="brand-name">{t.displayName}</label>
        <input id="brand-name" value={displayName} maxLength={80} required aria-invalid={!!err('displayName') || undefined} onChange={e => setDisplayName(e.target.value)}/>
        {err('displayName') && <p className="config-error">{err('displayName')}</p>}</div>
        <div className="form-field"><label htmlFor="brand-short">{t.shortName}</label>
        <input id="brand-short" value={shortName} maxLength={4} required aria-describedby="brand-short-hint" aria-invalid={!!err('shortName') || undefined} onChange={e => setShortName(e.target.value.toUpperCase())}/>
        <p id="brand-short-hint" className="config-hint">{t.shortNameHint}</p>
        {err('shortName') && <p className="config-error">{err('shortName')}</p>}</div>
        <fieldset className="form-choices"><legend>{t.palette}</legend>{palettes.map(p => <label key={p} className="config-check config-swatch" data-swatch={p}>
          <input type="radio" name="brand-palette" value={p} checked={palette === p} onChange={() => setPalette(p)}/>{word(t, 'palette_', p)}</label>)}</fieldset>
        <fieldset className="form-choices"><legend>{t.defaultMode}</legend>{modes.map(m => <label key={m} className="config-check">
          <input type="radio" name="brand-mode" value={m} checked={mode === m} onChange={() => setMode(m)}/>{word(t, 'mode_', m)}</label>)}</fieldset>
      </fieldset>
      {!data.canEdit && <p className="config-hint">{t.brandingNeedsRight}</p>}
      {data.canEdit && <EnterpriseActions><Button type="submit" disabled={busy || view.offline || !displayName.trim() || !shortName.trim()}>{t.saveBranding}</Button></EnterpriseActions>}
    </form>
    <section className="config-panel" aria-labelledby="branding-preview">
      <h2 id="branding-preview">{t.preview}</h2>
      <div className="config-brand-preview" data-palette={palette} data-mode={mode}>
        <span className="enterprise-tenant-mark" aria-hidden="true">{shortName || '—'}</span><strong>{displayName || t.unnamed}</strong>
      </div>
      <StateMessage kind="info" title={t.logoTitle}>{t.logoNote}</StateMessage>
      <p className="config-hint">{t.personalOverrides}</p>
      {personal ? <EnterpriseActions align="start"><Badge tone="neutral">{t.personalActive}</Badge>
          <Button variant="outline" onClick={() => { resetToTenantAppearance(); setPersonal(false) }}>{t.useTenantDefault}</Button></EnterpriseActions>
        : <p className="config-meta">{t.tenantDefaultActive}</p>}
    </section>
  </div>
}
