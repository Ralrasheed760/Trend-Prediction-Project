from datetime import datetime, timezone

from database.db_connection import get_connection


def save_processed_data(
    raw_data_id,
    clean_text,
    keywords,
    sentiment,
    relevance_score
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        INSERT INTO ProcessedData
        (
            rawDataId,
            cleanText,
            keywords,
            sentiment,
            relevanceScore,
            processedAt
        )
        VALUES (?, ?, ?, ?, ?, ?)
        """

        cursor.execute(
            query,
            raw_data_id,
            clean_text,
            keywords,
            sentiment,
            relevance_score,
            datetime.now(timezone.utc).replace(tzinfo=None)
        )

        connection.commit()

    finally:
        connection.close()