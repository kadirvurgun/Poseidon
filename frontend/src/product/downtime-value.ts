import { downtimeCodeLabel } from './downtime-fields';
import { factValue } from './RecordReferences';
// One readable word for a recorded value of a downtime draft, in the form, the record and its history.
export const downtimeValue = (key: string, value: string, en: boolean) => key === 'downtime_type' || key === 'loss_of_hire_flag' ? downtimeCodeLabel(value, en) : factValue(key, value);
