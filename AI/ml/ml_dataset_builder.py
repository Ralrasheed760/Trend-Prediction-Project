from database.db_connection import get_connection
from database.keyword_repository import get_active_keywords

PAST_WINDOW_DAYS = 14
FUTURE_WINDOW_DAYS = 7
LABEL_THRESHOLD = 5.0


def get_google_trends_rows(keyword, category_id):
    """
    Returns Google Trends rows for one keyword in chronological order.
    Google Trends is dataSourceId = 1.
    """

    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                r.rawDataId,
                r.timestamp,
                p.volume,
                p.velocity
            FROM RawData r
            INNER JOIN ProcessedData p
                ON r.rawDataId = p.rawDataId
            WHERE
                r.dataSourceId = 1
                AND r.categoryId = ?
                AND JSON_VALUE(r.rawPayload, '$.keyword') = ?
                AND p.volume IS NOT NULL
            ORDER BY r.timestamp ASC
            """,
            category_id,
            keyword
        )

        return cursor.fetchall()

    finally:
        connection.close()


def get_context_features(keyword, category_id, start_date, end_date):
    """
    Gets Engagement, Sentiment and Relevance using only records
    available inside the past window.

    No records after end_date are used.
    """

    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                p.engagement,
                p.sentiment,
                p.relevanceScore
            FROM RawData r
            INNER JOIN ProcessedData p
                ON r.rawDataId = p.rawDataId
            WHERE
                r.categoryId = ?
                AND JSON_VALUE(r.rawPayload, '$.keyword') = ?
                AND r.dataSourceId IN (2, 4)
                AND r.timestamp >= ?
                AND r.timestamp <= ?
            """,
            category_id,
            keyword,
            start_date,
            end_date
        )

        rows = cursor.fetchall()

    finally:
        connection.close()

    engagements = []
    sentiments = []
    relevances = []

    sentiment_map = {
        "Positive": 1.0,
        "Neutral": 0.0,
        "Negative": -1.0
    }

    for row in rows:

        if row.engagement is not None:
            engagements.append(float(row.engagement))

        if row.sentiment is not None:
            sentiment_value = sentiment_map.get(
                str(row.sentiment).strip().title()
            )

            if sentiment_value is not None:
                sentiments.append(sentiment_value)

        if row.relevanceScore is not None:
            relevances.append(float(row.relevanceScore))

    engagement = (
        sum(engagements) / len(engagements)
        if engagements else 0.0
    )

    sentiment = (
        sum(sentiments) / len(sentiments)
        if sentiments else 0.0
    )

    relevance = (
        sum(relevances) / len(relevances)
        if relevances else 0.0
    )

    return {
        "engagement": engagement,
        "sentiment": sentiment,
        "relevance": relevance
    }


def calculate_growth(values):
    """
    Percentage growth from first value to last value.
    """

    if not values:
        return 0.0

    first_value = float(values[0])
    last_value = float(values[-1])

    if first_value == 0:
        return 0.0

    return ((last_value - first_value) / first_value) * 100.0


def calculate_historical_behavior(values):
    """
    Average relative change between consecutive observations.
    """

    if len(values) < 2:
        return 0.0

    changes = []

    for index in range(1, len(values)):

        previous = float(values[index - 1])
        current = float(values[index])

        if previous == 0:
            continue

        change = (current - previous) / previous
        changes.append(change)

    if not changes:
        return 0.0

    return sum(changes) / len(changes)


def create_label(future_values):
    """
    Creates the target label using future Google Trends movement.
    """

    future_growth = calculate_growth(future_values)

    if future_growth > LABEL_THRESHOLD:
        label = "Increasing"

    elif future_growth < -LABEL_THRESHOLD:
        label = "Decreasing"

    else:
        label = "Stable"

    return label, future_growth


def build_keyword_samples(keyword_id, keyword, category_id):
    """
    Builds time-series ML samples for one keyword.
    """

    rows = get_google_trends_rows(
        keyword=keyword,
        category_id=category_id
    )

    minimum_required = PAST_WINDOW_DAYS + FUTURE_WINDOW_DAYS

    if len(rows) < minimum_required:
        return []

    samples = []

    last_start_index = (
        len(rows)
        - PAST_WINDOW_DAYS
        - FUTURE_WINDOW_DAYS
        + 1
    )

    for start_index in range(last_start_index):

        past_rows = rows[
            start_index:
            start_index + PAST_WINDOW_DAYS
        ]

        future_rows = rows[
            start_index + PAST_WINDOW_DAYS:
            start_index + PAST_WINDOW_DAYS + FUTURE_WINDOW_DAYS
        ]

        past_values = [
            float(row.volume)
            for row in past_rows
            if row.volume is not None
        ]

        future_values = [
            float(row.volume)
            for row in future_rows
            if row.volume is not None
        ]

        if (
            len(past_values) != PAST_WINDOW_DAYS
            or len(future_values) != FUTURE_WINDOW_DAYS
        ):
            continue

        window_start = past_rows[0].timestamp
        window_end = past_rows[-1].timestamp

        # Google Trends features
        volume = past_values[-1]

        growth = calculate_growth(past_values)

        velocities = [
            float(row.velocity)
            for row in past_rows
            if row.velocity is not None
        ]

        velocity = (
            sum(velocities) / len(velocities)
            if velocities else 0.0
        )

        historical_behavior = calculate_historical_behavior(
            past_values
        )

        # News + YouTube context.
        # Only records inside the past window are allowed.
        context = get_context_features(
            keyword=keyword,
            category_id=category_id,
            start_date=window_start,
            end_date=window_end
        )

        label, future_growth = create_label(
            future_values
        )

        samples.append(
            {
                "keyword_id": int(keyword_id),
                "keyword": keyword,
                "category_id": int(category_id),

                "window_start": window_start,
                "window_end": window_end,

                "volume": round(volume, 4),
                "growth": round(growth, 4),
                "velocity": round(velocity, 4),

                "engagement": round(
                    context["engagement"], 4
                ),

                "sentiment": round(
                    context["sentiment"], 4
                ),

                "relevance": round(
                    context["relevance"], 4
                ),

                "historical_behavior": round(
                    historical_behavior, 4
                ),

                "future_growth": round(
                    future_growth, 4
                ),

                "label": label
            }
        )

    return samples


def build_ml_dataset():
    """
    Builds the complete ML dataset for all active keywords.
    """

    keywords = get_active_keywords()

    dataset = []

    keyword_summary = []

    for row in keywords:

        keyword_id = row.keywordId
        keyword = row.keyword
        category_id = row.categoryId

        try:

            samples = build_keyword_samples(
                keyword_id=keyword_id,
                keyword=keyword,
                category_id=category_id
            )

            dataset.extend(samples)

            keyword_summary.append(
                {
                    "keyword": keyword,
                    "samples": len(samples)
                }
            )

        except Exception as error:

            keyword_summary.append(
                {
                    "keyword": keyword,
                    "samples": 0,
                    "error": str(error)
                }
            )

    return dataset, keyword_summary


def get_label_distribution(dataset):

    distribution = {
        "Increasing": 0,
        "Stable": 0,
        "Decreasing": 0
    }

    for sample in dataset:

        label = sample["label"]

        if label in distribution:
            distribution[label] += 1

    return distribution