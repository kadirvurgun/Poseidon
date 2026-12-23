import { defectCodeLabel } from './defect-fields'
import { factValue } from './RecordReferences'
// A code by its word, a day or an instant in the form of the language, a typed text as it was written.
export const defectValue = (key: string, value: string, en: boolean) => key === 'criticality' || key === 'lifecycle_stage' ? defectCodeLabel(value, en) : factValue(key, value)
