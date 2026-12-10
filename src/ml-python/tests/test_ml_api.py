from fastapi.testclient import TestClient
from app.main import app


def test_health_endpoint():
    with TestClient(app) as client:
        res = client.get("/health")
        assert res.status_code == 200
        body = res.json()
        assert body["status"] == "healthy"
        assert body["model_loaded"] is True
        assert body["metrics"]["roc_auc"] > 0.90


def test_legitimate_transaction_scores_low():
    with TestClient(app) as client:
        payload = {
            "transaction_id": "tx-legit-001",
            "amount": 42.50,
            "hour_of_day": 14,
            "is_international": False,
            "distance_from_home_km": 4.2,
            "tx_velocity_1h": 1,
            "avg_amount_ratio": 1.1,
            "merchant_risk_score": 0.12,
            "device_trust_score": 0.94,
            "is_new_device": False,
            "failed_attempts_24h": 0,
        }
        res = client.post("/predict", json=payload)
        assert res.status_code == 200
        body = res.json()
        assert body["risk_score"] < 0.35
        assert body["risk_level"] == "LOW"
        assert body["decision"] == "APPROVE"
        assert len(body["explanations"]) >= 1


def test_high_risk_attack_scores_high_or_critical():
    with TestClient(app) as client:
        payload = {
            "transaction_id": "tx-fraud-001",
            "amount": 4800.00,
            "hour_of_day": 3,
            "is_international": True,
            "distance_from_home_km": 6800.0,
            "tx_velocity_1h": 11,
            "avg_amount_ratio": 9.4,
            "merchant_risk_score": 0.88,
            "device_trust_score": 0.14,
            "is_new_device": True,
            "failed_attempts_24h": 5,
        }
        res = client.post("/predict", json=payload)
        assert res.status_code == 200
        body = res.json()
        assert body["risk_score"] >= 0.65
        assert body["risk_level"] in ("HIGH", "CRITICAL")
        assert body["decision"] == "BLOCK"
        assert any(exp["feature"] in ("tx_velocity_1h", "distance_from_home_km", "avg_amount_ratio", "failed_attempts_24h") for exp in body["explanations"])


def test_retrain_endpoint():
    with TestClient(app) as client:
        res = client.post("/retrain")
        assert res.status_code == 200
        body = res.json()
        assert body["status"] == "retrained"
        assert body["metrics"]["samples"] == 12000
