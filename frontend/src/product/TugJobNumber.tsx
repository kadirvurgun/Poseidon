// PO6-C (PO UAT 23.12.2026, tug-job-board/intake/operation-history): a long job number no longer overflows its grid cell.
// It is cut with an ellipsis on screen; the whole number stays the text of the element (search, copy, screen readers) and its title.
import './tug.css'

export function JobNumber({ value }: { value: string }) {
  return <span className="tug-job-number" title={value}>{value}</span>
}
