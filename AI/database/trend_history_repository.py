from database.db_connection import get_connection


def save_trend_history(
    trend_id,
    growth_rate,
    sentiment_score,
    confidence_score,
    engagement,
    volume,
    velocity,
    relevance_score,
    trend_score
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            INSERT INTO TrendHistory
            (
                trendId,
                growthRate,
                sentimentScore,
                confidenceScore,
                engagement,
                recordedAt,
                volume,
                velocity,
                relevanceScore,
                trendScore
            )
            VALUES
            (
                ?,
                ?,
                ?,
                ?,
                ?,
                SYSDATETIME(),
                ?,
                ?,
                ?,
                ?
            )
            """,
            (
                trend_id,
                growth_rate,
                sentiment_score,
                confidence_score,
                engagement,
                volume,
                velocity,
                relevance_score,
                trend_score
            )
        )

        connection.commit()

        return cursor.rowcount > 0

    finally:
        connection.close()