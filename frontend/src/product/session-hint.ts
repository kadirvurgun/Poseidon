// Per-tab hint that this tab already saw a signed-in session. It only decides whether a page may
// render before the background check answers (no sign-in flash between menu page loads); it never
// grants anything: the check still runs and an explicit signed-out answer still shows sign-in.
const SESSION_HINT = 'poseidon.signin-gate.session';
export function readSessionHint() {
    try { return sessionStorage.getItem(SESSION_HINT) === '1'; } catch { return false; }
}
export function rememberSessionHint(signedIn: boolean) {
    try {
        if (signedIn) sessionStorage.setItem(SESSION_HINT, '1');
        else sessionStorage.removeItem(SESSION_HINT);
    } catch { /* storage unavailable: every page load just shows the short check */ }
}
