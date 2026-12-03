import { apiRequest } from './client'

export interface Channel {
  id: string
  key: string
  name: string
  builtin: boolean
  active: boolean
}

export interface PublicationTemplate {
  id: string
  channelId: string
  channelKey: string
  name: string
  titlePattern: string
  bodyTemplate: string
  characterLimit: number
  requiredFields: string[]
  active: boolean
  rawText: string
}

export interface DocumentType {
  id: string
  key: string
  name: string
  builtin: boolean
  active: boolean
  templateCount: number
}

export function listChannels(token: string): Promise<Channel[]> {
  return apiRequest<Channel[]>('/publication-channels', { token })
}

export function createChannel(token: string, key: string, name: string): Promise<Channel> {
  return apiRequest<Channel>('/publication-channels', { method: 'POST', body: { key, name }, token })
}

export function setChannelActive(token: string, id: string, active: boolean): Promise<Channel> {
  return apiRequest<Channel>(`/publication-channels/${id}`, { method: 'PATCH', body: { active }, token })
}

export function listPublicationTemplates(token: string): Promise<PublicationTemplate[]> {
  return apiRequest<PublicationTemplate[]>('/publication-templates', { token })
}

export interface PublicationDraft {
  channelId: string
  name: string
  titlePattern: string
  bodyTemplate: string
  characterLimit: number
  requiredFields: string[]
}

export function createPublicationTemplate(token: string, draft: PublicationDraft): Promise<PublicationTemplate> {
  return apiRequest<PublicationTemplate>('/publication-templates', { method: 'POST', body: draft, token })
}

export function updatePublicationTemplate(
  token: string,
  id: string,
  draft: PublicationDraft,
): Promise<PublicationTemplate> {
  return apiRequest<PublicationTemplate>(`/publication-templates/${id}`, { method: 'PATCH', body: draft, token })
}

export function listDocumentTypes(token: string): Promise<DocumentType[]> {
  return apiRequest<DocumentType[]>('/document-types', { token })
}

export function createDocumentType(token: string, key: string, name: string): Promise<DocumentType> {
  return apiRequest<DocumentType>('/document-types', { method: 'POST', body: { key, name }, token })
}

/** The placeholders a pattern uses, in order: `{title}` yields `title`. */
export function placeholders(pattern: string): string[] {
  const found = new Set<string>()

  for (const match of pattern.matchAll(/\{([a-zA-Z][a-zA-Z0-9_]*)\}/g)) {
    found.add(match[1])
  }

  return [...found]
}
