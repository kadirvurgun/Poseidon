// DESIGN-D2-20261206: shared record patterns (KayitListe, KayitForm, Durumlar, EkranKaliplari).
export { DataTable, DataTableBulkBar, useTableDensity, type Density, type FilterChip, type SavedViewOption } from './DataTable'
export { RecordForm, RecordFormActions, RecordFormSection, RecordSummaryPanel, FieldError, fieldErrorItems, fieldErrorText, invalidProps,
  type CheckItem, type FieldErrors, type RecordFormProblem, type StatusTone } from './RecordForm'
export { StepProgress, linearSteps, type ProgressStep, type StepState } from './StepProgress'
export { RecordTypeTile, type RecordKind, type RecordTileTone } from './RecordTypeTile'
export { SegmentedControl, type SegmentedOption } from './SegmentedControl'
export { UndoToast, useUndoToast, undoDurationMs } from './UndoToast'
export { patternText, usePatternText } from './text'
export { DefinitionGrid, DefinitionPanel, DefinitionFacts, FourEyesNote, FormField, fieldProps, ConfirmAction, useSuccessToast, matchesSearch,
  type DefinitionColumn, type DefinitionCategory } from './DefinitionGrid'
