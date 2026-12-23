// Test-only credentials are generated per call at run time and never stored in the repository. The value is long enough for
// the default identity policy (12+ characters, upper, lower, digit, symbol); its random part is hexadecimal only.
export const syntheticSecret = () => 'Run-' + crypto.randomUUID().replaceAll('-', '') + '-Q7'
