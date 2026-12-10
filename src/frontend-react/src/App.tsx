import { useCallback, useEffect, useMemo, useState } from 'react'
import * as signalR from '@microsoft/signalr'
import {
  Activity,
  AlertTriangle,
  CheckCircle2,
  Cpu,
  Play,
  Shield,
  ShieldAlert,
  Sliders,
  Square,
  UserCheck,
  Zap,
} from 'lucide-react'
import { api } from './api'
import type {
  AuditEntry,
  DashboardMetrics,
  EvaluateTransactionPayload,
  FraudRule,
  SystemHealth,
  TransactionItem,
} from './types'

type Tab = 'monitor' | 'tester' | 'rules'

const DEFAULT_TX: EvaluateTransactionPayload = {
  accountId: 'ACC-4821',
  cardholderName: 'Sofia Navarro',
  merchantName: 'CryptoVault Instant',
  merchantCategory: 'crypto_exchange',
  countryCode: 'RO',
  currency: 'USD',
  amount: 3450,
  hourOfDay: 2,
  isInternational: true,
  distanceFromHomeKm: 5400,
  txVelocity1h: 8,
  avgAmountRatio: 6.4,
  merchantRiskScore: 0.88,
  deviceTrustScore: 0.18,
  isNewDevice: true,
  failedAttempts24h: 4,
}

export default function App() {
  const [tab, setTab] = useState<Tab>('monitor')
  const [transactions, setTransactions] = useState<TransactionItem[]>([])
  const [selectedId, setSelectedId] = useState<string | null>(null)
  const [auditTrail, setAuditTrail] = useState<AuditEntry[]>([])
  const [metrics, setMetrics] = useState<DashboardMetrics | null>(null)
  const [health, setHealth] = useState<SystemHealth | null>(null)
  const [rules, setRules] = useState<FraudRule[]>([])
  const [simRunning, setSimRunning] = useState(false)
  const [signalrConnected, setSignalrConnected] = useState(false)

  const [riskFilter, setRiskFilter] = useState('ALL')
  const [decisionFilter, setDecisionFilter] = useState('ALL')
  const [search, setSearch] = useState('')

  const [token, setToken] = useState<string | null>(() => localStorage.getItem('fs_token'))
  const [analystName, setAnalystName] = useState<string | null>(() => localStorage.getItem('fs_user'))
  const [reviewNote, setReviewNote] = useState('')
  const [alertBanner, setAlertBanner] = useState<string | null>(null)
  const [manualTx, setManualTx] = useState<EvaluateTransactionPayload>(DEFAULT_TX)
  const [submitting, setSubmitting] = useState(false)

  const refreshAll = useCallback(async () => {
    const [txs, m, h, r, sim] = await Promise.all([
      api.getTransactions({ riskLevel: riskFilter, decision: decisionFilter, search }),
      api.getMetrics(),
      api.getHealth(),
      api.getRules(),
      api.getSimulatorStatus(),
    ])
    setTransactions(txs)
    setMetrics(m)
    setHealth(h)
    setRules(r)
    setSimRunning(sim.isRunning)
    setSelectedId((prev) => prev ?? (txs[0]?.id ?? null))
  }, [riskFilter, decisionFilter, search])

  useEffect(() => {
    refreshAll().catch(console.error)
  }, [refreshAll])

  useEffect(() => {
    if (!selectedId) {
      setAuditTrail([])
      return
    }
    api.getAuditTrail(selectedId).then(setAuditTrail).catch(console.error)
  }, [selectedId])

  useEffect(() => {
    const hubUrl = import.meta.env.VITE_API_URL
      ? `${import.meta.env.VITE_API_URL}/hubs/fraud`
      : '/hubs/fraud'

    const connection = new signalR.HubConnectionBuilder()
      .withUrl(hubUrl)
      .withAutomaticReconnect()
      .build()

    connection.on('TransactionEvaluated', (tx: TransactionItem) => {
      setTransactions((prev) => [tx, ...prev.filter((item) => item.id !== tx.id)].slice(0, 100))
      api.getMetrics().then(setMetrics).catch(console.error)
    })

    connection.on('TransactionReviewed', (tx: TransactionItem) => {
      setTransactions((prev) => prev.map((item) => (item.id === tx.id ? tx : item)))
      api.getMetrics().then(setMetrics).catch(console.error)
      if (tx.id === selectedId) {
        api.getAuditTrail(tx.id).then(setAuditTrail).catch(console.error)
      }
    })

    connection.on('AlertTriggered', (tx: TransactionItem) => {
      setAlertBanner(
        `${tx.riskLevel} ALERT: ${tx.externalTxId} · $${tx.amount.toFixed(2)} at ${tx.merchantName} (Score ${(tx.hybridRiskScore * 100).toFixed(0)}%)`
      )
      setTimeout(() => setAlertBanner(null), 5000)
    })

    connection
      .start()
      .then(() => setSignalrConnected(true))
      .catch((err) => {
        console.error('SignalR connection error:', err)
        setSignalrConnected(false)
      })

    connection.onreconnected(() => setSignalrConnected(true))
    connection.onclose(() => setSignalrConnected(false))

    return () => {
      connection.stop().catch(() => {})
    }
  }, [selectedId])

  const selectedTx = useMemo(
    () => transactions.find((t) => t.id === selectedId) ?? transactions[0] ?? null,
    [transactions, selectedId]
  )

  const handleDemoLogin = async () => {
    const res = await api.login('admin@fraudshield.local', 'FraudShield!2026')
    localStorage.setItem('fs_token', res.token)
    localStorage.setItem('fs_user', `${res.username} (${res.role})`)
    setToken(res.token)
    setAnalystName(`${res.username} (${res.role})`)
  }

  const handleLogout = () => {
    localStorage.removeItem('fs_token')
    localStorage.removeItem('fs_user')
    setToken(null)
    setAnalystName(null)
  }

  const handleToggleSimulator = async () => {
    const res = await api.toggleSimulator(!simRunning, 'mixed')
    setSimRunning(res.isRunning)
  }

  const handleBurst = async (pattern: string) => {
    await api.triggerBurst(pattern, 5)
    await refreshAll()
  }

  const handleReview = async (decision: 'APPROVE' | 'BLOCK') => {
    if (!selectedTx || !token) return
    const updated = await api.reviewTransaction(selectedTx.id, decision, reviewNote, token)
    setTransactions((prev) => prev.map((t) => (t.id === updated.id ? updated : t)))
    setReviewNote('')
    const logs = await api.getAuditTrail(updated.id)
    setAuditTrail(logs)
    const m = await api.getMetrics()
    setMetrics(m)
  }

  const handleManualSubmit = async (e: React.FormEvent) => {
    e.preventDefault()
    setSubmitting(true)
    try {
      const created = await api.evaluateTransaction(manualTx)
      setSelectedId(created.id)
      setTab('monitor')
      await refreshAll()
    } finally {
      setSubmitting(false)
    }
  }

  const handleRuleSave = async (rule: FraudRule) => {
    if (!token) return
    const updated = await api.updateRule(
      rule.id,
      {
        isEnabled: rule.isEnabled,
        threshold: rule.threshold,
        riskBoost: rule.riskBoost,
        forceBlock: rule.forceBlock,
      },
      token
    )
    setRules((prev) => prev.map((r) => (r.id === updated.id ? updated : r)))
  }

  return (
    <div className="app-shell">
      <header className="topbar">
        <div className="brand">
          <div className="brand-icon">
            <Shield size={22} />
          </div>
          <div>
            <h1>FraudShield SOC</h1>
            <p>.NET 8 Gateway · Python GBDT ML Engine · React SignalR Command Center</p>
          </div>
        </div>

        <div className="status-pills">
          <div className="pill">
            <span className={`dot ${signalrConnected ? 'online' : 'offline'}`} />
            SignalR {signalrConnected ? 'Live' : 'Reconnecting'}
          </div>
          <div className="pill">
            <Cpu size={14} />
            ML: {health?.mlEngine.online ? `${health.mlEngine.modelVersion}` : 'Fallback Mode'}
            {health?.mlEngine.metrics?.roc_auc ? ` · AUC ${health.mlEngine.metrics.roc_auc}` : ''}
          </div>
          {token ? (
            <button onClick={handleLogout} title="Sign out">
              <UserCheck size={14} />
              {analystName}
            </button>
          ) : (
            <button className="primary" onClick={handleDemoLogin}>
              <UserCheck size={14} />
              Sign In as SOC Analyst
            </button>
          )}
        </div>
      </header>

      <section className="kpi-grid">
        <div className="kpi-card">
          <div className="kpi-label">
            Total Evaluated <Activity size={15} />
          </div>
          <div className="kpi-value">{metrics?.totalTransactions ?? 0}</div>
          <div className="kpi-sub">
            Vol: ${(metrics?.totalVolumeUsd ?? 0).toLocaleString(undefined, { maximumFractionDigits: 0 })}
          </div>
        </div>

        <div className="kpi-card">
          <div className="kpi-label">
            Blocked / Prevented <ShieldAlert size={15} color="#ef4444" />
          </div>
          <div className="kpi-value" style={{ color: '#fca5a5' }}>
            {metrics?.blockedCount ?? 0}
          </div>
          <div className="kpi-sub">
            Saved: ${(metrics?.blockedVolumeUsd ?? 0).toLocaleString(undefined, { maximumFractionDigits: 0 })}
          </div>
        </div>

        <div className="kpi-card">
          <div className="kpi-label">
            Fraud Rate <AlertTriangle size={15} color="#f59e0b" />
          </div>
          <div className="kpi-value">{metrics?.fraudRatePercent ?? 0}%</div>
          <div className="kpi-sub">Pending review: {metrics?.reviewPendingCount ?? 0}</div>
        </div>

        <div className="kpi-card">
          <div className="kpi-label">
            Avg Pipeline Latency <Zap size={15} color="#38bdf8" />
          </div>
          <div className="kpi-value">{metrics?.averageProcessingMs ?? 0} ms</div>
          <div className="kpi-sub">ML fallbacks: {metrics?.fallbackCount ?? 0}</div>
        </div>
      </section>

      <section className="sim-bar">
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <strong>Live Traffic Simulator</strong>
          <span style={{ fontSize: '0.8rem', color: 'var(--muted)' }}>
            Streams synthetic transactions through .NET + Python ML in real time
          </span>
        </div>
        <div className="btn-group">
          <button className={simRunning ? 'danger' : 'primary'} onClick={handleToggleSimulator}>
            {simRunning ? <Square size={14} /> : <Play size={14} />}
            {simRunning ? 'Stop Live Stream' : 'Start Live Stream'}
          </button>
          <button onClick={() => handleBurst('normal')}>+5 Normal</button>
          <button onClick={() => handleBurst('card_testing')}>+5 Card Testing</button>
          <button onClick={() => handleBurst('impossible_travel')}>+5 Impossible Travel</button>
          <button className="danger" onClick={() => handleBurst('account_takeover')}>
            +5 Account Takeover
          </button>
        </div>
      </section>

      <nav className="tabs">
        <button className={`tab-btn ${tab === 'monitor' ? 'active' : ''}`} onClick={() => setTab('monitor')}>
          <Activity size={14} /> Live SOC Monitor
        </button>
        <button className={`tab-btn ${tab === 'tester' ? 'active' : ''}`} onClick={() => setTab('tester')}>
          <Zap size={14} /> Test Transaction
        </button>
        <button className={`tab-btn ${tab === 'rules' ? 'active' : ''}`} onClick={() => setTab('rules')}>
          <Sliders size={14} /> Rules Engine ({rules.length})
        </button>
      </nav>

      {tab === 'monitor' && (
        <div className="workspace-grid">
          <div className="panel">
            <div className="panel-header">
              <h2>Incoming Transactions</h2>
              <div className="filters">
                <input
                  type="text"
                  placeholder="Search ID, merchant, holder..."
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                />
                <select value={riskFilter} onChange={(e) => setRiskFilter(e.target.value)}>
                  <option value="ALL">All Risk Levels</option>
                  <option value="CRITICAL">CRITICAL</option>
                  <option value="HIGH">HIGH</option>
                  <option value="MEDIUM">MEDIUM</option>
                  <option value="LOW">LOW</option>
                </select>
                <select value={decisionFilter} onChange={(e) => setDecisionFilter(e.target.value)}>
                  <option value="ALL">All Decisions</option>
                  <option value="BLOCK">BLOCK</option>
                  <option value="REVIEW">REVIEW</option>
                  <option value="APPROVE">APPROVE</option>
                </select>
              </div>
            </div>

            <div className="table-wrap">
              <table>
                <thead>
                  <tr>
                    <th>Tx ID</th>
                    <th>Cardholder & Merchant</th>
                    <th>Amount</th>
                    <th>Hybrid Score</th>
                    <th>Risk</th>
                    <th>Decision</th>
                  </tr>
                </thead>
                <tbody>
                  {transactions.map((tx) => (
                    <tr
                      key={tx.id}
                      className={selectedTx?.id === tx.id ? 'selected' : ''}
                      onClick={() => setSelectedId(tx.id)}
                    >
                      <td>
                        <div style={{ fontWeight: 600 }}>{tx.externalTxId}</div>
                        <div style={{ fontSize: '0.73rem', color: 'var(--muted)' }}>
                          {tx.countryCode} · {tx.processingMs} ms
                        </div>
                      </td>
                      <td>
                        <div>{tx.cardholderName}</div>
                        <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>{tx.merchantName}</div>
                      </td>
                      <td style={{ fontWeight: 700 }}>${tx.amount.toLocaleString()}</td>
                      <td>
                        <div>{(tx.hybridRiskScore * 100).toFixed(1)}%</div>
                        <div style={{ fontSize: '0.72rem', color: 'var(--muted)' }}>
                          ML {(tx.mlRiskScore * 100).toFixed(0)}% + Rules {(tx.ruleRiskBoost * 100).toFixed(0)}%
                        </div>
                      </td>
                      <td>
                        <span className={`badge badge-${tx.riskLevel}`}>{tx.riskLevel}</span>
                      </td>
                      <td>
                        <span className={`badge badge-${tx.decision}`}>{tx.decision}</span>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>

          <div className="panel">
            <div className="panel-header">
              <h2>Risk Inspector</h2>
              {selectedTx && <span className={`badge badge-${selectedTx.riskLevel}`}>{selectedTx.riskLevel}</span>}
            </div>

            {selectedTx ? (
              <>
                <div style={{ fontSize: '0.9rem', fontWeight: 700 }}>
                  {selectedTx.externalTxId} — {selectedTx.merchantName}
                </div>
                <div style={{ fontSize: '0.78rem', color: 'var(--muted)', marginTop: 2 }}>
                  Account {selectedTx.accountId} · {selectedTx.cardholderName} · Status: {selectedTx.reviewStatus}
                </div>

                <div className="meta-grid">
                  <div className="meta-box">
                    <span>Amount / Baseline Ratio</span>
                    <strong>
                      ${selectedTx.amount.toLocaleString()} ({selectedTx.avgAmountRatio}x)
                    </strong>
                  </div>
                  <div className="meta-box">
                    <span>Velocity (1h) / Failed (24h)</span>
                    <strong>
                      {selectedTx.txVelocity1h} tx/h · {selectedTx.failedAttempts24h} failed
                    </strong>
                  </div>
                  <div className="meta-box">
                    <span>Geo Distance / Cross-Border</span>
                    <strong>
                      {selectedTx.distanceFromHomeKm} km ({selectedTx.isInternational ? selectedTx.countryCode : 'Domestic'})
                    </strong>
                  </div>
                  <div className="meta-box">
                    <span>Device Trust / New Device</span>
                    <strong>
                      {(selectedTx.deviceTrustScore * 100).toFixed(0)}% ({selectedTx.isNewDevice ? 'New' : 'Known'})
                    </strong>
                  </div>
                </div>

                <h3 style={{ fontSize: '0.85rem', margin: '14px 0 8px' }}>
                  ML + Rule Risk Explanations
                </h3>
                {selectedTx.explanations.map((exp, idx) => (
                  <div className="factor-row" key={`${exp.feature}-${idx}`}>
                    <div className="factor-label">
                      <span>{exp.label}</span>
                      <strong>{exp.value}</strong>
                    </div>
                    <div className="bar-track">
                      <div className="bar-fill" style={{ width: `${Math.min(100, exp.impact * 100)}%` }} />
                    </div>
                  </div>
                ))}

                {selectedTx.triggeredRules.length > 0 && (
                  <div style={{ marginTop: 10, fontSize: '0.8rem', color: '#fdba74' }}>
                    Triggered Rules: {selectedTx.triggeredRules.join(' · ')}
                  </div>
                )}

                <div style={{ marginTop: 16, borderTop: '1px solid var(--border)', paddingTop: 12 }}>
                  <h3 style={{ fontSize: '0.85rem', margin: '0 0 8px' }}>Analyst Decision</h3>
                  {!token ? (
                    <div style={{ fontSize: '0.8rem', color: 'var(--muted)' }}>
                      Sign in as SOC Analyst in the top bar to approve or block transactions.
                    </div>
                  ) : (
                    <>
                      <input
                        type="text"
                        placeholder="Optional investigation note..."
                        value={reviewNote}
                        onChange={(e) => setReviewNote(e.target.value)}
                        style={{ width: '100%', marginBottom: 8 }}
                      />
                      <div className="btn-group">
                        <button className="success" onClick={() => handleReview('APPROVE')}>
                          <CheckCircle2 size={14} /> Approve Transaction
                        </button>
                        <button className="danger" onClick={() => handleReview('BLOCK')}>
                          <ShieldAlert size={14} /> Confirm Block
                        </button>
                      </div>
                    </>
                  )}
                </div>

                <div style={{ marginTop: 16, borderTop: '1px solid var(--border)', paddingTop: 12 }}>
                  <h3 style={{ fontSize: '0.85rem', margin: '0 0 8px' }}>Audit Trail</h3>
                  {auditTrail.map((log) => (
                    <div
                      key={log.id}
                      style={{
                        fontSize: '0.77rem',
                        padding: '6px 0',
                        borderBottom: '1px solid rgba(30,41,59,0.7)',
                      }}
                    >
                      <strong>{log.action}</strong> by <em>{log.actor}</em>
                      <div style={{ color: 'var(--muted)' }}>{log.details}</div>
                    </div>
                  ))}
                </div>
              </>
            ) : (
              <p style={{ color: 'var(--muted)' }}>Select a transaction from the feed.</p>
            )}
          </div>
        </div>
      )}

      {tab === 'tester' && (
        <div className="panel" style={{ marginTop: 16 }}>
          <div className="panel-header">
            <h2>Manual Transaction Scorer (.NET API → Python GBDT Model)</h2>
            <div className="btn-group">
              <button
                type="button"
                onClick={() =>
                  setManualTx({
                    ...DEFAULT_TX,
                    merchantName: 'Whole Foods Market',
                    merchantCategory: 'groceries',
                    countryCode: 'US',
                    amount: 54.2,
                    hourOfDay: 14,
                    isInternational: false,
                    distanceFromHomeKm: 5,
                    txVelocity1h: 1,
                    avgAmountRatio: 1.0,
                    merchantRiskScore: 0.08,
                    deviceTrustScore: 0.96,
                    isNewDevice: false,
                    failedAttempts24h: 0,
                  })
                }
              >
                Load Legit Preset
              </button>
              <button type="button" onClick={() => setManualTx(DEFAULT_TX)}>
                Load High-Risk Preset
              </button>
            </div>
          </div>

          <form onSubmit={handleManualSubmit}>
            <div className="form-grid">
              <div className="field">
                <label>Cardholder Name</label>
                <input
                  type="text"
                  value={manualTx.cardholderName}
                  onChange={(e) => setManualTx({ ...manualTx, cardholderName: e.target.value })}
                />
              </div>
              <div className="field">
                <label>Merchant</label>
                <input
                  type="text"
                  value={manualTx.merchantName}
                  onChange={(e) => setManualTx({ ...manualTx, merchantName: e.target.value })}
                />
              </div>
              <div className="field">
                <label>Amount (USD)</label>
                <input
                  type="number"
                  step="0.01"
                  value={manualTx.amount}
                  onChange={(e) => setManualTx({ ...manualTx, amount: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>1h Velocity (tx/h)</label>
                <input
                  type="number"
                  value={manualTx.txVelocity1h}
                  onChange={(e) => setManualTx({ ...manualTx, txVelocity1h: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Distance From Home (km)</label>
                <input
                  type="number"
                  value={manualTx.distanceFromHomeKm}
                  onChange={(e) => setManualTx({ ...manualTx, distanceFromHomeKm: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Avg Spend Ratio (x)</label>
                <input
                  type="number"
                  step="0.1"
                  value={manualTx.avgAmountRatio}
                  onChange={(e) => setManualTx({ ...manualTx, avgAmountRatio: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Merchant Risk (0-1)</label>
                <input
                  type="number"
                  step="0.05"
                  min="0"
                  max="1"
                  value={manualTx.merchantRiskScore}
                  onChange={(e) => setManualTx({ ...manualTx, merchantRiskScore: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Device Trust (0-1)</label>
                <input
                  type="number"
                  step="0.05"
                  min="0"
                  max="1"
                  value={manualTx.deviceTrustScore}
                  onChange={(e) => setManualTx({ ...manualTx, deviceTrustScore: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Failed Attempts (24h)</label>
                <input
                  type="number"
                  value={manualTx.failedAttempts24h}
                  onChange={(e) => setManualTx({ ...manualTx, failedAttempts24h: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>Hour of Day (0-23)</label>
                <input
                  type="number"
                  min="0"
                  max="23"
                  value={manualTx.hourOfDay}
                  onChange={(e) => setManualTx({ ...manualTx, hourOfDay: Number(e.target.value) })}
                />
              </div>
              <div className="field">
                <label>International?</label>
                <select
                  value={String(manualTx.isInternational)}
                  onChange={(e) => setManualTx({ ...manualTx, isInternational: e.target.value === 'true' })}
                >
                  <option value="true">Yes (Cross-Border)</option>
                  <option value="false">No (Domestic)</option>
                </select>
              </div>
              <div className="field">
                <label>New Device?</label>
                <select
                  value={String(manualTx.isNewDevice)}
                  onChange={(e) => setManualTx({ ...manualTx, isNewDevice: e.target.value === 'true' })}
                >
                  <option value="true">Yes (New Device)</option>
                  <option value="false">No (Recognized)</option>
                </select>
              </div>
            </div>

            <div style={{ marginTop: 16 }}>
              <button className="primary" type="submit" disabled={submitting}>
                <Zap size={15} />
                {submitting ? 'Scoring...' : 'Evaluate Transaction Now'}
              </button>
            </div>
          </form>
        </div>
      )}

      {tab === 'rules' && (
        <div className="panel" style={{ marginTop: 16 }}>
          <div className="panel-header">
            <h2>Deterministic Fraud Rules (.NET Rules Engine)</h2>
            {!token && (
              <span style={{ fontSize: '0.8rem', color: 'var(--amber)' }}>
                Sign in as SOC Analyst to modify rule thresholds.
              </span>
            )}
          </div>
          <table>
            <thead>
              <tr>
                <th>Rule</th>
                <th>Enabled</th>
                <th>Threshold</th>
                <th>Risk Boost</th>
                <th>Force Block</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              {rules.map((rule) => (
                <tr key={rule.id}>
                  <td>
                    <strong>{rule.name}</strong>
                    <div style={{ fontSize: '0.75rem', color: 'var(--muted)' }}>{rule.description}</div>
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      checked={rule.isEnabled}
                      onChange={(e) =>
                        setRules((prev) =>
                          prev.map((r) => (r.id === rule.id ? { ...r, isEnabled: e.target.checked } : r))
                        )
                      }
                    />
                  </td>
                  <td>
                    <input
                      type="number"
                      step="0.05"
                      value={rule.threshold}
                      style={{ width: 100 }}
                      onChange={(e) =>
                        setRules((prev) =>
                          prev.map((r) => (r.id === rule.id ? { ...r, threshold: Number(e.target.value) } : r))
                        )
                      }
                    />
                  </td>
                  <td>
                    <input
                      type="number"
                      step="0.02"
                      min="0"
                      max="1"
                      value={rule.riskBoost}
                      style={{ width: 85 }}
                      onChange={(e) =>
                        setRules((prev) =>
                          prev.map((r) => (r.id === rule.id ? { ...r, riskBoost: Number(e.target.value) } : r))
                        )
                      }
                    />
                  </td>
                  <td>
                    <input
                      type="checkbox"
                      checked={rule.forceBlock}
                      onChange={(e) =>
                        setRules((prev) =>
                          prev.map((r) => (r.id === rule.id ? { ...r, forceBlock: e.target.checked } : r))
                        )
                      }
                    />
                  </td>
                  <td>
                    <button className="primary" disabled={!token} onClick={() => handleRuleSave(rule)}>
                      Save
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {alertBanner && <div className="toast">{alertBanner}</div>}
    </div>
  )
}
