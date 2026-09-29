import shap
import numpy as np

from ml.model_trainer import FEATURE_COLUMNS


def explain_prediction(
    model,
    features,
    prediction
):
    """
    Explain one Random Forest prediction using SHAP.

    Returns the contribution of each ML feature
    to the predicted class.
    """

    # Keep the exact same feature order used by the model.
    feature_values = [
        float(features["volume"]),
        float(features["growth"]),
        float(features["velocity"]),
        float(features["engagement"]),
        float(features["sentiment"]),
        float(features["relevance"]),
        float(features["historical_behavior"])
    ]

    X = np.array(
        [feature_values],
        dtype=float
    )

    # TreeExplainer is suitable for Random Forest.
    explainer = shap.TreeExplainer(model)

    shap_values = explainer.shap_values(X)

    # Find the class index corresponding to the prediction.
    class_names = [
        str(class_name)
        for class_name in model.classes_
    ]

    predicted_class_index = class_names.index(
        str(prediction)
    )

    # SHAP versions can return multiclass values
    # in different array layouts.
    if isinstance(shap_values, list):
        class_shap_values = shap_values[
            predicted_class_index
        ][0]

    else:
        shap_array = np.asarray(shap_values)

        if shap_array.ndim == 3:
            class_shap_values = shap_array[
                0,
                :,
                predicted_class_index
            ]
        else:
            class_shap_values = shap_array[0]

    explanation = []

    for feature_name, feature_value, shap_value in zip(
        FEATURE_COLUMNS,
        feature_values,
        class_shap_values
    ):
        explanation.append({
            "feature": feature_name,
            "value": round(
                float(feature_value),
                4
            ),
            "shap_value": round(
                float(shap_value),
                6
            )
        })

    # Most influential features first.
    explanation.sort(
        key=lambda item: abs(
            item["shap_value"]
        ),
        reverse=True
    )

    return explanation