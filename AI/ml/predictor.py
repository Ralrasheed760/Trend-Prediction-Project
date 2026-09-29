from ml.model_trainer import FEATURE_COLUMNS


def build_feature_vector(features):
    """
    Converts trend features into the exact feature order
    expected by the trained ML model.
    """

    return [[
        float(features["volume"]),
        float(features["growth"]),
        float(features["velocity"]),
        float(features["engagement"]),
        float(features["sentiment"]),
        float(features["relevance"]),
        float(features["historical_behavior"])
    ]]


def predict_trend(model, features, label_encoder=None):
    """
    Predicts trend direction and confidence.

    Returns:
        prediction:
            Increasing / Stable / Decreasing

        confidence:
            probability of the predicted class
            between 0 and 1
    """

    X = build_feature_vector(features)

    predicted_value = model.predict(X)[0]

    probabilities = model.predict_proba(X)[0]

    confidence = float(
        max(probabilities)
    )

    if label_encoder is not None:
        prediction = label_encoder.inverse_transform(
            [int(predicted_value)]
        )[0]
    else:
        prediction = str(predicted_value)

    return {
        "prediction": prediction,
        "confidence": round(confidence, 4)
    }