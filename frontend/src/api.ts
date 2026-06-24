import type {
  AppSettings,
  Connection,
  Group,
  HealthResponse,
  HistoryItem,
  LaunchResult,
  MonitorDetectionResult,
  PortTestResult,
  RuntimeInfo,
  SshLaunchResult,
  UpsertConnectionRequest,
} from './types'

async function request<T>(path: string, init?: RequestInit): Promise<T> {
  const response = await fetch(path, {
    ...init,
    headers: {
      ...(init?.body ? { 'Content-Type': 'application/json' } : {}),
      ...init?.headers,
    },
  })

  if (!response.ok) {
    let error = `${response.status} ${response.statusText}`
    try {
      const body = (await response.json()) as { error?: string }
      error = body.error ?? error
    } catch {
      // Keep the HTTP status fallback.
    }
    throw new Error(error)
  }

  if (response.status === 204) {
    return undefined as T
  }

  return (await response.json()) as T
}

export const api = {
  health: () => request<HealthResponse>('/api/health'),
  runtime: () => request<RuntimeInfo>('/api/runtime'),
  listConnections: (search?: string) =>
    request<Connection[]>(`/api/connections${search ? `?search=${encodeURIComponent(search)}` : ''}`),
  createConnection: (payload: UpsertConnectionRequest) =>
    request<Connection>('/api/connections', { method: 'POST', body: JSON.stringify(payload) }),
  updateConnection: (id: string, payload: UpsertConnectionRequest) =>
    request<Connection>(`/api/connections/${id}`, { method: 'PUT', body: JSON.stringify(payload) }),
  cloneConnection: (id: string) => request<Connection>(`/api/connections/${id}/clone`, { method: 'POST' }),
  deleteConnection: (id: string) => request<void>(`/api/connections/${id}`, { method: 'DELETE' }),
  listGroups: () => request<Group[]>('/api/groups'),
  createGroup: (name: string, parentGroupId?: string | null) =>
    request<Group>('/api/groups', { method: 'POST', body: JSON.stringify({ name, parentGroupId }) }),
  updateGroup: (id: string, name: string, parentGroupId?: string | null) =>
    request<Group>(`/api/groups/${id}`, { method: 'PUT', body: JSON.stringify({ name, parentGroupId }) }),
  deleteGroup: (id: string) => request<void>(`/api/groups/${id}`, { method: 'DELETE' }),
  getSettings: () => request<AppSettings>('/api/settings'),
  updateSettings: (payload: Omit<AppSettings, 'binaryStatus'>) =>
    request<AppSettings>('/api/settings', { method: 'PUT', body: JSON.stringify(payload) }),
  detectMonitors: () => request<MonitorDetectionResult>('/api/monitors'),
  connect: (id: string, displayModeOverride?: string) =>
    request<LaunchResult>(`/api/connections/${id}/connect`, {
      method: 'POST',
      body: JSON.stringify({ displayModeOverride }),
    }),
  testPort: (id: string) => request<PortTestResult>(`/api/connections/${id}/test-port`, { method: 'POST' }),
  openSshTerminal: (id: string, port = 22) =>
    request<SshLaunchResult>(`/api/connections/${id}/ssh-terminal`, {
      method: 'POST',
      body: JSON.stringify({ port }),
    }),
  listHistory: () => request<HistoryItem[]>('/api/history'),
  listConnectionHistory: (connectionId: string) => request<HistoryItem[]>(`/api/history/${connectionId}`),
}
