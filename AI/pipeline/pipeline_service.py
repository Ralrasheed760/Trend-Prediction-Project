
import logging
import joblib

from collectors.google_trends_collector import (
    collect_google_trends
)
from collectors.news_collector import (
    collect_news
)
from collectors.youtube_collector import (
    collect_youtube
)

from processing.data_processor import (
    process_all_raw_data
)
from processing.feature_engineer import (
    calculate_all_features
)

from analysis.trend_analysis_service import (
    analyze_keyword
)

from ml.prediction_service import (
    predict_current_keyword
)

from database.trend_repository import (
    update_trend_prediction
)

from database.trend_history_repository import (
    save_trend_history
)


logger = logging.getLogger(__name__)

MODEL_PATH = "models/best_trend_model.joblib"

model = joblib.load(MODEL_PATH)


# ==================================================
# Safe Source Collection
# ==================================================

def collect_safely(
    source_name,
    collector,
    keyword,
    category_id
):
    try:
        result = collector(
            keyword=keyword,
            category_id=category_id
        )

        if not isinstance(result, dict):
            logger.error(
                "Invalid collector result: %s",
                source_name
            )
            return {
                "status": "Error",
                "error": "Unexpected collector response"
            }

        return result

    except Exception:
        logger.exception(
            "Source collection failed: %s, keyword=%s",
            source_name,
            keyword
        )

        return {
            "status": "Error",
            "error": "Source collection failed"
        }


# ==================================================
# Safe Pipeline Failure Result
# ==================================================

def pipeline_failure(
    keyword,
    category_id,
    status,
    collection=None,
    **extra
):
    result = {
        "keyword": keyword,
        "category_id": category_id,
        "status": status
    }

    if collection is not None:
        result["collection"] = collection

    result.update(extra)

    return result


# ==================================================
# Run Complete Pipeline for One Keyword
# ==================================================

def run_keyword_pipeline(keyword, category_id):

    # --------------------------------------------------
    # 1. Collect data from independent sources
    # --------------------------------------------------

    collection_results = {
        "google_trends": collect_safely(
            "google_trends",
            collect_google_trends,
            keyword,
            category_id
        ),
        "news_api": collect_safely(
            "news_api",
            collect_news,
            keyword,
            category_id
        ),
        "youtube": collect_safely(
            "youtube",
            collect_youtube,
            keyword,
            category_id
        )
    }

    failed_statuses = {
        "Error",
        "RateLimited",
        "PartialError"
    }

    failed_sources = [
        name
        for name, result in collection_results.items()
        if result.get("status") in failed_statuses
    ]

    successful_sources = [
        name
        for name in collection_results
        if name not in failed_sources
    ]

    collection_status = (
        "PartialError"
        if failed_sources
        else "Success"
    )

    # All sources failed. Do not produce a new
    # prediction from an entirely failed collection.
    if not successful_sources:
        return pipeline_failure(
            keyword,
            category_id,
            "CollectionFailed",
            collection=collection_results,
            failed_sources=failed_sources,
            collection_status="Failed"
        )

    # --------------------------------------------------
    # 2. Processing and NLP
    # --------------------------------------------------

    try:
        processing_result = process_all_raw_data(
            batch_size=50,
            keyword=keyword,
            category_id=category_id
        )

    except Exception:
        logger.exception(
            "Processing failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "ProcessingFailed",
            collection=collection_results
        )

    # --------------------------------------------------
    # 3. Feature Engineering
    # --------------------------------------------------

    try:
        feature_result = calculate_all_features(
            keyword=keyword,
            category_id=category_id
        )

    except Exception:
        logger.exception(
            "Feature engineering failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "FeatureEngineeringFailed",
            collection=collection_results
        )

    # --------------------------------------------------
    # 4. Trend Analysis
    # --------------------------------------------------

    try:
        analysis_result = analyze_keyword(
            keyword=keyword,
            category_id=category_id
        )

        if (
            not isinstance(analysis_result, dict)
            or analysis_result.get("status") != "success"
        ):
            return pipeline_failure(
                keyword,
                category_id,
                "AnalysisFailed",
                collection=collection_results,
                analysis=analysis_result
            )

    except Exception:
        logger.exception(
            "Trend analysis failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "AnalysisFailed",
            collection=collection_results
        )

    # --------------------------------------------------
    # 5. Prediction and SHAP
    # --------------------------------------------------

    try:
        prediction_result = predict_current_keyword(
            model=model,
            keyword=keyword,
            category_id=category_id,
            label_encoder=None
        )

        if (
            not isinstance(prediction_result, dict)
            or prediction_result.get("status") != "Predicted"
        ):
            return pipeline_failure(
                keyword,
                category_id,
                "PredictionFailed",
                collection=collection_results,
                analysis=analysis_result,
                prediction=prediction_result
            )

        trend_id = prediction_result.get("trend_id")

        if trend_id is None:
            return pipeline_failure(
                keyword,
                category_id,
                "TrendNotFound",
                collection=collection_results,
                analysis=analysis_result,
                prediction=prediction_result
            )

    except Exception:
        logger.exception(
            "Prediction failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "PredictionFailed",
            collection=collection_results
        )

    # --------------------------------------------------
    # 6. Save Prediction and Confidence
    # --------------------------------------------------

    try:
        prediction_updated = update_trend_prediction(
            trend_id=trend_id,
            prediction=prediction_result["prediction"],
            confidence_score=prediction_result["confidence"]
        )

        if not prediction_updated:
            return pipeline_failure(
                keyword,
                category_id,
                "PredictionSaveFailed",
                collection=collection_results,
                trend_id=trend_id
            )

    except Exception:
        logger.exception(
            "Prediction save failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "PredictionSaveFailed",
            collection=collection_results,
            trend_id=trend_id
        )

    # --------------------------------------------------
    # 7. Save TrendHistory
    # --------------------------------------------------

    try:
        features = prediction_result["features"]

        history_saved = save_trend_history(
            trend_id=trend_id,
            growth_rate=features["growth"],
            sentiment_score=features["sentiment"],
            confidence_score=prediction_result["confidence"],
            engagement=features["engagement"],
            volume=features["volume"],
            velocity=features["velocity"],
            relevance_score=features["relevance"],
            trend_score=analysis_result["trend_score"]
        )

        if not history_saved:
            return pipeline_failure(
                keyword,
                category_id,
                "HistorySaveFailed",
                collection=collection_results,
                trend_id=trend_id,
                history_saved=False
            )

    except Exception:
        logger.exception(
            "TrendHistory save failed for %s",
            keyword
        )
        return pipeline_failure(
            keyword,
            category_id,
            "HistorySaveFailed",
            collection=collection_results,
            trend_id=trend_id,
            history_saved=False
        )

    # --------------------------------------------------
    # 8. Successful Pipeline Result
    # --------------------------------------------------

    return {
        "keyword": keyword,
        "category_id": category_id,
        "trend_id": trend_id,

        "collection": collection_results,
        "collection_status": collection_status,
        "failed_sources": failed_sources,

        "processing": processing_result,
        "feature_engineering": feature_result,
        "analysis": analysis_result,

        "prediction": prediction_result["prediction"],
        "confidence": prediction_result["confidence"],

        "trend_score": analysis_result["trend_score"],
        "validation_status": analysis_result[
            "validation_status"
        ],

        "shap": prediction_result["explanation"],
        "history_saved": True,

        "status": "Completed"
    }
