from contextlib import asynccontextmanager
from fastapi import FastAPI
from .model_service import fraud_model_service
from .schemas import HealthResponse, PredictionResponse, RetrainResponse, TransactionFeatures


@asynccontextmanager
async def lifespan(_: FastAPI):
    fraud_model_service.load_or_train()
    yield


app = FastAPI(
    title="FraudShield ML Scoring Engine",
    version="1.0.0",
    description="Real-time fraud risk scoring microservice using Gradient Boosted Trees.",
    lifespan=lifespan,
)


@app.get("/health", response_model=HealthResponse)
def health() -> HealthResponse:
    return HealthResponse(**fraud_model_service.get_health())


@app.post("/predict", response_model=PredictionResponse)
def predict(payload: TransactionFeatures) -> PredictionResponse:
    return fraud_model_service.predict(payload)


@app.post("/retrain", response_model=RetrainResponse)
def retrain() -> RetrainResponse:
    bundle = fraud_model_service.train_and_save()
    return RetrainResponse(
        status="retrained",
        model_version=bundle["version"],
        trained_at=bundle["trained_at"],
        metrics=bundle["metrics"],
    )
