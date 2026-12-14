import { apiRequest } from './client'

export type SearchKind = 'request' | 'candidate' | 'vacancy' | 'employee'

export interface SearchHit {
  kind: SearchKind
  id: string
  title: string
  subtitle: string
}

export interface SearchResults {
  hits: SearchHit[]
}

/** The topbar search. The API refuses fewer than two characters, so the caller debounces first. */
export function search(token: string, term: string): Promise<SearchResults> {
  return apiRequest<SearchResults>(`/search?q=${encodeURIComponent(term)}`, { token })
}
