from typing import List, Literal
from pydantic import BaseModel, Field


class TransactionFeatures(BaseModel):
    transaction_id: str = Field(..., min_length=1, max_length=100)
    amount: float = Field(..., gt=0, le=1_000_000)
    hour_of_day: int = Field(..., ge=0, le=23)
    is_international: bool = False
    distance_from_home_km: float = Field(..., ge=0, le=25_000)
    tx_velocity_1h: int = Field(..., ge=0, le=500)
    avg_amount_ratio: float = Field(..., gt=0, le=500)
    merchant_risk_score: float = Field(..., ge=0.0, le=1.0)
    device_trust_score: float = Field(..., ge=0.0, le=1.0)
    is_new_device: bool = False
    failed_attempts_24h: int = Field(..., ge=0, le=100)


class RiskFactor(BaseModel):
    feature: str
    label: str
    impact: float = Field(..., ge=0.0, le=1.0)
    value: str


class PredictionResponse(BaseModel):
    transaction_id: str
    risk_score: float = Field(..., ge=0.0, le=1.0)
    risk_level: Literal["LOW", "MEDIUM", "HIGH", "CRITICAL"]
    decision: Literal["APPROVE", "REVIEW", "BLOCK"]
    model_version: str
    inference_ms: float
    explanations: List[RiskFactor]


class ModelMetrics(BaseModel):
    roc_auc: float
    precision: float
    recall: float
    f1: float
    samples: int


class HealthResponse(BaseModel):
    status: str
    model_loaded: bool
    model_version: str
    trained_at: str
    metrics: ModelMetrics


class RetrainResponse(BaseModel):
    status: str
    model_version: str
    trained_at: str
    metrics: ModelMetrics
