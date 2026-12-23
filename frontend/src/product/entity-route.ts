// UX-02 address rule shared by every list-first page (see EntityWorkspace.tsx).
export type EntityRoute = Readonly<{ view: 'list' } | { view: 'new' } | { view: 'record'; id: string; edit: boolean; action: string | null }>

const guid = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i
const escape = (value: string) => value.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')

/** Reads an address under `base`; null when it does not belong to this page or the record id is not a GUID. */
export function readEntityRoute(base: string, pathname: string, search = ''): EntityRoute | null {
  const match = new RegExp(`^${escape(base)}(?:/([^/]+)(?:/(edit))?)?/?$`).exec(pathname)
  if (!match) return null
  if (!match[1]) return { view: 'list' }
  if (match[1] === 'new' && !match[2]) return { view: 'new' }
  if (!guid.test(match[1])) return null
  const action = new URLSearchParams(search).get('action')
  return { view: 'record', id: match[1].toLowerCase(), edit: match[2] === 'edit', action: action && /^[a-z-]{1,32}$/.test(action) ? action : null }
}

export const entityHref = (base: string, route: EntityRoute) =>
  route.view === 'list' ? base : route.view === 'new' ? `${base}/new` : `${base}/${route.id}${route.edit ? '/edit' : ''}${route.action ? `?action=${route.action}` : ''}`
