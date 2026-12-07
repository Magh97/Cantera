import { apiRequest } from './client'

export interface ContractTemplate {
  id: string
  name: string
  contractType: 'permanent' | 'temporary' | 'internship' | 'other'
  body: string
  active: boolean
  updatedAt: string
}

export function listContractTemplates(token: string): Promise<ContractTemplate[]> {
  return apiRequest<ContractTemplate[]>('/contract-templates', { token })
}

export function createContractTemplate(
  token: string,
  body: { name: string; contractType: string; body: string },
): Promise<ContractTemplate> {
  return apiRequest<ContractTemplate>('/contract-templates', { method: 'POST', body, token })
}

export function updateContractTemplate(
  token: string,
  id: string,
  body: { name: string; contractType: string; body: string; active: boolean },
): Promise<ContractTemplate> {
  return apiRequest<ContractTemplate>(`/contract-templates/${id}`, { method: 'PATCH', body, token })
}
