from __future__ import annotations

import os
import time
from datetime import datetime, timezone
from pathlib import Path
from typing import Any, Dict, List, Tuple

import joblib
import numpy as np
from sklearn.ensemble import GradientBoostingClassifier
from sklearn.metrics import f1_score, precision_score, recall_score, roc_auc_score
from sklearn.model_selection import train_test_split
from sklearn.pipeline import Pipeline
from sklearn.preprocessing import StandardScaler

from .schemas import (
    ModelMetrics,
    PredictionResponse,
    RiskFactor,
    TransactionFeatures,
)

FEATURE_NAMES = [
    "amount",
    "hour_of_day",
    "is_international",
    "distance_from_home_km",
    "tx_velocity_1h",
    "avg_amount_ratio",
    "merchant_risk_score",
    "device_trust_score",
    "is_new_device",
    "failed_attempts_24h",
]

MODEL_DIR = Path(os.getenv("MODEL_DIR", Path(__file__).resolve().parent.parent / "model"))
MODEL_PATH = MODEL_DIR / "fraud_model.joblib"


def _generate_synthetic_dataset(n_samples: int = 12000, seed: int = 42) -> Tuple[np.ndarray, np.ndarray]:
    rng = np.random.default_rng(seed)

    # Legitimate baseline (~86%) + diverse fraud archetypes (~14%)
    n_fraud = int(n_samples * 0.14)
    n_legit = n_samples - n_fraud

    # Legitimate transactions
    legit_amount = rng.lognormal(mean=4.0, sigma=0.75, size=n_legit).clip(2, 4500)
    legit_hour = rng.integers(7, 23, size=n_legit)
    legit_intl = rng.binomial(1, 0.08, size=n_legit)
    legit_dist = np.where(legit_intl == 1, rng.exponential(450, n_legit), rng.exponential(18, n_legit)).clip(0, 8000)
    legit_vel = rng.poisson(1.1, size=n_legit).clip(0, 6)
    legit_ratio = rng.lognormal(mean=0.0, sigma=0.38, size=n_legit).clip(0.2, 3.8)
    legit_merch = rng.beta(1.5, 6.0, size=n_legit)
    legit_trust = rng.beta(7.5, 1.5, size=n_legit)
    legit_new_dev = rng.binomial(1, 0.05, size=n_legit)
    legit_failed = rng.binomial(2, 0.04, size=n_legit)

    X_legit = np.column_stack([
        legit_amount,
        legit_hour,
        legit_intl,
        legit_dist,
        legit_vel,
        legit_ratio,
        legit_merch,
        legit_trust,
        legit_new_dev,
        legit_failed,
    ])
    y_legit = np.zeros(n_legit, dtype=int)

    # Fraud archetypes: split evenly across 3 patterns
    a = n_fraud // 3
    b = n_fraud // 3
    c = n_fraud - a - b

    # Pattern A: Account takeover / high-value international spike
    fa_amount = rng.lognormal(mean=7.3, sigma=0.65, size=a).clip(500, 25000)
    fa_hour = rng.choice([0, 1, 2, 3, 4, 5, 23], size=a)
    fa_intl = rng.binomial(1, 0.85, size=a)
    fa_dist = rng.uniform(1200, 12000, size=a)
    fa_vel = rng.integers(1, 6, size=a)
    fa_ratio = rng.uniform(3.5, 18.0, size=a)
    fa_merch = rng.beta(4.5, 2.0, size=a)
    fa_trust = rng.beta(1.5, 6.0, size=a)
    fa_new_dev = rng.binomial(1, 0.85, size=a)
    fa_failed = rng.integers(1, 7, size=a)

    # Pattern B: Card testing / velocity burst
    fb_amount = rng.uniform(1.0, 95.0, size=b)
    fb_hour = rng.integers(0, 24, size=b)
    fb_intl = rng.binomial(1, 0.55, size=b)
    fb_dist = rng.uniform(50, 5000, size=b)
    fb_vel = rng.integers(6, 28, size=b)
    fb_ratio = rng.uniform(0.1, 2.5, size=b)
    fb_merch = rng.beta(5.0, 2.2, size=b)
    fb_trust = rng.beta(1.8, 5.0, size=b)
    fb_new_dev = rng.binomial(1, 0.65, size=b)
    fb_failed = rng.integers(3, 15, size=b)

    # Pattern C: Impossible travel + risky merchant
    fc_amount = rng.uniform(250, 6500, size=c)
    fc_hour = rng.integers(0, 24, size=c)
    fc_intl = np.ones(c, dtype=int)
    fc_dist = rng.uniform(2500, 15000, size=c)
    fc_vel = rng.integers(2, 10, size=c)
    fc_ratio = rng.uniform(2.2, 10.0, size=c)
    fc_merch = rng.beta(5.5, 1.8, size=c)
    fc_trust = rng.beta(2.0, 4.5, size=c)
    fc_new_dev = rng.binomial(1, 0.55, size=c)
    fc_failed = rng.integers(0, 5, size=c)

    X_fraud = np.vstack([
        np.column_stack([fa_amount, fa_hour, fa_intl, fa_dist, fa_vel, fa_ratio, fa_merch, fa_trust, fa_new_dev, fa_failed]),
        np.column_stack([fb_amount, fb_hour, fb_intl, fb_dist, fb_vel, fb_ratio, fb_merch, fb_trust, fb_new_dev, fb_failed]),
        np.column_stack([fc_amount, fc_hour, fc_intl, fc_dist, fc_vel, fc_ratio, fc_merch, fc_trust, fc_new_dev, fc_failed]),
    ])
    y_fraud = np.ones(n_fraud, dtype=int)

    X = np.vstack([X_legit, X_fraud])
    y = np.concatenate([y_legit, y_fraud])

    perm = rng.permutation(len(X))
    return X[perm], y[perm]


class FraudModelService:
    def __init__(self) -> None:
        self.bundle: Dict[str, Any] | None = None

    def load_or_train(self) -> None:
        if MODEL_PATH.exists():
            self.bundle = joblib.load(MODEL_PATH)
        else:
            self.train_and_save()

    def train_and_save(self, seed: int = 42) -> Dict[str, Any]:
        MODEL_DIR.mkdir(parents=True, exist_ok=True)
        X, y = _generate_synthetic_dataset(n_samples=12000, seed=seed)

        X_train, X_test, y_train, y_test = train_test_split(
            X, y, test_size=0.2, random_state=seed, stratify=y
        )

        pipeline = Pipeline([
            ("scaler", StandardScaler()),
            ("clf", GradientBoostingClassifier(
                n_estimators=140,
                learning_rate=0.08,
                max_depth=4,
                random_state=seed,
            )),
        ])
        pipeline.fit(X_train, y_train)

        y_prob = pipeline.predict_proba(X_test)[:, 1]
        y_pred = (y_prob >= 0.5).astype(int)

        metrics = {
            "roc_auc": round(float(roc_auc_score(y_test, y_prob)), 4),
            "precision": round(float(precision_score(y_test, y_pred)), 4),
            "recall": round(float(recall_score(y_test, y_pred)), 4),
            "f1": round(float(f1_score(y_test, y_pred)), 4),
            "samples": int(len(X)),
        }

        legit_rows = X_train[y_train == 0]
        bundle = {
            "pipeline": pipeline,
            "feature_names": FEATURE_NAMES,
            "legit_means": legit_rows.mean(axis=0),
            "legit_stds": np.maximum(legit_rows.std(axis=0), 1e-4),
            "importances": pipeline.named_steps["clf"].feature_importances_,
            "metrics": metrics,
            "version": f"gbdt-v1.{int(time.time()) % 10000}",
            "trained_at": datetime.now(timezone.utc).isoformat(),
        }
        joblib.dump(bundle, MODEL_PATH)
        self.bundle = bundle
        return bundle

    def _explain(self, row: np.ndarray, features: TransactionFeatures) -> List[RiskFactor]:
        assert self.bundle is not None
        means = self.bundle["legit_means"]
        stds = self.bundle["legit_stds"]
        importances = self.bundle["importances"]

        # Directional risk checks (higher = riskier, except device_trust_score where lower = riskier)
        raw_checks = [
            ("tx_velocity_1h", f"High 1h velocity ({features.tx_velocity_1h} tx/h)", max(0.0, (row[4] - means[4]) / stds[4]), f"{features.tx_velocity_1h} tx/h"),
            ("distance_from_home_km", f"Distance from home ({features.distance_from_home_km:.0f} km)", max(0.0, (row[3] - means[3]) / stds[3]), f"{features.distance_from_home_km:.0f} km"),
            ("avg_amount_ratio", f"Spend spike vs user baseline ({features.avg_amount_ratio:.1f}x)", max(0.0, (row[5] - means[5]) / stds[5]), f"{features.avg_amount_ratio:.1f}x"),
            ("failed_attempts_24h", f"Recent failed attempts ({features.failed_attempts_24h})", max(0.0, (row[9] - means[9]) / stds[9]), f"{features.failed_attempts_24h}"),
            ("device_trust_score", f"Low device trust ({features.device_trust_score:.2f})", max(0.0, (means[7] - row[7]) / stds[7]), f"{features.device_trust_score:.2f}"),
            ("merchant_risk_score", f"Elevated merchant risk ({features.merchant_risk_score:.2f})", max(0.0, (row[6] - means[6]) / stds[6]), f"{features.merchant_risk_score:.2f}"),
            ("amount", f"Transaction amount (${features.amount:,.2f})", max(0.0, (row[0] - means[0]) / stds[0]), f"${features.amount:,.2f}"),
            ("is_new_device", "New unrecognized device" if features.is_new_device else "Known device", 2.0 if features.is_new_device else 0.0, "Yes" if features.is_new_device else "No"),
            ("is_international", "Cross-border transaction" if features.is_international else "Domestic transaction", 1.5 if features.is_international else 0.0, "Yes" if features.is_international else "No"),
            ("hour_of_day", f"Off-hours activity ({features.hour_of_day:02d}:00)", 1.5 if features.hour_of_day in (0, 1, 2, 3, 4, 5, 23) else 0.0, f"{features.hour_of_day:02d}:00"),
        ]

        idx_map = {name: i for i, name in enumerate(FEATURE_NAMES)}
        scored: List[Tuple[float, RiskFactor]] = []
        for feat_name, label, z_val, formatted_val in raw_checks:
            imp = float(importances[idx_map[feat_name]])
            weight = min(1.0, (z_val * (0.4 + imp * 4.0)) / 5.0)
            if weight > 0.05:
                scored.append((weight, RiskFactor(
                    feature=feat_name,
                    label=label,
                    impact=round(weight, 3),
                    value=formatted_val,
                )))

        scored.sort(key=lambda item: item[0], reverse=True)
        if not scored:
            return [
                RiskFactor(
                    feature="device_trust_score",
                    label="Normal behavioral & device baseline",
                    impact=0.05,
                    value=f"{features.device_trust_score:.2f}",
                )
            ]
        return [item[1] for item in scored[:4]]

    def predict(self, features: TransactionFeatures) -> PredictionResponse:
        if self.bundle is None:
            self.load_or_train()
        assert self.bundle is not None

        t0 = time.perf_counter()
        row = np.array([
            features.amount,
            features.hour_of_day,
            1.0 if features.is_international else 0.0,
            features.distance_from_home_km,
            features.tx_velocity_1h,
            features.avg_amount_ratio,
            features.merchant_risk_score,
            features.device_trust_score,
            1.0 if features.is_new_device else 0.0,
            features.failed_attempts_24h,
        ], dtype=float)

        prob = float(self.bundle["pipeline"].predict_proba(row.reshape(1, -1))[0, 1])
        prob = round(min(max(prob, 0.0), 1.0), 4)

        if prob >= 0.85:
            risk_level = "CRITICAL"
            decision = "BLOCK"
        elif prob >= 0.65:
            risk_level = "HIGH"
            decision = "BLOCK"
        elif prob >= 0.35:
            risk_level = "MEDIUM"
            decision = "REVIEW"
        else:
            risk_level = "LOW"
            decision = "APPROVE"

        explanations = self._explain(row, features)
        elapsed_ms = round((time.perf_counter() - t0) * 1000, 2)

        return PredictionResponse(
            transaction_id=features.transaction_id,
            risk_score=prob,
            risk_level=risk_level,
            decision=decision,
            model_version=self.bundle["version"],
            inference_ms=elapsed_ms,
            explanations=explanations,
        )

    def get_health(self) -> Dict[str, Any]:
        if self.bundle is None:
            self.load_or_train()
        assert self.bundle is not None
        return {
            "status": "healthy",
            "model_loaded": True,
            "model_version": self.bundle["version"],
            "trained_at": self.bundle["trained_at"],
            "metrics": ModelMetrics(**self.bundle["metrics"]),
        }


fraud_model_service = FraudModelService()
