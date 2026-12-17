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

  constructor(status: number, message?: string) {
    super(message ?? `HTTP ${status}`)
    this.status = status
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

/** Gọi API: tự带上 access token, tự refresh (cookie) khi 401 rồi thử lại 1 lần. */
export async function api<T>(path: string, options: RequestInit = {}): Promise<T> {
  const doFetch = () =>
    fetch(path, {
      ...options,
      credentials: 'include',
      headers: {
        'Content-Type': 'application/json',
        ...(accessToken ? { Authorization: `Bearer ${accessToken}` } : {}),
        ...options.headers,
      },
    })

  let res = await doFetch()
  if (res.status === 401 && (await tryRefresh())) {
    res = await doFetch()
  }

  if (!res.ok) {
    throw new ApiError(res.status)
  }
  if (res.status === 204) return undefined as T
  return (await res.json()) as T
}
