from collections import Counter
import numpy as np

from sklearn.ensemble import RandomForestClassifier
from sklearn.metrics import (
    accuracy_score,
    precision_score,
    recall_score,
    f1_score,
    classification_report,
    confusion_matrix
)
from sklearn.preprocessing import LabelEncoder
from xgboost import XGBClassifier

from ml.ml_dataset_builder import build_ml_dataset


FEATURE_COLUMNS = [
    "volume",
    "growth",
    "velocity",
    "engagement",
    "sentiment",
    "relevance",
    "historical_behavior"
]

TEST_RATIO = 0.20

# Keep the conservative temporal separation
# between training and final test.
TEMPORAL_GAP = 20

# Number of temporal validation folds inside training.
N_VALIDATION_FOLDS = 3


# =========================================================
# FINAL TEMPORAL TRAIN / TEST SPLIT
# =========================================================

def temporal_train_test_split(dataset):

    samples_by_keyword = {}

    for sample in dataset:
        keyword_id = sample["keyword_id"]

        samples_by_keyword.setdefault(
            keyword_id, []
        ).append(sample)

    train_samples = []
    test_samples = []

    for keyword_id, samples in samples_by_keyword.items():

        samples = sorted(
            samples,
            key=lambda item: item["window_end"]
        )

        total = len(samples)

        test_size = max(
            1,
            int(total * TEST_RATIO)
        )

        test_start = total - test_size

        train_end = test_start - TEMPORAL_GAP

        if train_end <= 0:
            continue

        keyword_train = samples[:train_end]
        keyword_test = samples[test_start:]

        train_samples.extend(keyword_train)
        test_samples.extend(keyword_test)

    return train_samples, test_samples


# =========================================================
# CONVERT SAMPLES TO X / Y
# =========================================================

def samples_to_xy(samples):

    X = []
    y = []

    for sample in samples:

        X.append([
            float(sample[column])
            for column in FEATURE_COLUMNS
        ])

        y.append(sample["label"])

    return X, y


# =========================================================
# MODEL FACTORIES
# =========================================================

def create_random_forest():

    return RandomForestClassifier(
        n_estimators=300,
        random_state=42,
        class_weight="balanced",
        n_jobs=-1
    )


def create_xgboost():

    return XGBClassifier(
        n_estimators=300,
        max_depth=6,
        learning_rate=0.05,
        subsample=0.8,
        colsample_bytree=0.8,
        objective="multi:softprob",
        eval_metric="mlogloss",
        random_state=42,
        n_jobs=-1
    )


# =========================================================
# EVALUATION
# =========================================================

def evaluate_predictions(
    model_name,
    y_true,
    predictions
):

    return {
        "model": model_name,

        "accuracy": accuracy_score(
            y_true,
            predictions
        ),

        "macro_precision": precision_score(
            y_true,
            predictions,
            average="macro",
            zero_division=0
        ),

        "macro_recall": recall_score(
            y_true,
            predictions,
            average="macro",
            zero_division=0
        ),

        "macro_f1": f1_score(
            y_true,
            predictions,
            average="macro",
            zero_division=0
        ),

        "weighted_f1": f1_score(
            y_true,
            predictions,
            average="weighted",
            zero_division=0
        ),

        "classification_report":
            classification_report(
                y_true,
                predictions,
                zero_division=0
            ),

        "confusion_matrix":
            confusion_matrix(
                y_true,
                predictions
            )
    }


# =========================================================
# TEMPORAL VALIDATION FOLDS
# =========================================================

def create_temporal_validation_folds(train_samples):

    """
    Creates expanding-window temporal validation folds
    using global dates.

    Example:

    Fold 1:
        older data -> validation period 1

    Fold 2:
        more older data -> validation period 2

    Fold 3:
        more older data -> validation period 3

    Future data is never used to predict past data.
    """

    unique_dates = sorted(
        set(
            sample["window_end"]
            for sample in train_samples
        )
    )

    if len(unique_dates) < 8:
        raise ValueError(
            "Not enough temporal dates for validation."
        )

    # Divide chronology into 4 sections:
    # initial train + 3 validation periods.
    boundaries = np.linspace(
        0,
        len(unique_dates),
        N_VALIDATION_FOLDS + 2,
        dtype=int
    )

    folds = []

    for fold_index in range(N_VALIDATION_FOLDS):

        validation_start_index = boundaries[
            fold_index + 1
        ]

        validation_end_index = boundaries[
            fold_index + 2
        ]

        validation_start_date = unique_dates[
            validation_start_index
        ]

        if (
            validation_end_index
            >= len(unique_dates)
        ):
            validation_end_date = unique_dates[-1]
        else:
            validation_end_date = unique_dates[
                validation_end_index
            ]

        fold_train = [
            sample
            for sample in train_samples
            if sample["window_end"]
            < validation_start_date
        ]

        fold_validation = [
            sample
            for sample in train_samples
            if (
                sample["window_end"]
                >= validation_start_date
                and
                sample["window_end"]
                < validation_end_date
            )
        ]

        if not fold_train or not fold_validation:
            continue

        folds.append(
            (
                fold_train,
                fold_validation
            )
        )

    return folds


# =========================================================
# RANDOM FOREST TEMPORAL VALIDATION
# =========================================================

def validate_random_forest(folds):

    fold_scores = []

    for index, (
        fold_train,
        fold_validation
    ) in enumerate(folds, start=1):

        X_train, y_train = samples_to_xy(
            fold_train
        )

        X_validation, y_validation = samples_to_xy(
            fold_validation
        )

        model = create_random_forest()

        model.fit(
            X_train,
            y_train
        )

        predictions = model.predict(
            X_validation
        )

        score = f1_score(
            y_validation,
            predictions,
            average="macro",
            zero_division=0
        )

        fold_scores.append(score)

        print(
            f"RF Fold {index} "
            f"Macro F1: {score:.4f}"
        )

    return fold_scores


# =========================================================
# XGBOOST TEMPORAL VALIDATION
# =========================================================

def validate_xgboost(folds):

    fold_scores = []

    for index, (
        fold_train,
        fold_validation
    ) in enumerate(folds, start=1):

        X_train, y_train = samples_to_xy(
            fold_train
        )

        X_validation, y_validation = samples_to_xy(
            fold_validation
        )

        label_encoder = LabelEncoder()

        y_train_encoded = (
            label_encoder.fit_transform(
                y_train
            )
        )

        # Validation may contain a class that was not
        # present in very early training data.
        known_classes = set(
            label_encoder.classes_
        )

        valid_indexes = [
            i
            for i, label in enumerate(y_validation)
            if label in known_classes
        ]

        if not valid_indexes:
            continue

        X_validation_filtered = [
            X_validation[i]
            for i in valid_indexes
        ]

        y_validation_filtered = [
            y_validation[i]
            for i in valid_indexes
        ]

        model = create_xgboost()

        model.fit(
            X_train,
            y_train_encoded
        )

        encoded_predictions = model.predict(
            X_validation_filtered
        )

        predictions = (
            label_encoder.inverse_transform(
                encoded_predictions.astype(int)
            )
        )

        score = f1_score(
            y_validation_filtered,
            predictions,
            average="macro",
            zero_division=0
        )

        fold_scores.append(score)

        print(
            f"XGB Fold {index} "
            f"Macro F1: {score:.4f}"
        )

    return fold_scores


# =========================================================
# SPLIT CHECK
# =========================================================

def print_final_split_check(
    train_samples,
    test_samples
):

    print()
    print("=" * 60)
    print("FINAL TEMPORAL SPLIT CHECK")
    print("=" * 60)

    keyword_ids = sorted(
        set(
            sample["keyword_id"]
            for sample in train_samples
        )
    )

    for keyword_id in keyword_ids:

        keyword_train = [
            sample
            for sample in train_samples
            if sample["keyword_id"] == keyword_id
        ]

        keyword_test = [
            sample
            for sample in test_samples
            if sample["keyword_id"] == keyword_id
        ]

        if not keyword_train or not keyword_test:
            continue

        keyword = keyword_train[0]["keyword"]

        last_train = max(
            keyword_train,
            key=lambda x: x["window_end"]
        )

        first_test = min(
            keyword_test,
            key=lambda x: x["window_start"]
        )

        print(
            f"{keyword}: "
            f"Train End="
            f"{last_train['window_end'].date()} | "
            f"Test Start="
            f"{first_test['window_start'].date()}"
        )


# =========================================================
# MAIN TRAINING PIPELINE
# =========================================================

def train_validate_and_test():

    dataset, _ = build_ml_dataset()

    train_samples, test_samples = (
        temporal_train_test_split(
            dataset
        )
    )

    print("=" * 60)
    print("FINAL TRAIN / TEST SPLIT")
    print("=" * 60)

    print(
        f"Total Dataset: {len(dataset)}"
    )

    print(
        f"Training Samples: "
        f"{len(train_samples)}"
    )

    print(
        f"Final Test Samples: "
        f"{len(test_samples)}"
    )

    print()
    print("Training Distribution:")
    print(
        dict(
            Counter(
                sample["label"]
                for sample in train_samples
            )
        )
    )

    print()
    print("Final Test Distribution:")
    print(
        dict(
            Counter(
                sample["label"]
                for sample in test_samples
            )
        )
    )

    print_final_split_check(
        train_samples,
        test_samples
    )

    # =====================================================
    # TEMPORAL VALIDATION
    # =====================================================

    folds = create_temporal_validation_folds(
        train_samples
    )

    print()
    print("=" * 60)
    print("TEMPORAL VALIDATION")
    print("=" * 60)

    print()
    print("Random Forest:")

    rf_scores = validate_random_forest(
        folds
    )

    print()
    print("XGBoost:")

    xgb_scores = validate_xgboost(
        folds
    )

    if not rf_scores or not xgb_scores:
        raise ValueError(
            "Temporal validation produced no valid scores."
        )

    rf_mean = float(
        np.mean(rf_scores)
    )

    xgb_mean = float(
        np.mean(xgb_scores)
    )

    print()
    print("=" * 60)
    print("VALIDATION SUMMARY")
    print("=" * 60)

    print(
        f"Random Forest Mean Macro F1: "
        f"{rf_mean:.4f}"
    )

    print(
        f"XGBoost Mean Macro F1: "
        f"{xgb_mean:.4f}"
    )

    # =====================================================
    # SELECT MODEL
    # =====================================================

    if rf_mean >= xgb_mean:
        best_model_name = "Random Forest"
    else:
        best_model_name = "XGBoost"

    print()
    print("=" * 60)
    print("SELECTED MODEL")
    print("=" * 60)

    print(best_model_name)

    # =====================================================
    # TRAIN SELECTED MODEL ON ALL TRAINING DATA
    # =====================================================

    X_train, y_train = samples_to_xy(
        train_samples
    )

    X_test, y_test = samples_to_xy(
        test_samples
    )

    final_label_encoder = None

    if best_model_name == "Random Forest":

        best_model = create_random_forest()

        best_model.fit(
            X_train,
            y_train
        )

        final_predictions = (
            best_model.predict(
                X_test
            )
        )

    else:

        final_label_encoder = LabelEncoder()

        y_train_encoded = (
            final_label_encoder.fit_transform(
                y_train
            )
        )

        best_model = create_xgboost()

        best_model.fit(
            X_train,
            y_train_encoded
        )

        encoded_predictions = (
            best_model.predict(
                X_test
            )
        )

        final_predictions = (
            final_label_encoder.inverse_transform(
                encoded_predictions.astype(int)
            )
        )

    # =====================================================
    # FINAL TEST - ONE FINAL EVALUATION
    # =====================================================

    final_results = evaluate_predictions(
        best_model_name,
        y_test,
        final_predictions
    )

    return {
        "best_model_name":
            best_model_name,

        "best_model":
            best_model,

        "label_encoder":
            final_label_encoder,

        "rf_validation_scores":
            rf_scores,

        "xgb_validation_scores":
            xgb_scores,

        "rf_validation_mean":
            rf_mean,

        "xgb_validation_mean":
            xgb_mean,

        "final_test_results":
            final_results,

        "train_samples":
            train_samples,

        "test_samples":
            test_samples
    }