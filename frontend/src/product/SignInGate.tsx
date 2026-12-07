import { useEffect, useState, type ReactNode } from 'react';
import { Anchor, BookOpen, FileCheck2, LogIn, ShieldCheck, Ship } from 'lucide-react';
import { LanguageSelector } from '../components/LanguageSelector';
import { Button } from '../components/ui/button';
import { useAppLanguage } from '../i18n';
import { localizedCopy } from '../i18n/messages';
import { AppearanceControls } from '../theme/AppearanceControls';
import { session as readSession } from './api';
import './sign-in.css';
import { PoseidonMark } from './PoseidonMark';

const copy = localizedCopy('SignIn_tsx_copy');
// Pages that must stay reachable without a session (invitation acceptance, help).
const PUBLIC_PATHS = /^\/app\/(accept-invitation|help)(?:\/|$)/;

export function signInHref(path = window.location.pathname) {
    const target = path === '/app' || path.startsWith('/app/') ? path : '/app';
    return `/api/v1/auth/login?returnUrl=${encodeURIComponent(target)}`;
}

type GateState = 'checking' | 'signed-out' | 'open';

// PO 06.12: a signed-out visitor goes straight to the identity provider's sign-in form (one sign-in screen,
// not a welcome page plus the provider form). The welcome screen stays only as a fallback: after a failed or
// rate-limited sign-in (?auth=...) and when an automatic redirect already happened moments ago (loop guard).
const REDIRECT_MARK = 'poseidon.signin-gate.redirected';
const REDIRECT_GUARD_MS = 60_000;
export const signInNavigation = { go: (href: string) => window.location.assign(href) };
function mayRedirectToSignIn() {
    if (new URLSearchParams(window.location.search).has('auth'))
        return false;
    try {
        const last = Number(sessionStorage.getItem(REDIRECT_MARK) ?? 0);
        if (Date.now() - last < REDIRECT_GUARD_MS)
            return false;
        sessionStorage.setItem(REDIRECT_MARK, String(Date.now()));
        return true;
    } catch { return false; }
}

// Per-tab hint that this tab already saw a signed-in session. It only decides whether a page may
// render before the background check answers (no sign-in flash between menu page loads); it never
// grants anything: the check still runs and an explicit signed-out answer still shows sign-in.
const SESSION_HINT = 'poseidon.signin-gate.session';
function readSessionHint() {
    try { return sessionStorage.getItem(SESSION_HINT) === '1'; } catch { return false; }
}
export function rememberSessionHint(signedIn: boolean) {
    try {
        if (signedIn) { sessionStorage.setItem(SESSION_HINT, '1'); sessionStorage.removeItem(REDIRECT_MARK); }
        else sessionStorage.removeItem(SESSION_HINT);
    } catch { /* storage unavailable: every page load just shows the short check */ }
}

// A signed-out visitor sees one full-page sign-in screen instead of an empty workspace shell.
// Presentation only: every API still enforces authentication. Unknown/offline/error states
// open the page so offline work and the pages' own error handling keep working.
export function SignInGate({ children }: { children: ReactNode }) {
    const [verify] = useState(() => !PUBLIC_PATHS.test(window.location.pathname) && navigator.onLine);
    const [state, setState] = useState<GateState>(() => !verify || readSessionHint() ? 'open' : 'checking');
    useEffect(() => {
        if (!verify)
            return;
        let live = true;
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), 8000);
        readSession(controller.signal)
            // Only an explicit signed-out answer shows the sign-in screen; anything unexpected opens the page.
            .then(s => {
                if (!live)
                    return;
                const signedOut = s?.authenticated === false && s.setupRequired !== true && s.invitationSession !== true;
                rememberSessionHint(s?.authenticated === true);
                if (signedOut && mayRedirectToSignIn()) {
                    // Keep the neutral wait on screen while the browser leaves for the provider's form.
                    setState('checking');
                    signInNavigation.go(signInHref());
                    return;
                }
                setState(signedOut ? 'signed-out' : 'open');
            })
            .catch(() => { if (live) setState(current => current === 'checking' ? 'open' : current); })
            .finally(() => clearTimeout(timer));
        return () => { live = false; clearTimeout(timer); controller.abort(); };
    }, [verify]);
    if (state === 'open')
        return <>{children}</>;
    if (state === 'checking')
        return <SessionCheck/>;
    return <SignInScreen/>;
}

// First load of a tab: a quiet neutral wait, never the sign-in hero (it would flash for signed-in users).
function SessionCheck() {
    const [language] = useAppLanguage();
    return <div className="signin-wait" role="status"><span className="signin-spinner" aria-hidden="true"/><span className="sr-only">{copy[language].checking}</span></div>;
}

export function SignInScreen() {
    const [language, setLanguage] = useAppLanguage();
    const t = copy[language];
    const auth = new URLSearchParams(window.location.search).get('auth');
    useEffect(() => { document.title = `POSEIDON · ${t.signin}`; }, [t]);
    const points: [typeof Ship, string][] = [[Ship, t.pointOps], [FileCheck2, t.pointCompliance], [ShieldCheck, t.pointAccess]];
    return <div className="signin-page" data-state="signed-out">
      <section className="signin-hero">
        <div className="signin-brand">
          <span className="signin-mark" aria-hidden="true"><PoseidonMark/></span>
          <span><strong>POSEIDON</strong><small>{t.eyebrow}</small></span>
        </div>
        <div className="signin-hero-body">
          <p className="signin-headline">{t.headline}</p>
          <ul>{points.map(([Icon, label]) => <li key={label}><span aria-hidden="true"><Icon/></span>{label}</li>)}</ul>
        </div>
        {/* DESIGN-SHELL-20261205 (Giris): decorative chart contours and a dashed passage line; no data. */}
        <svg className="signin-sea" viewBox="0 0 640 880" preserveAspectRatio="xMidYMid slice" aria-hidden="true">
          <g className="signin-contours">
            <path d="M-40 520 C 80 470, 200 600, 330 560 S 560 450, 700 500"/>
            <path d="M-40 575 C 90 525, 210 650, 340 615 S 560 510, 700 560"/>
            <path d="M-40 630 C 100 585, 220 700, 350 670 S 570 570, 700 620"/>
            <path d="M-40 690 C 110 650, 230 755, 360 725 S 580 635, 700 685"/>
            <path d="M-40 755 C 120 720, 240 810, 370 785 S 590 705, 700 750"/>
            <path d="M420 130 C 480 100, 560 120, 590 170 S 560 270, 480 260 S 380 180, 420 130 Z"/>
            <path d="M440 150 C 485 128, 545 142, 565 178 S 545 240, 485 234 S 410 185, 440 150 Z"/>
          </g>
          <path className="signin-route" d="M90 820 C 180 700, 260 640, 360 600 S 520 470, 600 300"/>
          <circle className="signin-route-dot" cx="600" cy="300" r="6"/>
          <circle className="signin-route-ring" cx="600" cy="300" r="14"/>
        </svg>
      </section>
      <main className="signin-panel" id="main" tabIndex={-1}>
        <div className="signin-tools"><AppearanceControls language={language}/><LanguageSelector locale={language} onChange={setLanguage}/></div>
        <div className="signin-card">
          <span className="signin-card-mark" aria-hidden="true"><Anchor/></span>
          <h1>{t.welcome}</h1>
          <p className="signin-lead">{t.lead}</p>
          {auth && <p role="alert" className="signin-alert" data-auth={auth === 'request_limit' ? 'request_limit' : 'failed'}>{auth === 'request_limit' ? t.limited : t.failed}</p>}
          <Button asChild size="lg" className="signin-button"><a href={signInHref()}><LogIn aria-hidden="true"/>{t.signin}</a></Button>
          <p className="signin-secure"><ShieldCheck aria-hidden="true"/><span>{t.secure}</span></p>
        </div>
        <footer className="signin-footer"><span>{t.footer}</span><a href="/app/help"><BookOpen aria-hidden="true"/>{t.help}</a></footer>
      </main>
    </div>;
}
