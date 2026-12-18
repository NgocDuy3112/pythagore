export interface MeResponse {
  id: string
  userName: string
  displayName: string | null
  roles: string[]
}

export interface AuthResponse {
  accessToken: string
  expiresIn: number
}

let accessToken: string | null = null

export function setAccessToken(token: string | null): void {
  accessToken = token
}

export class ApiError extends Error {
  readonly status: number
  readonly serverMessage?: string

  constructor(status: number, serverMessage?: string) {
    super(serverMessage ?? `HTTP ${status}`)
    this.status = status
    this.serverMessage = serverMessage
  }
}

async function tryRefresh(): Promise<boolean> {
  try {
    const res = await fetch('/api/auth/refresh', { method: 'POST', credentials: 'include' })
    if (!res.ok) return false
    const data = (await res.json()) as AuthResponse
    accessToken = data.accessToken
    return true
  } catch {
    return false
  }
}

async function authenticatedFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const isForm = init.body instanceof FormData
  const doFetch = () =>
    fetch(path, {
      ...init,
      credentials: 'include',
      headers: {
        ...(isForm ? {} : { 'Content-Type': 'application/json' }),
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        ...init.headers,
      },
    })

  let res = await doFetch()
  if (res.status === 401 && (await tryRefresh())) {
    res = await doFetch()
  }
  return res
}

export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const res = await authenticatedFetch(path, options)

  if (!res.ok) {
    let serverMessage: string | undefined
    try {
      const body = (await res.json()) as { error?: string; title?: string; detail?: string }
      serverMessage = body?.error ?? body?.title ?? body?.detail
    } catch {
    }
    throw new ApiError(res.status, serverMessage)
  }
  if (res.status === 204) return undefined as T
  const text = await res.text()
  if (!text) return undefined as T
  return JSON.parse(text) as T
}

export async function apiBlob(path: string, options: RequestInit = {}): Promise<Blob> {
  const res = await authenticatedFetch(path, options)
  if (!res.ok) throw new ApiError(res.status)
  return res.blob()
}

export async function apiKeepalive(path: string, options: RequestInit = {}): Promise<void> {
  try {
    await authenticatedFetch(path, { ...options, keepalive: true })
  } catch {
  }
}
