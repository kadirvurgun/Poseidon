// UAT3 B-12 (PO UAT 07.12.2026): an exported CSV carries the same localized column names the screen shows, not the
// technical keys (vesselCode, imo, flag). Only the header row changes; the data rows stay exactly as the server wrote them.

/** The cells of one CSV line (RFC 4180 quoting). */
export function csvCells(line: string): string[] {
  const cells: string[] = []
  let cell = '', quoted = false
  for (let i = 0; i < line.length; i++) {
    const ch = line[i]
    if (quoted) {
      if (ch === '"' && line[i + 1] === '"') { cell += '"'; i++ }
      else if (ch === '"') quoted = false
      else cell += ch
    } else if (ch === '"') quoted = true
    else if (ch === ',') { cells.push(cell); cell = '' }
    else cell += ch
  }
  cells.push(cell)
  return cells
}
/** A quoted CSV cell; a leading formula character is neutralised as on the server (StandardReports.CsvCell). */
export function csvCell(value: string): string {
  const text = /^[=+\-@]/.test(value) || value.length > 0 && value.charCodeAt(0) < 32 ? "'" + value : value
  return '"' + text.replace(/"/g, '""') + '"'
}
/** The same text with its header row put through `label`; a UTF-8 byte order mark is kept for spreadsheet programs. */
export function localizeCsvHeaderText(text: string, label: (column: string) => string): string {
  const body = text.startsWith('\uFEFF') ? text.slice(1) : text
  const end = body.search(/\r?\n/)
  const header = end < 0 ? body : body.slice(0, end), rest = end < 0 ? '' : body.slice(end)
  if (!header) return '\uFEFF' + body
  return '\uFEFF' + csvCells(header).map(column => csvCell(label(column))).join(',') + rest
}
export async function localizeCsvHeader(blob: Blob, label: (column: string) => string): Promise<Blob> {
  return new Blob([localizeCsvHeaderText(await blob.text(), label)], { type: 'text/csv;charset=utf-8' })
}
