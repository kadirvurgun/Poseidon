import { useCallback, useEffect, useState } from 'react'
import { Badge } from '../components/ui/badge'
import { Button } from '../components/ui/button'
import { hasPersonalAppearance, resetToTenantAppearance } from '../theme/appearance-store'
import { ApiError } from './api'
import { EnterpriseActions } from './EnterprisePatterns'
import { RecordFormActions, RecordFormSection } from '../components/patterns/RecordForm'
import { patternText } from '../components/patterns'
import { configApi, modes, palettes, type Branding } from './config-reports-api'
import { ConfigShell, failureText, fieldError, fill, when, word, useConfigLocation, type ConfigView } from './ConfigShell'
import { publishTenantBranding } from './tenant-branding'

// v6 system-branding (Ayarlar design "Marka ve görünüm"). The tenant chooses its name, a short text mark, the default palette and mode of the
// product themes and (UXF-04) an optional PNG/JPEG logo; a person's own appearance choice still overrides the default.
const paths = ['/app/system-branding'] as const
// The same rule as the server (TenantBrandingPolicy): 1-4 letters or digits.
const markPattern = /^[\p{L}\p{N}]{1,4}$/u

export function BrandingWorkspace() {
  const [, navigate] = useConfigLocation(paths)
  const load = useCallback((signal: AbortSignal) => configApi.branding(signal), [])
  // A save reads the page again (a new revision mounts a new form); the confirmation is kept here so that it stays visible.
  const [saved, setSaved] = useState<string | null>(null)
  return <ConfigShell titleKey="pairs.m_c0f1a2b3c4d5e602" description={t => t.brandingDescription} load={load} onNavigate={navigate} tabs={() => []}>
    {(data, view) => <BrandingForm key={`${data.revision}`} data={data} view={view} saved={saved} onSaved={setSaved}/>}
  </ConfigShell>
}

function BrandingForm({ data, view, saved, onSaved }: { data: Branding; view: ConfigView; saved: string | null; onSaved: (text: string | null) => void }) {
  const { t, language, user } = view
  const [displayName, setDisplayName] = useState(data.displayName ?? ''), [shortName, setShortName] = useState(data.shortName ?? '')
  const [palette, setPalette] = useState<string>(data.palette), [mode, setMode] = useState<string>(data.mode)
  const [errors, setErrors] = useState<Record<string, string[]>>({}), [message, setMessage] = useState<string | null>(saved === view.t.brandingSaved ? saved : null), [busy, setBusy] = useState(false)
  const [personal, setPersonal] = useState(hasPersonalAppearance)
  // The saved revision is shown in the shell at once; a reload of the page reads the same values from the server.
  useEffect(() => { publishTenantBranding(data) }, [data])
  const markInvalid = shortName.trim() !== '' && !markPattern.test(shortName.trim())
  const save = async () => {
    if (!user.csrfToken || markInvalid) return
    setBusy(true); setErrors({}); setMessage(null); onSaved(null)
    try {
      const saved = await configApi.saveBranding({ expectedVersion: data.version, displayName: displayName.trim(), shortName: shortName.trim(), palette, mode }, user.csrfToken, crypto.randomUUID())
      publishTenantBranding(saved); setMessage(t.brandingSaved); onSaved(t.brandingSaved); view.reload()
    } catch (error) { setErrors(error instanceof ApiError ? error.errors : {}); setMessage(failureText(t, error)) }
    finally { setBusy(false) }
  }
  const err = (path: string) => fieldError(t, errors, path)
  const markError = markInvalid ? t.shortNameInvalid : err('shortName')
  return <div className="config-layout">
    <form className="form-sheet form-sheet--card config-form" onSubmit={e => { e.preventDefault(); void save() }} aria-labelledby="branding-title">
      <h2 id="branding-title">{t.brandingForm}</h2>
      <p className="config-meta">{data.configured ? fill(t.brandingRevision, { revision: data.revision, date: when(data.savedAt, language)! }) : t.brandingDefault}</p>
      {message && <p role={Object.keys(errors).length || message !== t.brandingSaved ? 'alert' : 'status'}>{message}</p>}
      <RecordFormSection fieldset columns disabled={!data.canEdit || busy || view.offline}>
        <div className="form-field"><label htmlFor="brand-name">{t.displayName}</label>
        <input id="brand-name" value={displayName} maxLength={80} required aria-describedby="brand-name-hint" aria-invalid={!!err('displayName') || undefined} onChange={e => setDisplayName(e.target.value)}/>
        <p id="brand-name-hint" className="config-hint">{t.displayNameHint}</p>
        {err('displayName') && <p className="config-error">{err('displayName')}</p>}</div>
        <div className="form-field"><label htmlFor="brand-short">{t.shortName}</label>
        <input id="brand-short" value={shortName} maxLength={4} required aria-describedby="brand-short-hint" aria-invalid={!!markError || undefined} onChange={e => setShortName(e.target.value.toLocaleUpperCase(language === 'tr' ? 'tr' : undefined))}/>
        <p id="brand-short-hint" className="config-hint">{t.shortNameHint}</p>
        {markError && <p className="config-error" role="alert">{markError}</p>}</div>
        <fieldset className="form-choices"><legend>{t.palette}</legend>{palettes.map(p => <label key={p} className="config-check config-swatch" data-swatch={p}>
          <input type="radio" name="brand-palette" value={p} checked={palette === p} onChange={() => setPalette(p)}/>{word(t, 'palette_', p)}</label>)}</fieldset>
        <fieldset className="form-choices"><legend>{t.defaultMode}</legend>{modes.map(m => <label key={m} className="config-check">
          <input type="radio" name="brand-mode" value={m} checked={mode === m} onChange={() => setMode(m)}/>{word(t, 'mode_', m)}</label>)}</fieldset>
      </RecordFormSection>
      {!data.canEdit && <p className="config-hint">{t.brandingNeedsRight}</p>}
      {data.canEdit && <RecordFormActions label={t.brandingForm} submit={<Button type="submit" disabled={busy || view.offline || !displayName.trim() || !shortName.trim() || markInvalid}>{patternText('form.save', undefined, language)}</Button>}/>}
    </form>
    <section className="config-panel" aria-labelledby="branding-preview">
      <h2 id="branding-preview">{t.preview}</h2>
      <div className="config-brand-preview" data-palette={palette} data-mode={mode}>
        {data.logo ? <img src={data.logo.url} alt="" height={32} className="config-logo-preview"/> : <span className="enterprise-tenant-mark" aria-hidden="true">{shortName || '—'}</span>}<strong>{displayName || t.unnamed}</strong>
      </div>
      <LogoPanel data={data} view={view} saved={saved} onSaved={onSaved}/>
      <p className="config-hint">{t.personalOverrides}</p>
      {personal ? <EnterpriseActions align="start"><Badge tone="neutral">{t.personalActive}</Badge>
          <Button variant="outline" onClick={() => { resetToTenantAppearance(); setPersonal(false) }}>{t.useTenantDefault}</Button></EnterpriseActions>
        : <p className="config-meta">{t.tenantDefaultActive}</p>}
    </section>
  </div>
}

const kilobytes = (bytes: number) => `${Math.round(bytes / 1024)} KB`
const formatName = (type: string) => type === 'image/png' ? 'PNG' : type === 'image/jpeg' ? 'JPEG' : type
type Picked = { name: string; type: string; bytes: number; data: string; preview: string; width: number | null; height: number | null }

function readFile(file: File): Promise<string> {
  return new Promise((resolve, reject) => { const reader = new FileReader(); reader.onload = () => resolve(String(reader.result)); reader.onerror = () => reject(reader.error); reader.readAsDataURL(file) })
}

// UXF-04: the logo upload stays folded until it is opened; it names the formats, the sizes that stay sharp in the top bar and the server limits.
function LogoPanel({ data, view, saved, onSaved }: { data: Branding; view: ConfigView; saved: string | null; onSaved: (text: string | null) => void }) {
  const { t, user } = view, limits = data.logoLimits
  const [picked, setPicked] = useState<Picked | null>(null), [problem, setProblem] = useState<string | null>(null), [message, setMessage] = useState<string | null>(saved === t.logoSaved || saved === t.logoRemoved ? saved : null), [busy, setBusy] = useState(false)
  const disabled = !data.canEdit || !data.configured || busy || view.offline || data.version === null
  const pick = async (file: File | undefined) => {
    setPicked(null); setProblem(null); setMessage(null)
    if (!file) return
    if (!limits.types.includes(file.type)) { setProblem(t.err_logo_unsupported_type); return }
    if (file.size === 0) { setProblem(t.err_logo_empty); return }
    if (file.size > limits.maxBytes) { setProblem(fill(t.err_logo_too_large_size, { size: kilobytes(limits.maxBytes) })); return }
    const url = await readFile(file), data64 = url.slice(url.indexOf(',') + 1)
    const next: Picked = { name: file.name, type: file.type, bytes: file.size, data: data64, preview: url, width: null, height: null }
    setPicked(next)
    // The size in pixels is checked again by the server; the browser only tells it early.
    const image = new Image()
    image.onload = () => {
      const { naturalWidth: width, naturalHeight: height } = image
      setPicked(current => current === next ? { ...next, width, height } : current)
      if (width < limits.minPixels || height < limits.minPixels || width > limits.maxWidth || height > limits.maxHeight) setProblem(t.err_logo_dimensions)
    }
    image.src = url
  }
  const send = async (value: string | null) => {
    if (!user.csrfToken || data.version === null) return
    setBusy(true); setProblem(null); setMessage(null)
    try {
      const saved = await configApi.saveLogo({ expectedVersion: data.version, data: value }, user.csrfToken, crypto.randomUUID())
      publishTenantBranding(saved); setMessage(value ? t.logoSaved : t.logoRemoved); onSaved(value ? t.logoSaved : t.logoRemoved); setPicked(null); view.reload()
    } catch (error) { setProblem(error instanceof ApiError && error.errors.logo?.length ? word(t, 'err_', error.errors.logo[0]) : failureText(t, error)) }
    finally { setBusy(false) }
  }
  const sizes = fill(t.logoSizes, { wideWidth: limits.wideWidth, wideHeight: limits.wideHeight, squareSize: `${limits.square}×${limits.square}`, min: limits.minPixels, maxWidth: limits.maxWidth, maxHeight: limits.maxHeight })
  return <details className="config-logo-panel" data-testid="logo-panel">
    <summary>{t.logoUpload}</summary>
    <div className="config-logo-body">
      <h3>{t.logoCurrent}</h3>
      {data.logo ? <figure className="config-logo-current"><img src={data.logo.url} alt={t.logoCurrent} height={32}/>
          <figcaption>{fill(t.logoFacts, { format: formatName(data.logo.type), width: data.logo.width, height: data.logo.height, size: kilobytes(data.logo.bytes) })}</figcaption></figure>
        : <p className="config-meta" data-state="no-logo">{t.logoNone}</p>}
      <ul className="config-hint" aria-label={t.logoRules}>
        <li>{fill(t.logoFormats, { formats: limits.types.map(formatName).join(', ') })}</li>
        <li>{sizes}</li>
        <li>{fill(t.logoMaxSize, { size: kilobytes(limits.maxBytes) })}</li>
        <li>{t.logoShellNote}</li>
      </ul>
      {!data.configured && <p className="config-hint" role="note">{t.logoNeedsName}</p>}
      {data.canEdit && <>
        <div className="form-field"><label htmlFor="brand-logo">{t.logoChoose}</label>
          <input id="brand-logo" type="file" accept={limits.types.join(',')} disabled={disabled} aria-describedby="brand-logo-hint" onChange={e => void pick(e.target.files?.[0])}/>
          <p id="brand-logo-hint" className="config-hint">{sizes}</p></div>
        {picked && <p className="config-meta" data-testid="logo-picked">{picked.width !== null && picked.height !== null
          ? fill(t.logoPicked, { name: picked.name, width: picked.width, height: picked.height, size: kilobytes(picked.bytes) })
          : fill(t.logoPickedNoSize, { name: picked.name, size: kilobytes(picked.bytes) })}</p>}
        {picked && <img src={picked.preview} alt={t.logoPreview} height={32} className="config-logo-preview"/>}
        {problem && <p className="config-error" role="alert">{problem}</p>}
        {message && <p role="status">{message}</p>}
        <RecordFormActions label={t.logoUpload} start={data.logo ? <Button type="button" variant="outline" disabled={disabled} onClick={() => void send(null)}>{t.logoRemove}</Button> : undefined}
          submit={<Button type="button" disabled={disabled || !picked || !!problem} onClick={() => picked && void send(picked.data)}>{t.logoSave}</Button>}/></>}
    </div>
  </details>
}
