import type {
  AuditEntry,
  DashboardMetrics,
  EvaluateTransactionPayload,
  FraudRule,
  SystemHealth,
  TransactionItem,
} from './types'

const API_BASE = import.meta.env.VITE_API_URL ?? ''

async function request<T>(path: string, options: RequestInit = {}, token?: string | null): Promise<T> {
  const headers = new Headers(options.headers)
  if (!headers.has('Content-Type') && options.body) {
    headers.set('Content-Type', 'application/json')
  }
  if (token) {
    headers.set('Authorization', `Bearer ${token}`)
  }

  const res = await fetch(`${API_BASE}${path}`, { ...options, headers })
  if (!res.ok) {
    const text = await res.text()
    throw new Error(text || `HTTP ${res.status}`)
  }
  return res.json() as Promise<T>
}

export const api = {
  getHealth: () => request<SystemHealth>('/api/system/health'),
  getMetrics: () => request<DashboardMetrics>('/api/transactions/metrics'),
  getTransactions: (params?: { riskLevel?: string; decision?: string; search?: string }) => {
    const qs = new URLSearchParams()
    if (params?.riskLevel && params.riskLevel !== 'ALL') qs.set('riskLevel', params.riskLevel)
    if (params?.decision && params.decision !== 'ALL') qs.set('decision', params.decision)
    if (params?.search) qs.set('search', params.search)
    const suffix = qs.toString() ? `?${qs.toString()}` : ''
    return request<TransactionItem[]>(`/api/transactions${suffix}`)
  },
  getAuditTrail: (id: string) => request<AuditEntry[]>(`/api/transactions/${id}/audit`),
  evaluateTransaction: (payload: EvaluateTransactionPayload) =>
    request<TransactionItem>('/api/transactions/evaluate', {
      method: 'POST',
      body: JSON.stringify(payload),
    }),
  reviewTransaction: (id: string, decision: 'APPROVE' | 'BLOCK', notes: string, token: string) =>
    request<TransactionItem>(
      `/api/transactions/${id}/review`,
      {
        method: 'POST',
        body: JSON.stringify({ decision, notes }),
      },
      token
    ),
  getRules: () => request<FraudRule[]>('/api/rules'),
  updateRule: (
    id: string,
    payload: { isEnabled: boolean; threshold: number; riskBoost: number; forceBlock: boolean },
    token: string
  ) =>
    request<FraudRule>(
      `/api/rules/${id}`,
      {
        method: 'PUT',
        body: JSON.stringify(payload),
      },
      token
    ),
  getSimulatorStatus: () => request<{ isRunning: boolean; mode: string }>('/api/simulator/status'),
  toggleSimulator: (running?: boolean, mode?: string) => {
    const qs = new URLSearchParams()
    if (running !== undefined) qs.set('running', String(running))
    if (mode) qs.set('mode', mode)
    return request<{ isRunning: boolean; mode: string }>(`/api/simulator/toggle?${qs.toString()}`, {
      method: 'POST',
    })
  },
  triggerBurst: (pattern: string, count = 6) =>
    request<{ count: number; items: TransactionItem[] }>('/api/simulator/burst', {
      method: 'POST',
      body: JSON.stringify({ pattern, count }),
    }),
  login: (username: string, password: string) =>
    request<{ token: string; username: string; role: string; expiresAt: string }>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ username, password }),
    }),
}
