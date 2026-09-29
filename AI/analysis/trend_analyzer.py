from database.db_connection import get_connection
from database.data_source_repository import get_active_primary_sources


# ==================================================
# Get processed trend data for any keyword/category
# ==================================================
def get_trend_data(keyword, category_id):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        SELECT
            r.rawDataId,
            r.dataSourceId,
            ds.sourceName,
            r.[timestamp],
            p.engagement,
            r.categoryId,
            JSON_VALUE(r.rawPayload, '$.keyword') AS searchKeyword,
            p.sentiment,
            p.relevanceScore,
            p.volume,
            p.velocity
        FROM RawData r
        INNER JOIN ProcessedData p
            ON p.rawDataId = r.rawDataId
        INNER JOIN DataSource ds
            ON ds.dataSourceId = r.dataSourceId
        WHERE r.categoryId = ?
          AND JSON_VALUE(r.rawPayload, '$.keyword') = ?
        ORDER BY r.[timestamp] ASC
        """

        cursor.execute(
            query,
            category_id,
            keyword
        )

        return cursor.fetchall()

    finally:
        connection.close()


# ==================================================
# Growth Rate
# ==================================================
def calculate_growth_rate(rows):
    """
    Calculate growth using the Google Trends
    time-series for the requested keyword.
    """

    google_rows = [
        row for row in rows
        if row.sourceName == "Google Trends"
        and row.volume is not None
    ]

    if len(google_rows) < 2:
        return 0.0

    first_volume = float(
        google_rows[0].volume
    )

    last_volume = float(
        google_rows[-1].volume
    )

    if first_volume == 0:
        return 0.0

    growth_rate = (
        (last_volume - first_volume)
        / first_volume
    ) * 100

    return round(
        growth_rate,
        4
    )


# ==================================================
# Aggregate Trend Features
# ==================================================
def calculate_trend_features(rows):
    """
    Aggregate source-level ProcessedData into
    trend-level features for one keyword.
    """

    if not rows:
        return {
            "growth_rate": 0.0,
            "volume": 0.0,
            "velocity": 0.0,
            "engagement": 0.0,
            "sentiment_score": 0.0,
            "relevance_score": 0.0
        }

    # --------------------------------------------------
    # 1. Growth
    # Google Trends historical interest
    # --------------------------------------------------
    growth_rate = calculate_growth_rate(
        rows
    )

    # --------------------------------------------------
    # 2. Volume + Velocity
    # Google Trends provides the main time-series signal
    # --------------------------------------------------
    google_rows = [
        row for row in rows
        if row.sourceName == "Google Trends"
        and row.volume is not None
    ]

    if google_rows:
        # Latest Google Trends interest value
        volume = float(
            google_rows[-1].volume
        )

        velocities = [
            float(row.velocity)
            for row in google_rows
            if row.velocity is not None
        ]

        velocity = (
            sum(velocities)
            / len(velocities)
            if velocities
            else 0.0
        )

    else:
        volume = 0.0
        velocity = 0.0

    # --------------------------------------------------
    # 3. Engagement
    # Use sources that actually provide engagement.
    # Currently this is YouTube.
    # --------------------------------------------------
    engagement_values = [
        float(row.engagement)
        for row in rows
        if row.engagement is not None
        and row.sourceName != "Google Trends"
    ]

    engagement = (
        sum(engagement_values)
        / len(engagement_values)
        if engagement_values
        else 0.0
    )

    # --------------------------------------------------
    # 4. Sentiment
    #
    # Google Trends does not contain meaningful textual
    # content for sentiment. Its textContent is normally
    # only the searched keyword.
    #
    # Therefore sentiment comes from textual sources:
    # News API + YouTube (+ Reddit if available later).
    # --------------------------------------------------
    sentiment_map = {
        "Positive": 1.0,
        "Neutral": 0.0,
        "Negative": -1.0
    }

    sentiment_values = [
        sentiment_map.get(
            row.sentiment,
            0.0
        )
        for row in rows
        if row.sourceName != "Google Trends"
        and row.sentiment is not None
    ]

    sentiment_score = (
        sum(sentiment_values)
        / len(sentiment_values)
        if sentiment_values
        else 0.0
    )

    # --------------------------------------------------
    # 5. Semantic Relevance
    #
    # Google Trends is excluded because its stored text
    # is the searched keyword itself. Comparing a keyword
    # with itself would artificially produce relevance
    # values close to 1.
    #
    # Relevance therefore comes from textual evidence:
    # News API + YouTube (+ Reddit if available later).
    # --------------------------------------------------
    relevance_values = [
        float(row.relevanceScore)
        for row in rows
        if row.sourceName != "Google Trends"
        and row.relevanceScore is not None
    ]

    relevance_score = (
        sum(relevance_values)
        / len(relevance_values)
        if relevance_values
        else 0.0
    )

    return {
        "growth_rate": round(
            growth_rate,
            4
        ),
        "volume": round(
            volume,
            4
        ),
        "velocity": round(
            velocity,
            4
        ),
        "engagement": round(
            engagement,
            4
        ),
        "sentiment_score": round(
            sentiment_score,
            4
        ),
        "relevance_score": round(
            relevance_score,
            4
        )
    }


# ==================================================
# Historical Behavior
# ==================================================
def calculate_historical_behavior(rows):
    """
    Calculate average historical relative change
    using Google Trends time-series data.
    """

    google_rows = [
        row for row in rows
        if row.sourceName == "Google Trends"
        and row.volume is not None
    ]

    if len(google_rows) < 2:
        return 0.0

    volumes = [
        float(row.volume)
        for row in google_rows
    ]

    changes = []

    for i in range(
        1,
        len(volumes)
    ):
        previous = volumes[i - 1]
        current = volumes[i]

        if previous != 0:
            change = (
                current - previous
            ) / previous

            changes.append(
                change
            )

    if not changes:
        return 0.0

    historical_behavior = (
        sum(changes)
        / len(changes)
    )

    return round(
        historical_behavior,
        4
    )


# ==================================================
# Utility for Trend Score normalization
# ==================================================
def clamp(
    value,
    minimum=0.0,
    maximum=1.0
):
    return max(
        minimum,
        min(
            value,
            maximum
        )
    )


# ==================================================
# Trend Score
# ==================================================
def calculate_trend_score(rows):
    """
    Calculate a normalized composite Trend Score
    from the seven required trend features.
    """

    if not rows:
        return 0.0

    features = calculate_trend_features(
        rows
    )

    historical_behavior = (
        calculate_historical_behavior(
            rows
        )
    )

    # --------------------------------------------------
    # 1. Growth normalization
    #
    # -100% or lower -> 0
    # 0%             -> 0.5
    # +100% or higher -> 1
    # --------------------------------------------------
    growth_normalized = clamp(
        (
            features["growth_rate"]
            + 100.0
        ) / 200.0
    )

    # --------------------------------------------------
    # 2. Volume normalization
    #
    # Google Trends interest already ranges 0-100.
    # --------------------------------------------------
    volume_normalized = clamp(
        features["volume"]
        / 100.0
    )

    # --------------------------------------------------
    # 3. Velocity normalization
    #
    # -100 -> 0
    # 0    -> 0.5
    # +100 -> 1
    # --------------------------------------------------
    velocity_normalized = clamp(
        (
            features["velocity"]
            + 100.0
        ) / 200.0
    )

    # --------------------------------------------------
    # 4. Engagement normalization
    #
    # Engagement is stored as a percentage.
    # --------------------------------------------------
    engagement_normalized = clamp(
        features["engagement"]
        / 100.0
    )

    # --------------------------------------------------
    # 5. Sentiment normalization
    #
    # -1 -> 0
    # 0  -> 0.5
    # +1 -> 1
    # --------------------------------------------------
    sentiment_normalized = clamp(
        (
            features["sentiment_score"]
            + 1.0
        ) / 2.0
    )

    # --------------------------------------------------
    # 6. Relevance normalization
    #
    # Sentence-Transformers relevance is already
    # approximately on a 0-1 scale.
    # --------------------------------------------------
    relevance_normalized = clamp(
        features["relevance_score"]
    )

    # --------------------------------------------------
    # 7. Historical Behavior normalization
    #
    # -1 -> 0
    # 0  -> 0.5
    # +1 -> 1
    # --------------------------------------------------
    historical_normalized = clamp(
        (
            historical_behavior
            + 1.0
        ) / 2.0
    )

    # --------------------------------------------------
    # Weighted Trend Score
    # --------------------------------------------------
    score = (
        growth_normalized * 0.25
        + volume_normalized * 0.20
        + velocity_normalized * 0.15
        + engagement_normalized * 0.10
        + sentiment_normalized * 0.10
        + relevance_normalized * 0.10
        + historical_normalized * 0.10
    )

    return round(
        score,
        4
    )


# ==================================================
# Cross-source Validation
# ==================================================
def validate_cross_source(rows):
    """
    Validate a trend using the currently Active
    Primary sources configured in DataSource.

    A trend is validated when evidence exists from
    at least two independent active primary sources.
    """

    active_primary_sources = get_active_primary_sources()

    active_source_names = {
        row.sourceName
        for row in active_primary_sources
    }

    if not rows:
        return {
            "active_primary_sources": len(active_source_names),
            "sources_with_evidence": 0,
            "source_names": [],
            "is_validated": False
        }

    sources_with_evidence = set()

    for row in rows:
        if (
            row.sourceName in active_source_names
            and row.relevanceScore is not None
        ):
            sources_with_evidence.add(
                row.sourceName
            )

    source_count = len(
        sources_with_evidence
    )

    is_validated = (
        source_count >= 2
    )

    return {
        "active_primary_sources": len(
            active_source_names
        ),
        "sources_with_evidence": source_count,
        "source_names": sorted(
            sources_with_evidence
        ),
        "is_validated": is_validated
    }