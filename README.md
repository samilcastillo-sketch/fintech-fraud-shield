# FraudShield SOC — Real-Time Fraud & Risk Detection Platform

A full-stack FinTech fraud detection command center combining **.NET 8**, **Python (FastAPI + scikit-learn)**, and **React (TypeScript + SignalR)** in a cohesive microservice architecture.

## Architecture

```text
React SOC Dashboard (Vite/TS + SignalR)
          │  REST + WebSockets (/hubs/fraud)
          ▼
.NET 8 Core Gateway (ASP.NET Core + EF Core + JWT + Rules Engine)
          │  Typed HttpClient (/predict, /health)
          ▼
Python ML Risk Engine (FastAPI + GradientBoostingClassifier + Explainability)
```

### Responsibilities by Stack
- **Python (`src/ml-python`)**: Trains and serves a `GradientBoostingClassifier` pipeline (`StandardScaler` + GBDT) with ROC-AUC validation metrics and per-transaction risk factor explanations (`POST /predict`, `GET /health`, `POST /retrain`).
- **.NET 8 (`src/backend-dotnet/FraudShield.Api`)**: Evaluates incoming transactions using a **Hybrid Risk Score** (Python ML probability + configurable deterministic fraud rules), handles JWT-protected analyst reviews (`APPROVE` / `BLOCK`), writes audit logs, runs a controllable live attack/traffic simulator, falls back gracefully if ML is offline, and pushes live updates via **SignalR**.
- **React (`src/frontend-react`)**: Real-time SOC dashboard with KPI strip, live SignalR transaction stream, risk inspector drawer, audit trail viewer, manual transaction tester, attack burst simulator, and rules configuration panel.

## Local Quick Start (Without Docker)

1. **Run unit tests**:
   - Python ML: `cd src/ml-python && .venv/bin/pytest -v`
   - .NET API: `dotnet test FraudShield.sln`
   - React Build: `cd src/frontend-react && npm run build`

2. **Start all 3 services together**:
   ```bash
   chmod +x scripts/start-dev.sh
   ./scripts/start-dev.sh
   ```
   - React SOC Dashboard: http://localhost:5173
   - .NET Swagger UI: http://localhost:5050/swagger
   - Python ML Swagger UI: http://localhost:8000/docs

3. **Demo SOC Analyst Credentials** (also available via 1-click button in UI):
   - **Username**: `admin@fraudshield.local`
   - **Password**: `FraudShield!2026`

## Docker Compose (Full Stack + PostgreSQL)

```bash
docker compose up --build
```
- Frontend (Nginx): http://localhost:3000
- .NET API: http://localhost:5050
- Python ML: http://localhost:8000
