
import logging
import joblib

from fastapi import FastAPI, Request
from fastapi.responses import JSONResponse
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

from pipeline.discovery_service import (
    run_discovery
)
from pipeline.discovery_pipeline_service import (
    run_discovery_with_ml
)

from generative_ai.chat_service import (
    generate_trend_chat_response
)


logger = logging.getLogger(__name__)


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
# Unexpected Error Handler
# ==================================================

@app.exception_handler(Exception)
async def unexpected_error_handler(
    request: Request,
    exc: Exception
):
    logger.error(
        "Unexpected API error at %s",
        request.url.path,
        exc_info=(type(exc), exc, exc.__traceback__)
    )

    return JSONResponse(
        status_code=500,
        content={
            "status": "Error",
            "message": "An unexpected server error occurred."
        }
    )


# ==================================================
# Load Trained ML Model
# ==================================================

MODEL_PATH = "models/best_trend_model.joblib"

model = joblib.load(MODEL_PATH)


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
    Run the AI pipeline for an existing keyword.

    ASP.NET Core can call this endpoint during
    its scheduled refresh cycle.

    Check the returned 'status' field to
    determine whether the pipeline succeeded.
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
    prediction_result = predict_current_keyword(
        model=model,
        keyword=request.keyword,
        category_id=request.category_id,
        label_encoder=None
    )

    if prediction_result.get("status") == "Error":
        return {
            "status": "Error",
            "message": prediction_result.get(
                "message",
                "Prediction data is unavailable."
            )
        }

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

    if keyword_result["status"] == "Error":
        return keyword_result

    # Existing keyword: no new pipeline execution
    if keyword_result["status"] == "Existing":
        return {
            "status": "Existing",
            "keyword": keyword_result["keyword"],
            "pipelineExecuted": False
        }

    # New keyword: execute pipeline
    if keyword_result["status"] == "Created":

        created_keyword = keyword_result["keyword"]

        pipeline_result = run_keyword_pipeline(
            keyword=created_keyword["keyword"],
            category_id=created_keyword["categoryId"]
        )

        pipeline_succeeded = (
            pipeline_result.get("status") == "Completed"
        )

        return {
            "status": "Created",
            "keyword": created_keyword,
            "pipelineExecuted": True,
            "pipelineSucceeded": pipeline_succeeded,
            "pipeline": pipeline_result
        }

    return {
        "status": "Error",
        "message": "Unexpected keyword result."
    }

# ==================================================
# Discovery Only - Read-Only
# ==================================================

@app.post("/discovery/run")
def discover_products(
    category_id: int | None = None,
    dry_run: bool = True,
    max_candidates: int = 20
):
    return run_discovery(
        category_id=category_id,
        dry_run=dry_run,
        max_candidates=max_candidates
    )


# ==================================================
# Automatic Discovery + ML Pipeline
# ==================================================

@app.post("/discovery/analyze")
def analyze_discovered_products(
    category_id: int,
    execute_pipeline: bool = False,
    user_id: int | None = None,
    max_candidates: int = 20,
    max_pipeline_products: int = 3
):
    """
    Automatically discover and analyze products.

    execute_pipeline=False: read-only preview.
    execute_pipeline=True: run the original ML pipeline
    for qualified products.
    """

    return run_discovery_with_ml(
        category_id=category_id,
        user_id=user_id,
        execute_pipeline=execute_pipeline,
        max_candidates=max_candidates,
        max_pipeline_products=max_pipeline_products
    )
