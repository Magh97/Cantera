import { ApiFailure, apiRequest } from './client'

export interface EmployeeHistory {
  id: string
  occurredAt: string
  actorId: string | null
  actorRole: string | null
  actorName: string | null
  fromPositionId: string | null
  fromPosition: string | null
  fromUnitId: string | null
  fromUnit: string | null
  toPositionId: string | null
  toPosition: string | null
  toUnitId: string | null
  toUnit: string | null
}

export interface Employee {
  id: string
  employeeNumber: string
  fullName: string
  workEmail: string | null
  positionId: string
  unitId: string
  managerId: string | null
  hireDate: string
  status: 'active' | 'terminated'
  terminationDate: string | null
  history: EmployeeHistory[]
}

export interface ImportRow {
  line: number
  employeeNumber: string
  status: 'created' | 'updated' | 'rejected'
  code: string | null
  message: string | null
  detail: string | null
}

export interface ImportResult {
  preview: boolean
  created: number
  updated: number
  rejected: number
  rows: ImportRow[]
}

export function listEmployees(token: string, status?: 'active' | 'terminated'): Promise<Employee[]> {
  const query = status ? `?status=${status}` : ''
  return apiRequest<Employee[]>(`/employees${query}`, { token })
}

export function getEmployee(token: string, id: string): Promise<Employee> {
  return apiRequest<Employee>(`/employees/${id}`, { token })
}

/**
 * The import is the only call with a body that is not JSON. The envelope is the same, so the
 * failure path is the same: a bad header still answers with a code and a correlation id.
 */
export async function importRoster(token: string, file: File, preview: boolean): Promise<ImportResult> {
  const body = new FormData()
  body.append('file', file)

  const response = await fetch(`/api/v1/employees/import?preview=${preview}`, {
    method: 'POST',
    headers: { Authorization: `Bearer ${token}` },
    body,
  })

  const payload = await response.json().catch(() => null)

  if (!response.ok) {
    const envelope = payload as { code: string; message: string; field?: string; correlationId: string } | null
    throw new ApiFailure(
      envelope ?? { code: 'UNEXPECTED_RESPONSE', message: response.statusText, correlationId: '' },
    )
  }

  return payload as ImportResult
}


