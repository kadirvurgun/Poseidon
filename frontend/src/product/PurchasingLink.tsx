import { usePurchasingLanguage } from './purchasing-view'

// NP-12: the way from an older screen (critical-spare stock, ERP export references, the supplier list rule) to the page that keeps the records.
const pages = { 'supplier-master': ['t_suppliers', 'i_suppliers'], 'stock-ledger': ['t_ledger', 'i_ledger'], 'purchase-orders': ['t_orders', 'i_orders'] } as const
export function PurchasingLink({ to, go }: { to: keyof typeof pages; go: (href: string) => void }) {
  const { c } = usePurchasingLanguage(), [title, intro] = pages[to], href = '/app/' + to
  return <p role="note"><a href={href} onClick={e => { e.preventDefault(); go(href) }}>{c[title]}</a>: {c[intro]}</p>
}
