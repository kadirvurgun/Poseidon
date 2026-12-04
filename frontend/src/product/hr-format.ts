// Small HR formats shared by the leave, contract, shift and settings pages.
export const minutes = (language: string, n: number) => {
  const unit = (v: number, u: string) => new Intl.NumberFormat(language, { style: 'unit', unit: u, unitDisplay: 'short' }).format(v)
  return Math.abs(n) < 60 ? unit(n, 'minute') : `${unit(Math.trunc(n / 60), 'hour')}${n % 60 ? ' ' + unit(Math.abs(n % 60), 'minute') : ''}`
}
export const showDay = (language: string, day: string | null, open: string) => day === null ? open : new Intl.DateTimeFormat(language, { dateStyle: 'medium', timeZone: 'UTC' }).format(new Date(day))
