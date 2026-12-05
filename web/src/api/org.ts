import { ApiFailure, apiRequest } from './client'

export interface OrgUnit {
  id: string
  code: string
  name: string
  parentId: string | null
  active: boolean
  organizationId: string | null
  kind: string
  managerEmployeeId: string | null
}

export interface OrgPosition {
  id: string
  code: string
  title: string
  unitId: string
  parentPositionId: string | null
  singleHeadcount: boolean
  active: boolean
}

export interface ChartHolder {
  id: string
  employeeNumber: string
  fullName: string
  status: 'active' | 'terminated'
}

export interface ChartPosition {
  id: string
  code: string
  title: string
  unitId: string
  parentPositionId: string | null
  singleHeadcount: boolean
  holders: ChartHolder[]
}

export interface ChartUnit {
  id: string
  code: string
  name: string
  parentId: string | null
  organizationId: string | null
  kind: string
  manager: ChartHolder | null
  positions: ChartPosition[]
  children: ChartUnit[]
}

export interface Chart {
  roots: ChartUnit[]
  totalPositions: number
  includeTerminated: boolean
}

export interface OrganizationSummary {
  id: string
  code: string
  name: string
  kind: string
  parentOrganizationId: string | null
  active: boolean
}

export interface OrganizationImportRow {
  line: number
  sheet: string
  key: string
  status: 'created' | 'updated' | 'rejected'
  code: string | null
  message: string | null
  detail: string | null
}

export interface OrganizationImportResult {
  preview: boolean
  applied: boolean
  created: number
  updated: number
  invited: number
  rejected: number
  rows: OrganizationImportRow[]
}

export function listOrganizations(token: string): Promise<OrganizationSummary[]> {
  return apiRequest<OrganizationSummary[]>('/organizations', { token })
}

/**
 * One call feeds the three modes. Asking per mode would be three chances to disagree about the
 * same company, and the count in the header has to be the count the table draws.
 */
export function loadChart(token: string, unitId?: string): Promise<Chart> {
  const query = unitId ? `?unitId=${unitId}` : ''
  return apiRequest<Chart>(`/org-chart${query}`, { token })
}

export function listUnits(token: string): Promise<OrgUnit[]> {
  return apiRequest<OrgUnit[]>('/org-units', { token })
}

export function createUnit(
  token: string,
  code: string,
  name: string,
  parentId: string | null,
  kind = 'department',
): Promise<OrgUnit> {
  return apiRequest<OrgUnit>('/org-units', { method: 'POST', body: { code, name, parentId, kind }, token })
}

export function updateUnit(
  token: string,
  id: string,
  patch: {
    kind?: string
    managerEmployeeId?: string | null
    organizationId?: string | null
  },
): Promise<OrgUnit> {
  return apiRequest<OrgUnit>(`/org-units/${id}`, { method: 'PATCH', body: patch, token })
}

export function moveUnit(token: string, id: string, parentId: string | null): Promise<OrgUnit> {
  return apiRequest<OrgUnit>(`/org-units/${id}`, { method: 'PATCH', body: { parentId }, token })
}

export function setUnitActive(token: string, id: string, active: boolean): Promise<OrgUnit> {
  return apiRequest<OrgUnit>(`/org-units/${id}`, { method: 'PATCH', body: { active }, token })
}

export function listPositions(token: string): Promise<OrgPosition[]> {
  return apiRequest<OrgPosition[]>('/positions', { token })
}

/**
 * V2-004. The workbook is one organization. The preview and the apply are the same call with a
 * different query flag; the server validates every row before writing, so a rejected file changes
 * nothing.
 */
export async function importOrganization(
  token: string,
  organizationId: string,
  file: File,
  preview: boolean,
): Promise<OrganizationImportResult> {
  const body = new FormData()
  body.append('file', file)

  const response = await fetch(
    `/api/v1/organizations/${organizationId}/import?preview=${preview}`,
    {
      method: 'POST',
      headers: { Authorization: `Bearer ${token}` },
      body,
    },
  )

  const payload = await response.json().catch(() => null)

  if (!response.ok) {
    const envelope = payload as { code: string; message: string; field?: string; correlationId: string } | null
    throw new ApiFailure(
      envelope ?? { code: 'UNEXPECTED_RESPONSE', message: response.statusText, correlationId: '' },
    )
  }

  return payload as OrganizationImportResult
}

/**
 * The unit and everything under it. Reparenting inside this set is the cycle ORG-05 refuses, and
 * the screen computes it before offering the choice: an error the person cannot cause is better
 * than one they have to read.
 */
export function withDescendants(units: OrgUnit[], id: string): Set<string> {
  const blocked = new Set<string>([id])
  let added = true

  while (added) {
    added = false

    for (const unit of units) {
      if (unit.parentId && blocked.has(unit.parentId) && !blocked.has(unit.id)) {
        blocked.add(unit.id)
        added = true
      }
    }
  }

  return blocked
}

