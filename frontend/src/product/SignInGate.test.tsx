import { render, screen, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { changeAppLanguage } from '../i18n';
import { SignInGate, signInHref } from './SignInGate';

const json = (payload: unknown, ok = true, status = 200) => ({ ok, status, json: async () => payload, text: async () => JSON.stringify(payload), headers: new Headers() }) as Response;
const signedOut = { authenticated: false, setupRequired: false, invitationSession: false, csrfToken: 'anon-csrf' };
const options = { tenancyMode: 'SingleTenant', organizationRequired: false, passwordEnabled: true, providers: [] };
const go = (path: string) => window.history.replaceState(null, '', path);
const route = (session: unknown) => vi.fn(async (url: string) => String(url).includes('sign-in-options') ? json(options) : json(session));

describe('IDENTITY-LOCAL-01 full-page sign-in gate', () => {
  beforeEach(async () => { await changeAppLanguage('tr', false); });
  afterEach(() => { vi.unstubAllGlobals(); vi.restoreAllMocks(); sessionStorage.clear(); go('/'); });

  it('shows the built-in sign-in form in place of the page for a signed-out visitor (no identity-provider redirect)', async () => {
    go('/app/work-order-center');
    const fetchMock = route(signedOut);
    vi.stubGlobal('fetch', fetchMock);
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(await screen.findByRole('heading', { level: 1, name: 'Oturum aç' })).toBeVisible();
    expect(screen.getByLabelText('E-posta')).toBeVisible();
    expect(screen.queryByText('workspace')).toBeNull();
    expect(fetchMock).toHaveBeenCalledWith('/api/v1/auth/session', expect.objectContaining({ credentials: 'same-origin' }));
    expect(fetchMock.mock.calls.some(([url]) => String(url).includes('auth/login'))).toBe(false);
  });

  it('renders a page at once when this tab already saw a signed-in session, then still verifies it', async () => {
    go('/app/work-order-center');
    sessionStorage.setItem('poseidon.signin-gate.session', '1');
    let answer: (value: Response) => void = () => { };
    const fetchMock = vi.fn((url: string) => String(url).includes('sign-in-options') ? Promise.resolve(json(options)) : new Promise<Response>(resolve => { answer = resolve; }));
    vi.stubGlobal('fetch', fetchMock);
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(screen.getByText('workspace')).toBeVisible();
    answer(json(signedOut));
    expect(await screen.findByLabelText('E-posta')).toBeVisible();
    expect(screen.queryByText('workspace')).toBeNull();
    expect(sessionStorage.getItem('poseidon.signin-gate.session')).toBeNull();
  });

  it('remembers a verified signed-in session for the next page load in this tab', async () => {
    go('/app');
    vi.stubGlobal('fetch', route({ ...signedOut, authenticated: true }));
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(await screen.findByText('workspace')).toBeVisible();
    expect(sessionStorage.getItem('poseidon.signin-gate.session')).toBe('1');
  });

  it('never flashes the sign-in form while the session is being checked', () => {
    go('/app');
    vi.stubGlobal('fetch', vi.fn(() => new Promise(() => { })));
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(screen.getByRole('status')).toHaveTextContent('Oturum denetleniyor');
    expect(screen.queryByLabelText('E-posta')).toBeNull();
    expect(screen.queryByText('workspace')).toBeNull();
  });

  it.each([
    ['an authenticated session', () => Promise.resolve(json({ ...signedOut, authenticated: true }))],
    ['a network failure (offline work keeps working)', () => Promise.reject(new TypeError('offline'))],
    ['an HTTP error', () => Promise.resolve(json({}, false, 503))],
    ['an unexpected payload', () => Promise.resolve(json({ service: 'poseidon' }))],
  ])('opens the page for %s', async (_, result) => {
    go('/app');
    vi.stubGlobal('fetch', vi.fn(result));
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(await screen.findByText('workspace')).toBeVisible();
    expect(screen.queryByLabelText('E-posta')).toBeNull();
  });

  it.each(['/app/accept-invitation', '/app/help', '/app/sign-in', '/app/reset-password', '/app/verify-email'])('keeps %s public without a session check', path => {
    go(path);
    const fetchMock = vi.fn();
    vi.stubGlobal('fetch', fetchMock);
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(screen.getByText('workspace')).toBeVisible();
    expect(fetchMock).not.toHaveBeenCalled();
  });

  it('explains a legacy auth=request_limit return', async () => {
    go('/app?auth=request_limit');
    vi.stubGlobal('fetch', route(signedOut));
    render(<SignInGate><p>workspace</p></SignInGate>);
    await waitFor(() => expect(screen.getByRole('alert')).toHaveTextContent('Çok fazla oturum açma denemesi'));
  });

  it('shows the read-only impersonation banner over the page when the session is impersonated', async () => {
    go('/app');
    vi.stubGlobal('fetch', route({ ...signedOut, authenticated: true, displayName: 'Deniz Kaya', impersonation: { impersonatorId: 'a', expiresAt: '2026-12-10T10:30:00Z' } }));
    render(<SignInGate><p>workspace</p></SignInGate>);
    expect(await screen.findByTestId('impersonation-banner')).toHaveTextContent('Deniz Kaya olarak görüntülüyorsunuz');
    expect(screen.getByText('workspace')).toBeVisible();
  });

  it('only returns to same-site /app paths after sign-in', () => {
    expect(signInHref('/app/fleet/30000000-0000-0000-0000-000000000001')).toBe('/app/sign-in?returnUrl=%2Fapp%2Ffleet%2F30000000-0000-0000-0000-000000000001');
    expect(signInHref('/agents')).toBe('/app/sign-in');
    expect(signInHref('//evil.invalid/app')).toBe('/app/sign-in');
  });
});
