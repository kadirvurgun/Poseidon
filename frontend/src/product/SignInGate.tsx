import { useEffect, useState, type ReactNode } from 'react';
import { useAppLanguage } from '../i18n';
import { localizedCopy } from '../i18n/messages';
import { signInPath, type IdentitySession } from '../identity/identity-http';
import { ImpersonationBanner } from '../identity/ImpersonationBanner';
import { SignInScreen } from '../identity/SignInPage';
import { session as readSession } from './api';
import { readSessionHint, rememberSessionHint } from './session-hint';
import { reconcileOfflineReader } from './offline-reader-binding';
import './sign-in.css';

export { rememberSessionHint } from './session-hint';
export { signInNavigation, SignInScreen } from '../identity/SignInPage';

const copy = localizedCopy('SignIn_tsx_copy');
// Pages that must stay reachable without a session: the sign-in itself, the pages opened from e-mailed links and help.
const PUBLIC_PATHS = /^\/app\/(sign-in|reset-password|verify-email|accept-invitation|supplier-portal|help)(?:\/|$)/;

/** IDENTITY-LOCAL-01: the in-app sign-in address (POSEIDON is the identity provider; no redirect to an external IdP). */
export function signInHref(path = window.location.pathname) {
    return signInPath(path === '/app' || path.startsWith('/app/') ? path : '/app');
}

type GateState = 'checking' | 'signed-out' | 'open';

// A signed-out visitor sees the full-page sign-in (password, providers, MFA) in place of the page, and returns to the same
// address after signing in. Presentation only: every API still enforces authentication. Unknown/offline/error states open
// the page so offline work and the pages' own error handling keep working.
export function SignInGate({ children }: { children: ReactNode }) {
    const [verify] = useState(() => !PUBLIC_PATHS.test(window.location.pathname) && navigator.onLine);
    const [state, setState] = useState<GateState>(() => !verify || readSessionHint() ? 'open' : 'checking');
    const [session, setSession] = useState<IdentitySession | null>(null);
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
                // Another user (or signed out) in this tab: drop the previous user's offline read binding.
                void reconcileOfflineReader(s).catch(() => undefined);
                setSession(s?.authenticated === true ? s as IdentitySession : null);
                setState(signedOut ? 'signed-out' : 'open');
            })
            .catch(() => { if (live) setState(current => current === 'checking' ? 'open' : current); })
            .finally(() => clearTimeout(timer));
        return () => { live = false; clearTimeout(timer); controller.abort(); };
    }, [verify]);
    if (state === 'open')
        return <>{session?.impersonation && <ImpersonationBanner session={session}/>}{children}</>;
    if (state === 'checking')
        return <SessionCheck/>;
    return <SignInScreen returnUrl={window.location.pathname + window.location.search}/>;
}

// First load of a tab: a quiet neutral wait, never the sign-in hero (it would flash for signed-in users).
function SessionCheck() {
    const [language] = useAppLanguage();
    return <div className="signin-wait" role="status"><span className="signin-spinner" aria-hidden="true"/><span className="sr-only">{copy[language].checking}</span></div>;
}
