import joblib

from fastapi import FastAPI
from pydantic import BaseModel

from database.category_repository import (
    get_all_categories
)

from database.trend_repository import (
    get_trends_by_category
)

from ml.prediction_service import (
    predict_current_keyword
)

from processing.keyword_service import (
    get_or_create_keyword
)

from pipeline.pipeline_service import (
    run_keyword_pipeline
)

from generative_ai.chat_service import (
    generate_trend_chat_response
)


# ==================================================
# FastAPI Application
# ==================================================

app = FastAPI(
    title="Marketing Trend Prediction API",
    description=(
        "FastAPI service for the Marketing Trend "
        "Prediction System."
    ),
    version="1.0.0"
)


# ==================================================
# Load Trained ML Model
# ==================================================

MODEL_PATH = "models/best_trend_model.joblib"

model = joblib.load(
    MODEL_PATH
)


# ==================================================
# Generative AI Chat Request Model
# ==================================================

class ChatRequest(BaseModel):
    category_id: int
    keyword: str
    question: str


# ==================================================
# Root Endpoint
# ==================================================

@app.get("/")
def root():
    return {
        "system": "Marketing Trend Prediction System",
        "service": "AI Prediction API",
        "status": "Running"
    }


# ==================================================
# Health Check Endpoint
# ==================================================

@app.get("/health")
def health_check():
    return {
        "status": "Healthy"
    }


# ==================================================
# Categories Endpoint
# ==================================================

@app.get("/categories")
def get_categories():
    categories = get_all_categories()

    return {
        "count": len(categories),
        "categories": categories
    }


# ==================================================
# Trends Endpoint
# ==================================================

@app.get("/trends")
def get_trends(
    category_id: int,
    keyword: str | None = None
):
    trends = get_trends_by_category(
        category_id=category_id,
        keyword=keyword
    )

    return {
        "categoryId": category_id,
        "keyword": keyword,
        "count": len(trends),
        "trends": trends
    }


# ==================================================
# Prediction + Confidence + SHAP Endpoint
# ==================================================

@app.get("/predict")
def get_prediction(
    category_id: int,
    keyword: str
):
    result = predict_current_keyword(
        model=model,
        keyword=keyword,
        category_id=category_id,
        label_encoder=None
    )

    return result


# ==================================================
# Scheduled Pipeline Refresh Endpoint
# ==================================================

@app.post("/pipeline/refresh")
def refresh_keyword_pipeline(
    category_id: int,
    keyword: str
):
    """
    Run the complete AI pipeline for an existing keyword.

    This endpoint is intended to be called by the
    ASP.NET Core BackgroundService during the
    scheduled 24-hour update cycle.
    """

    result = run_keyword_pipeline(
        keyword=keyword,
        category_id=category_id
    )

    return result


# ==================================================
# Generative AI Trend Chat Endpoint
# ==================================================

@app.post("/chat")
def trend_chat(
    request: ChatRequest
):
    # ----------------------------------------------
    # Get current ML prediction, confidence,
    # features, and SHAP explanation
    # ----------------------------------------------

    prediction_result = predict_current_keyword(
        model=model,
        keyword=request.keyword,
        category_id=request.category_id,
        label_encoder=None
    )

    # ----------------------------------------------
    # Prediction data unavailable
    # ----------------------------------------------

    if prediction_result.get("status") == "Error":
        return {
            "status": "Error",
            "message": prediction_result.get(
                "message",
                "Prediction data is unavailable."
            )
        }

    # ----------------------------------------------
    # Get stored trend information
    # ----------------------------------------------

    trends = get_trends_by_category(
        category_id=request.category_id,
        keyword=request.keyword
    )

    if not trends:
        return {
            "status": "Error",
            "message": "Trend data was not found."
        }

    trend = trends[0]

    # ----------------------------------------------
    # Generate grounded Generative AI response
    # ----------------------------------------------

    chat_result = generate_trend_chat_response(
        keyword=request.keyword,
        category_id=request.category_id,
        question=request.question,
        prediction=prediction_result.get("prediction"),
        confidence=prediction_result.get("confidence"),
        trend_score=trend.get("trendScore"),
        validation_status=trend.get("validationStatus"),
        features=prediction_result.get("features"),
        shap_values=prediction_result.get("explanation")
    )

    # ----------------------------------------------
    # Return ML data + Generative AI explanation
    # ----------------------------------------------

    return {
        "keyword": request.keyword,
        "categoryId": request.category_id,
        "question": request.question,
        "prediction": prediction_result.get("prediction"),
        "confidence": prediction_result.get("confidence"),
        "trendScore": trend.get("trendScore"),
        "validationStatus": trend.get("validationStatus"),
        "chat": chat_result
    }


# ==================================================
# User-Defined Keyword + Automated Pipeline Endpoint
# ==================================================

@app.post("/keywords")
def create_or_get_keyword(
    category_id: int,
    keyword: str,
    user_id: int
):
    keyword_result = get_or_create_keyword(
        keyword=keyword,
        category_id=category_id,
        created_by_user_id=user_id
    )

    # ----------------------------------------------
    # Invalid keyword
    # ----------------------------------------------

    if keyword_result["status"] == "Error":
        return keyword_result

    # ----------------------------------------------
    # Existing keyword
    # ----------------------------------------------

    if keyword_result["status"] == "Existing":
        return {
            "status": "Existing",
            "keyword": keyword_result["keyword"],
            "pipelineExecuted": False
        }

    # ----------------------------------------------
    # Newly created UserDefined keyword
    # Run the complete automated pipeline
    # ----------------------------------------------

    if keyword_result["status"] == "Created":

        created_keyword = keyword_result["keyword"]

        pipeline_result = run_keyword_pipeline(
            keyword=created_keyword["keyword"],
            category_id=created_keyword["categoryId"]
        )

        return {
            "status": "Created",
            "keyword": created_keyword,
            "pipelineExecuted": True,
            "pipeline": pipeline_result
        }

    # ----------------------------------------------
    # Unexpected state
    # ----------------------------------------------

    return {
        "status": "Error",
        "message": "Unexpected keyword result."
    }