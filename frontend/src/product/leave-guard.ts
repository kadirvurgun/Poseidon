// DESIGN-06: one question before unsaved work is left, in the page (DraftConfirmation), for a form whose screen has no guard of its own.
// The form calls useLeaveGuard(dirty) of use-leave-guard.tsx and renders what it returns. navigateTo (menu, links) and useAnalyticsLocation ask by themselves;
// a screen with its own pushState wraps that step in leaveThen(...). Back and Forward are asked too. Nothing is stored or sent here.
export type LeaveGuard = { dirty: () => boolean; ask: (action: () => void) => void; release: () => void; place: () => { href: string; state: unknown } }
export const guards = new Set<LeaveGuard>()

/** Runs the step at once when nothing unsaved is open; otherwise the form asks first and "Discard" runs it. */
export function leaveThen(action: () => void) {
  for (const guard of guards) if (guard.dirty()) { guard.ask(action); return }
  action()
}
// Back and Forward: the address of the form comes back first, then the form asks. Window listeners of popstate run in the order they were added
// (a capture flag changes nothing there), so this one is added when the app loads, before the listener of any screen.
window.addEventListener('popstate', event => {
  for (const guard of guards) if (guard.dirty()) {
    const { href, state } = guard.place()
    if (window.location.href === href) return
    event.stopImmediatePropagation()
    window.history.pushState(state, '', href)
    guard.ask(() => window.history.back())
    return
  }
})
/** A confirmed save is no loss: the form lets go before the screen moves on. */
export const releaseLeaveGuards = () => guards.forEach(guard => guard.release())
