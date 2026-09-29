from database.keyword_repository import get_active_keywords

from database.trend_repository import (
    get_trend_id,
    get_trend_score,
    update_trend_prediction
)

from database.trend_history_repository import (
    save_trend_history
)

from analysis.trend_analyzer import (
    get_trend_data,
    calculate_trend_features,
    calculate_historical_behavior
)

from ml.predictor import predict_trend
from ml.shap_explainer import explain_prediction


# ==================================================
# Build Current ML Features
# ==================================================
def build_current_ml_features(
    keyword,
    category_id
):
    """
    Build the seven current ML features for one keyword
    using the existing Trend Analysis calculations.
    """

    trend_data = get_trend_data(
        keyword,
        category_id
    )

    if not trend_data:
        return None

    trend_features = calculate_trend_features(
        trend_data
    )

    historical_behavior = (
        calculate_historical_behavior(
            trend_data
        )
    )

    ml_features = {
        "volume":
            trend_features["volume"],

        "growth":
            trend_features["growth_rate"],

        "velocity":
            trend_features["velocity"],

        "engagement":
            trend_features["engagement"],

        "sentiment":
            trend_features["sentiment_score"],

        "relevance":
            trend_features["relevance_score"],

        "historical_behavior":
            historical_behavior
    }

    return ml_features


# ==================================================
# Predict + Explain One Current Keyword
# ==================================================
def predict_current_keyword(
    model,
    keyword,
    category_id,
    label_encoder=None
):
    """
    Predict and explain the current state of one keyword.

    SHAP is calculated on demand and is not stored
    in the database.
    """

    ml_features = build_current_ml_features(
        keyword,
        category_id
    )

    if ml_features is None:
        return {
            "keyword": keyword,
            "category_id": category_id,
            "status": "NotFound",
            "reason": "No trend data"
        }

    prediction_result = predict_trend(
        model=model,
        features=ml_features,
        label_encoder=label_encoder
    )

    explanation = explain_prediction(
        model=model,
        features=ml_features,
        prediction=prediction_result["prediction"]
    )

    trend_id = get_trend_id(
        category_id,
        keyword
    )

    return {
        "trend_id": trend_id,
        "keyword": keyword,
        "category_id": category_id,
        "prediction":
            prediction_result["prediction"],
        "confidence":
            prediction_result["confidence"],
        "features": ml_features,
        "explanation": explanation,
        "status": "Predicted"
    }


# ==================================================
# Predict All Active Keywords
# ==================================================
def predict_all_active_keywords(
    model,
    label_encoder=None
):
    results = []

    keywords = get_active_keywords()

    for row in keywords:

        keyword_id = row[0]
        keyword = row[1]
        category_id = row[2]

        try:
            # ---------------------------------------------
            # Build current seven ML features
            # ---------------------------------------------
            ml_features = build_current_ml_features(
                keyword,
                category_id
            )

            if ml_features is None:
                results.append({
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "status": "Skipped",
                    "reason": "No trend data"
                })
                continue

            # ---------------------------------------------
            # Predict trend direction + confidence
            # ---------------------------------------------
            prediction_result = predict_trend(
                model=model,
                features=ml_features,
                label_encoder=label_encoder
            )

            # ---------------------------------------------
            # Find current Trend row
            # ---------------------------------------------
            trend_id = get_trend_id(
                category_id,
                keyword
            )

            if trend_id is None:
                results.append({
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "status": "Skipped",
                    "reason": "Trend not found"
                })
                continue

            # ---------------------------------------------
            # Save prediction + confidence into Trend
            # ---------------------------------------------
            updated = update_trend_prediction(
                trend_id=trend_id,
                prediction=prediction_result["prediction"],
                confidence_score=prediction_result["confidence"]
            )

            if not updated:
                results.append({
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "status": "Error",
                    "error":
                        "Trend prediction was not updated"
                })
                continue

            # ---------------------------------------------
            # Get the current Trend Score
            # ---------------------------------------------
            trend_score = get_trend_score(
                trend_id
            )

            if trend_score is None:
                results.append({
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "trend_id": trend_id,
                    "status": "Error",
                    "error":
                        "Trend score was not found"
                })
                continue

            # ---------------------------------------------
            # Save historical snapshot
            # ---------------------------------------------
            history_saved = save_trend_history(
                trend_id=trend_id,
                growth_rate=ml_features["growth"],
                sentiment_score=ml_features["sentiment"],
                confidence_score=prediction_result["confidence"],
                engagement=ml_features["engagement"],
                volume=ml_features["volume"],
                velocity=ml_features["velocity"],
                relevance_score=ml_features["relevance"],
                trend_score=trend_score
            )

            if not history_saved:
                results.append({
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "trend_id": trend_id,
                    "status": "Error",
                    "error":
                        "Trend history was not saved"
                })
                continue

            # ---------------------------------------------
            # Successful prediction + history snapshot
            # ---------------------------------------------
            results.append({
                "keyword_id": keyword_id,
                "keyword": keyword,
                "category_id": category_id,
                "trend_id": trend_id,
                "prediction":
                    prediction_result["prediction"],
                "confidence":
                    prediction_result["confidence"],
                "history_saved":
                    True,
                "status": "Predicted"
            })

        except Exception as error:

            # ---------------------------------------------
            # Isolate errors per keyword
            # ---------------------------------------------
            results.append({
                "keyword_id": keyword_id,
                "keyword": keyword,
                "category_id": category_id,
                "status": "Error",
                "error": str(error)
            })

    return results