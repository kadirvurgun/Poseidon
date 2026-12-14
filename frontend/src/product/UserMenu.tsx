import { useEffect, useId, useRef, useState, type MouseEvent as ReactMouseEvent } from 'react';
import { BookOpen, ChevronDown, LogOut, UserCog } from 'lucide-react';
import { localizedCopy, localizedText } from '../i18n/messages';
import type { Locale as AppLocale } from '../i18n';
import type { Session } from './directory-contract';
import type { IdentitySession } from '../identity/identity-http';
import { AccountAvatar } from '../identity/AccountAvatar';
import { AppearanceControls } from '../theme/AppearanceControls';
import { submitSignOut } from './sign-out';

const signOutCopy = localizedCopy('SignIn_tsx_copy');
const helpCenterCopy = localizedCopy('HelpCenter_tsx_copy');

/** Plain left click on an in-app link: guarded in-app navigation; modified clicks keep the browser behaviour. */
const plainClick = (event: ReactMouseEvent) => !(event.button !== 0 || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey);

/**
 * DESIGN-01 (14.12.2026): the signed-in person's menu at the end of the top bar. The trigger shows the avatar and the name;
 * the panel holds My account, the help centre, appearance, and sign out.
 * A disclosure, not an ARIA menu: Tab moves through it, Escape closes it.
 * Presentation only: it grants nothing and hides no page.
 */
export function UserMenu({ session, language, onNavigate, helpHref, guardSignOut }: {
  session: Session; language: AppLocale; onNavigate: (href: string) => void; helpHref?: string
  /** The page's unsaved-draft guard; sign-out runs only after it allows leaving. */
  guardSignOut?: (signOut: () => void) => void
}) {
  const [open, setOpen] = useState(false);
  const [failed, setFailed] = useState(false);
  const root = useRef<HTMLDivElement>(null), trigger = useRef<HTMLButtonElement>(null);
  const panelId = useId();
  useEffect(() => {
    if (!open) return;
    const outside = (event: MouseEvent) => {
      const target = event.target as Node;
      // The theme builder dialog opens in a portal from the appearance controls; using it keeps the menu open.
      if (root.current && !root.current.contains(target) && !(target instanceof Element && target.closest('.theme-builder, .theme-builder-backdrop'))) setOpen(false);
    };
    document.addEventListener('mousedown', outside);
    return () => document.removeEventListener('mousedown', outside);
  }, [open]);
  const identity = session as IdentitySession;
  const name = identity.displayName ?? session.tenantName ?? localizedText(language, 'pairs.m_bdd972f1b143ec8b');
  const sub = identity.displayName && session.tenantName ? session.tenantName : null;
  const go = (href: string) => (event: ReactMouseEvent<HTMLAnchorElement>) => { if (!plainClick(event)) return; event.preventDefault(); setOpen(false); onNavigate(href); };
  return <div ref={root} className="user-menu" data-open={open || undefined} onKeyDown={event => {
    if (event.key === 'Escape' && open && !event.defaultPrevented && !(event.target instanceof Element && event.target.closest('details[open]'))) {
      event.preventDefault(); setOpen(false); trigger.current?.focus();
    }
  }}>
    <button ref={trigger} type="button" className="user-menu__trigger" aria-expanded={open} aria-controls={panelId} onClick={() => setOpen(value => !value)}>
      <AccountAvatar session={identity} language={language}/>
      <span className="user-menu__name">{name}</span>
      <ChevronDown aria-hidden="true" className="user-menu__chevron"/>
    </button>
    <div className="user-menu__panel" id={panelId} hidden={!open}>
      <div className="user-menu__who"><strong>{name}</strong>{sub && <span>{sub}</span>}</div>
      <a className="user-menu__item enterprise-account-link" href="/app/account" data-testid="enterprise-account-link" onClick={go('/app/account')}>
        <UserCog aria-hidden="true"/>{localizedText(language, 'pairs.m_1d0c1a0000000001')}</a>
      {helpHref && <a className="user-menu__item" href={helpHref} onClick={go(helpHref)}><BookOpen aria-hidden="true"/>{helpCenterCopy[language].title}</a>}
      <div className="user-menu__section"><AppearanceControls language={language}/></div>
      <div className="user-menu__separator" role="presentation"/>
      <button type="button" className="user-menu__item enterprise-signout" onClick={() => { const signOut = () => { if (!submitSignOut(session.csrfToken)) setFailed(true); }; if (guardSignOut) guardSignOut(signOut); else signOut(); }}>
        <LogOut aria-hidden="true"/>{signOutCopy[language].signout}</button>
      {failed && <span role="alert" className="sr-only">{signOutCopy[language].signoutFailed}</span>}
    </div>
  </div>;
}
