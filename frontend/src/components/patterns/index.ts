// DESIGN-D2-20261206: shared record patterns (KayitListe, KayitForm, Durumlar, EkranKaliplari).
export { DataTable, DataTableBulkBar, type FilterChip, type SavedViewOption } from './DataTable'
export { RecordForm, RecordFormActions, FormActionBar, RecordFormSection, RecordSummaryPanel, useFailureCount, useFormAttempt, fixFieldsText, FieldError, fieldErrorItems, fieldErrorText, invalidProps,
  type CheckItem, type FieldErrors, type RecordFormProblem, type StatusTone } from './RecordForm'
export { RecordFacts, type FieldSize, type RecordFact, type RecordFactGroup } from './RecordFacts'
export { StepProgress, linearSteps, type ProgressStep, type StepState } from './StepProgress'
export { RecordTypeTile, type RecordKind, type RecordTileTone } from './RecordTypeTile'
export { SegmentedControl, type SegmentedOption } from './SegmentedControl'
export { UndoToast, useUndoToast, undoDurationMs } from './UndoToast'
export { patternText, usePatternText } from './text'
export { EntityGrid, applyGridQuery, gridCsv, readGridQuery, writeGridQuery, useGridQueryState, defaultGridQuery, gridPageSizes,
  type GridColumn, type GridCommand, type GridCommandKind, type GridFilter, type GridQuery, type GridValue } from './EntityGrid'
export { DefinitionGrid, DefinitionPanel, DefinitionFacts, FourEyesNote, FormField, fieldProps, ConfirmAction, DeleteRecord, useSuccessToast, matchesSearch,
  type DefinitionColumn, type DefinitionCategory } from './DefinitionGrid'
export { Popover } from './Popover'
export { AboutNote } from './AboutNote'
export { firstSentence, afterFirstSentence } from './sentence'
