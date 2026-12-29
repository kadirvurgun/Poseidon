import { purgeQualificationRecovery } from './use-qualification-recovery';
import { rememberSessionHint } from './session-hint';
import { forgetOfflineReader } from './offline-reader-binding';
import { forgetRiskOutboxBinding } from './risk-outbox-binding';
import { forgetCopilotChats } from './copilot-chat-store';
import { purgeAssuranceQueues } from './assurance-api';

/**
 * Where the browser may go after sign-out: the app itself, or the identity provider's https end-session address that the
 * server built (RP-initiated logout). Anything else (another scheme, a protocol-relative or malformed address) is refused.
 */
export function signOutTarget(next: unknown): string | null {
    if (typeof next !== 'string' || next.length === 0 || next.length > 4096) return null;
    if (next === '/app') return next;
    try {
        const url = new URL(next);
        return url.protocol === 'https:' && !url.username && !url.password ? url.href : null;
    }
    catch {
        return null;
    }
}

/** The one navigation of sign-out; an object so tests can observe it (jsdom has no navigation). */
export const signOutNavigation = { assign: (url: string) => window.location.assign(url) };

// Ends the BFF session with a same-origin fetch (CSRF header), then navigates to the address the API names: /app, or the
// identity provider's end-session endpoint. SEC-HARDENING-20261225 QA M1: a form POST that the API redirects to the IdP is
// blocked by the strict CSP form-action 'self'; a top-level navigation (location.assign) is not governed by form-action.
// Resolves false when the server did not end the session or named no usable address (the caller shows an error).
export async function submitSignOut(csrfToken: string): Promise<boolean> {
    // Sign-out ends the owner's session, so no per-tab private command envelope survives it.
    purgeQualificationRecovery(null);
    // The next page load must check the session again before rendering anything.
    rememberSessionHint(false);
    // An offline read copy bound to this user must not open for the next user of the same tab.
    forgetOfflineReader();
    // Waiting risk commands are never offered to the next person of this terminal (QA OFF-06 #6).
    forgetRiskOutboxBinding();
    // A Copilot conversation can quote company records: it ends with the session (QA PR #82).
    forgetCopilotChats();
    // Offline evidence captures of this person are never replayed under the next person's session (hardening FE-02).
    purgeAssuranceQueues();
    let target: string | null;
    try {
        const response = await fetch('/api/v1/auth/logout', {
            method: 'POST', credentials: 'same-origin', redirect: 'error',
            headers: { Accept: 'application/json', 'X-CSRF-TOKEN': csrfToken },
        });
        if (!response.ok) return false;
        const body: unknown = await response.json();
        target = signOutTarget(typeof body === 'object' && body !== null ? (body as { next?: unknown }).next : null);
    }
    catch {
        return false;
    }
    if (!target) return false;
    try {
        signOutNavigation.assign(target);
        return true;
    }
    catch {
        return false;
    }
}
