import { purgeQualificationRecovery } from './use-qualification-recovery';
import { rememberSessionHint } from './session-hint';
import { forgetOfflineReader } from './offline-reader-binding';
import { forgetRiskOutboxBinding } from './risk-outbox-binding';
import { forgetCopilotChats } from './copilot-chat-store';
import { purgeAssuranceQueues } from './assurance-api';

// Ends the BFF session: a normal form POST (CSRF token in the body) so the browser follows the
// API's redirect to the identity provider's end-session endpoint and back to /app.
// Returns false when the navigation could not be started (the caller shows an error).
export function submitSignOut(csrfToken: string): boolean {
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
    // Offline evidence captures waiting in this browser are never replayed under the next person's session (hardening FE-02).
    purgeAssuranceQueues();
    const form = document.createElement('form');
    form.method = 'POST';
    form.action = '/api/v1/auth/logout';
    const input = document.createElement('input');
    input.type = 'hidden';
    input.name = '__RequestVerificationToken';
    input.value = csrfToken;
    form.append(input);
    document.body.append(form);
    try {
        form.submit();
        return true;
    }
    catch {
        form.remove();
        return false;
    }
}
