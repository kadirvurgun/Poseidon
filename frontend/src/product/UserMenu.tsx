import { useEffect, useId, useRef, useState, type MouseEvent as ReactMouseEvent, type ReactNode } from 'react';
import { BookOpen, Building2, ChevronDown, LogOut, UserCog } from 'lucide-react';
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
 * DESIGN-03 (PO 15.12.2026, "kim oturum açmış belli değil"): the name of the signed-in PERSON: the saved display name, else the
 * caller's own sign-in name from the session (an e-mail login shows its local part). Never the tenant: the organisation is a
 * separate, secondary line of the menu. Null when the server named nobody (the menu then says "Signed-in user").
 */
export function signedInName(session: Session): string | null {
  const display = (session as IdentitySession).displayName?.trim();
  if (display) return display;
  const account = session.accountName?.trim();
  if (!account) return null;
  const at = account.indexOf('@');
  return at > 0 ? account.slice(0, at) : account;
}

/**
 * DESIGN-01 (14.12.2026): the signed-in person's menu at the end of the top bar. The trigger shows the avatar and the name;
 * the panel holds My account, the help centre, appearance, and sign out.
 * A disclosure, not an ARIA menu: Tab moves through it, Escape closes it.
 * Presentation only: it grants nothing and hides no page.
 */
export function UserMenu({ session, language, onNavigate, helpHref, guardSignOut, workView, tools }: {
  session: Session; language: AppLocale; onNavigate: (href: string) => void; helpHref?: string
  /** The page's unsaved-draft guard; sign-out runs only after it allows leaving. */
  guardSignOut?: (signOut: () => void) => void
  /** DESIGN-04: the role view (menu lens) selector, formerly at the top of the sidebar; it renders nothing for one choice. */
  workView?: ReactNode
  /** Phones only: the page tools that have no room in the one-row top bar (page guide, Copilot, language). `close` closes the menu. */
  tools?: (close: () => void) => ReactNode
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
  const person = signedInName(session);
  const name = person ?? localizedText(language, 'pairs.m_d3e5000000000001');
  // The full sign-in name under the person's name when the top line shows something else (display name or local part).
  const account = session.accountName?.trim() && session.accountName.trim() !== name ? session.accountName.trim() : null;
  const go = (href: string) => (event: ReactMouseEvent<HTMLAnchorElement>) => { if (!plainClick(event)) return; event.preventDefault(); setOpen(false); onNavigate(href); };
  return <div ref={root} className="user-menu" data-open={open || undefined} onKeyDown={event => {
    if (event.key === 'Escape' && open && !event.defaultPrevented && !(event.target instanceof Element && event.target.closest('details[open]'))) {
      event.preventDefault(); setOpen(false); trigger.current?.focus();
    }
  }}>
    <button ref={trigger} type="button" className="user-menu__trigger" aria-expanded={open} aria-controls={panelId} onClick={() => setOpen(value => !value)}>
      <AccountAvatar session={identity} language={language} name={person}/>
      <span className="user-menu__name" data-testid="user-menu-name">{name}</span>
      <ChevronDown aria-hidden="true" className="user-menu__chevron"/>
    </button>
    <div className="user-menu__panel" id={panelId} hidden={!open}>
      <div className="user-menu__who" data-testid="user-menu-who">
        <AccountAvatar session={identity} language={language} name={person}/>
        <div className="user-menu__who-text"><strong>{name}</strong>{account && <span className="user-menu__account">{account}</span>}
          {session.tenantName && <span className="user-menu__tenant"><Building2 aria-hidden="true"/>{session.tenantName}</span>}</div>
      </div>
      <a className="user-menu__item enterprise-account-link" href="/app/account" data-testid="enterprise-account-link" onClick={go('/app/account')}>
        <UserCog aria-hidden="true"/>{localizedText(language, 'pairs.m_1d0c1a0000000001')}</a>
      {helpHref && <a className="user-menu__item" href={helpHref} onClick={go(helpHref)}><BookOpen aria-hidden="true"/>{helpCenterCopy[language].title}</a>}
      {tools?.(() => setOpen(false))}
      {workView}
      <div className="user-menu__section"><AppearanceControls language={language}/></div>
      <div className="user-menu__separator" role="presentation"/>
      <button type="button" className="user-menu__item enterprise-signout" onClick={() => { const signOut = () => { setFailed(false); void submitSignOut(session.csrfToken).then(ok => { if (!ok) setFailed(true); }); }; if (guardSignOut) guardSignOut(signOut); else signOut(); }}>
        <LogOut aria-hidden="true"/>{signOutCopy[language].signout}</button>
      {failed && <span role="alert" className="sr-only">{signOutCopy[language].signoutFailed}</span>}
    </div>
  </div>;
}
