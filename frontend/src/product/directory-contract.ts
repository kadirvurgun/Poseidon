import type { components } from '../generated/api'

// USER-ADMIN-02: invitationSession marks an invitation-only sign-in (no membership); absent is treated as false.
export type Session = Omit<components['schemas']['SessionDto'], 'invitationSession'> & { invitationSession?: boolean }
export type Company = components['schemas']['CompanyDto']
// B1: a vessel's registry status (MD-01). A Retired vessel stays listed (history, filters) but takes no new operational record.
export const vesselStatuses = ['Active', 'Retired'] as const
export type VesselStatus = typeof vesselStatuses[number]
export const isVesselStatus = (value: unknown): value is VesselStatus => value === 'Active' || value === 'Retired'
export type Vessel = Omit<components['schemas']['VesselDto'], 'kind' | 'status'> & { kind: 'Ship' | 'Tug'; status: VesselStatus }
export type Page<T> = Omit<components['schemas']['PageDtoOfCompanyDto'], 'items'> & { items: T[] }
export type DirectoryRecord = Company | Vessel
export type CompanyCommand = components['schemas']['CompanyCreateCommand'] | components['schemas']['CompanyUpdateCommand']
export type VesselCommand = components['schemas']['VesselCreateCommand'] | components['schemas']['VesselUpdateCommand']
export type VesselCreateCommand = components['schemas']['VesselCreateCommand']
