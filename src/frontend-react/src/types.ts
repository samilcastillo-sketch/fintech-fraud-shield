export type RiskLevel = 'LOW' | 'MEDIUM' | 'HIGH' | 'CRITICAL'
export type Decision = 'APPROVE' | 'REVIEW' | 'BLOCK'

export interface RiskFactor {
  feature: string
  label: string
  impact: number
  value: string
}

export interface TransactionItem {
  id: string
  externalTxId: string
  accountId: string
  cardholderName: string
  merchantName: string
  merchantCategory: string
  countryCode: string
  currency: string
  amount: number
  hourOfDay: number
  isInternational: boolean
  distanceFromHomeKm: number
  txVelocity1h: number
  avgAmountRatio: number
  merchantRiskScore: number
  deviceTrustScore: number
  isNewDevice: boolean
  failedAttempts24h: number
  mlRiskScore: number
  ruleRiskBoost: number
  hybridRiskScore: number
  riskLevel: RiskLevel
  decision: Decision
  reviewStatus: string
  modelVersion: string
  mlFallbackUsed: boolean
  processingMs: number
  triggeredRules: string[]
  explanations: RiskFactor[]
  reviewedBy?: string | null
  reviewNotes?: string | null
  createdAt: string
  reviewedAt?: string | null
}

export interface DashboardMetrics {
  totalTransactions: number
  approvedCount: number
  reviewPendingCount: number
  blockedCount: number
  totalVolumeUsd: number
  blockedVolumeUsd: number
  fraudRatePercent: number
  averageProcessingMs: number
  fallbackCount: number
  riskDistribution: Record<string, number>
}

export interface FraudRule {
  id: string
  code: string
  name: string
  description: string
  isEnabled: boolean
  threshold: number
  riskBoost: number
  forceBlock: boolean
  updatedAt: string
}

export interface AuditEntry {
  id: string
  transactionId: string
  action: string
  actor: string
  details: string
  timestamp: string
}

export interface SystemHealth {
  gateway: string
  timestamp: string
  mlEngine: {
    status: string
    online: boolean
    modelVersion: string
    metrics: Record<string, number>
  }
}

export interface EvaluateTransactionPayload {
  accountId: string
  cardholderName: string
  merchantName: string
  merchantCategory: string
  countryCode: string
  currency: string
  amount: number
  hourOfDay: number
  isInternational: boolean
  distanceFromHomeKm: number
  txVelocity1h: number
  avgAmountRatio: number
  merchantRiskScore: number
  deviceTrustScore: number
  isNewDevice: boolean
  failedAttempts24h: number
}
