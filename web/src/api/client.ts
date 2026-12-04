/**
 * Client of the contract in docs/api/openapi.yaml. One error envelope, one place that
 * reads it, and no screenshot-friendly generic message: the code and the correlation id
 * travel to the screen because they are what a support call needs.
 */

export interface ApiErrorBody {
  code: string
  message: string
  field?: string
  correlationId: string
}

export class ApiFailure extends Error {
  readonly code: string
  readonly correlationId: string
  readonly field?: string
  readonly retryAfterSeconds?: number

  constructor(body: ApiErrorBody, retryAfterSeconds?: number) {
    super(body.message)
    this.name = 'ApiFailure'
    this.code = body.code
    this.correlationId = body.correlationId
    this.field = body.field
    this.retryAfterSeconds = retryAfterSeconds
  }
}

interface RequestOptions {
  method?: string
  body?: unknown
  token?: string | null
}

export async function apiRequest<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const isForm = typeof FormData !== 'undefined' && options.body instanceof FormData
  const headers: Record<string, string> = {}
  if (options.body !== undefined && !isForm) {
    headers['Content-Type'] = 'application/json'
  }
  if (options.token) {
    headers.Authorization = `Bearer ${options.token}`
  }

  let response: Response
  try {
    response = await fetch(`/api/v1${path}`, {
      method: options.method ?? 'GET',
      headers,
      body: options.body === undefined ? undefined : isForm ? (options.body as FormData) : JSON.stringify(options.body),
    })
  } catch {
    // The network failed before the API could answer: there is no code and no correlation
    // id, and inventing one would be worse than saying the server did not answer.
    throw new ApiFailure({ code: 'NETWORK_UNREACHABLE', message: 'Sin conexión con el servidor.', correlationId: '' })
  }

  if (response.status === 204) {
    return undefined as T
  }

  const payload = (await response.json().catch(() => null)) as unknown

  if (!response.ok) {
    const body = payload as ApiErrorBody | null
    const retryAfter = Number.parseInt(response.headers.get('Retry-After') ?? '', 10)
    throw new ApiFailure(
      body ?? { code: 'UNEXPECTED_RESPONSE', message: response.statusText, correlationId: '' },
      Number.isFinite(retryAfter) ? retryAfter : undefined,
    )
  }

  return payload as T
}
