from analysis.trend_analyzer import (
    get_trend_data,
    calculate_trend_features,
    calculate_historical_behavior,
    calculate_trend_score,
    validate_cross_source
)

from database.keyword_repository import get_active_keywords
from database.trend_repository import save_or_update_trend
from database.trend_evidence_repository import save_trend_evidence


# ==================================================
# Analyze One Keyword
# ==================================================
def analyze_keyword(keyword, category_id):
    """
    Analyze one keyword using its processed data.

    Calculates:
    - Seven trend features
    - Trend Score
    - Cross-source validation

    Then:
    - Creates or updates the current Trend
    - Creates or updates TrendEvidence
    """

    # ==================================================
    # Get Processed Trend Data
    # ==================================================
    rows = get_trend_data(
        keyword=keyword,
        category_id=category_id
    )

    if not rows:
        return {
            "keyword": keyword,
            "category_id": category_id,
            "status": "skipped",
            "reason": "No processed data"
        }

    # ==================================================
    # 1. Trend Features
    # ==================================================
    features = calculate_trend_features(
        rows
    )

    historical_behavior = (
        calculate_historical_behavior(
            rows
        )
    )

    # ==================================================
    # 2. Trend Score
    # ==================================================
    trend_score = calculate_trend_score(
        rows
    )

    # ==================================================
    # 3. Cross-Source Validation
    # ==================================================
    validation = validate_cross_source(
        rows
    )

    if validation["is_validated"]:
        validation_status = "Validated"
    else:
        validation_status = "Pending"

    # ==================================================
    # 4. Save / Update Trend
    # ==================================================
    database_result = save_or_update_trend(
        category_id=category_id,
        name=keyword,
        growth_rate=features["growth_rate"],
        sentiment_score=features["sentiment_score"],
        validation_status=validation_status,
        trend_score=trend_score
    )

    # ==================================================
    # 5. Save / Update Trend Evidence
    # ==================================================
    saved_evidence_sources = save_trend_evidence(
        trend_id=database_result["trend_id"],
        rows=rows
    )

    # ==================================================
    # 6. Return Complete Analysis Result
    # ==================================================
    return {
        "keyword": keyword,
        "category_id": category_id,
        "records": len(rows),

        # Trend Features
        "growth_rate": features["growth_rate"],
        "volume": features["volume"],
        "velocity": features["velocity"],
        "engagement": features["engagement"],
        "sentiment_score": features["sentiment_score"],
        "relevance_score": features["relevance_score"],
        "historical_behavior": historical_behavior,

        # Trend Score
        "trend_score": trend_score,

        # Cross-Source Validation
        "active_primary_sources":
            validation["active_primary_sources"],

        "sources_with_evidence":
            validation["sources_with_evidence"],

        "evidence_source_names":
            validation["source_names"],

        "validation_status":
            validation_status,

        # Database
        "trend_id":
            database_result["trend_id"],

        "database_action":
            database_result["action"],

        "saved_evidence_sources":
            saved_evidence_sources,

        "status": "success"
    }


# ==================================================
# Analyze All Active Keywords
# ==================================================
def analyze_all_active_keywords():
    """
    Analyze every Active Keyword stored in the database.

    Keywords and categories are retrieved dynamically
    from the Keyword table.

    Keywords without ProcessedData are skipped.
    A failure in one keyword does not stop the
    remaining keywords.
    """

    keywords = get_active_keywords()

    results = []

    for row in keywords:

        keyword_id = row.keywordId
        keyword = row.keyword
        category_id = row.categoryId

        try:
            result = analyze_keyword(
                keyword=keyword,
                category_id=category_id
            )

            result["keyword_id"] = keyword_id

            results.append(
                result
            )

        except Exception as error:

            results.append(
                {
                    "keyword_id": keyword_id,
                    "keyword": keyword,
                    "category_id": category_id,
                    "status": "error",
                    "error": str(error)
                }
            )

    return results