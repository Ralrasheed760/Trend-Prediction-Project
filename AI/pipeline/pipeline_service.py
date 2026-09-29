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


# ==================================================
# Saved Production Model
# ==================================================
MODEL_PATH = "models/best_trend_model.joblib"

model = joblib.load(
    MODEL_PATH
)


# ==================================================
# Run Complete Pipeline for One Keyword
# ==================================================
def run_keyword_pipeline(
    keyword,
    category_id
):
    """
    Run the complete operational pipeline for one keyword.

    Flow:
    Collection
    -> Processing / NLP
    -> Feature Engineering
    -> Trend Analysis
    -> Prediction
    -> Confidence
    -> TrendHistory
    -> SHAP

    The saved best model is used for prediction.
    Model training is NOT performed here.
    """

    # ==================================================
    # 1. Data Collection
    # ==================================================
    collection_results = {}

    collection_results["google_trends"] = (
        collect_google_trends(
            keyword=keyword,
            category_id=category_id
        )
    )

    collection_results["news_api"] = (
        collect_news(
            keyword=keyword,
            category_id=category_id
        )
    )

    collection_results["youtube"] = (
        collect_youtube(
            keyword=keyword,
            category_id=category_id
        )
    )

    # ==================================================
    # 2. Processing + NLP
    # ==================================================
    processing_result = process_all_raw_data(
        batch_size=50
    )

    # ==================================================
    # 3. Feature Engineering
    # ==================================================
    feature_result = calculate_all_features()

    # ==================================================
    # 4. Trend Analysis
    # ==================================================
    analysis_result = analyze_keyword(
        keyword=keyword,
        category_id=category_id
    )

    if analysis_result["status"] != "success":
        return {
            "keyword": keyword,
            "category_id": category_id,
            "collection": collection_results,
            "processing": processing_result,
            "feature_engineering": feature_result,
            "analysis": analysis_result,
            "status": "AnalysisFailed"
        }

    # ==================================================
    # 5. Prediction + SHAP
    # ==================================================
    prediction_result = predict_current_keyword(
        model=model,
        keyword=keyword,
        category_id=category_id,
        label_encoder=None
    )

    if prediction_result["status"] != "Predicted":
        return {
            "keyword": keyword,
            "category_id": category_id,
            "collection": collection_results,
            "processing": processing_result,
            "feature_engineering": feature_result,
            "analysis": analysis_result,
            "prediction": prediction_result,
            "status": "PredictionFailed"
        }

    trend_id = prediction_result["trend_id"]

    if trend_id is None:
        return {
            "keyword": keyword,
            "category_id": category_id,
            "collection": collection_results,
            "processing": processing_result,
            "feature_engineering": feature_result,
            "analysis": analysis_result,
            "prediction": prediction_result,
            "status": "TrendNotFound"
        }

    # ==================================================
    # 6. Persist Prediction + Confidence
    # ==================================================
    prediction_updated = update_trend_prediction(
        trend_id=trend_id,
        prediction=prediction_result["prediction"],
        confidence_score=prediction_result["confidence"]
    )

    if not prediction_updated:
        return {
            "keyword": keyword,
            "category_id": category_id,
            "trend_id": trend_id,
            "status": "PredictionSaveFailed"
        }

    # ==================================================
    # 7. Save TrendHistory Snapshot
    # ==================================================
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

    # ==================================================
    # 8. Complete Pipeline Result
    # ==================================================
    return {
        "keyword": keyword,
        "category_id": category_id,
        "trend_id": trend_id,

        "collection":
            collection_results,

        "processing":
            processing_result,

        "feature_engineering":
            feature_result,

        "analysis":
            analysis_result,

        "prediction":
            prediction_result["prediction"],

        "confidence":
            prediction_result["confidence"],

        "trend_score":
            analysis_result["trend_score"],

        "validation_status":
            analysis_result["validation_status"],

        "shap":
            prediction_result["explanation"],

        "history_saved":
            history_saved,

        "status":
            "Completed"
    }