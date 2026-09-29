from datetime import datetime

from database.db_connection import get_connection


# ==================================================
# Save or Update Trend
# ==================================================
def save_or_update_trend(
    category_id,
    name,
    growth_rate,
    sentiment_score,
    validation_status,
    trend_score,
    description=None
):
    """
    Create a new Trend if it does not exist.

    If the same trend already exists in the same
    category, update its current analysis instead
    of creating a duplicate Trend row.

    Prediction and confidenceScore are not changed
    here because they belong to the ML stage.
    """

    connection = get_connection()

    try:
        cursor = connection.cursor()

        # ------------------------------------------
        # Check whether the trend already exists
        # ------------------------------------------
        cursor.execute(
            """
            SELECT TOP 1
                trendId
            FROM Trend
            WHERE categoryId = ?
              AND name = ?
            ORDER BY trendId DESC
            """,
            category_id,
            name
        )

        existing = cursor.fetchone()

        # ------------------------------------------
        # Update existing Trend
        # ------------------------------------------
        if existing:
            trend_id = existing.trendId

            cursor.execute(
                """
                UPDATE Trend
                SET
                    description = ?,
                    growthRate = ?,
                    sentimentScore = ?,
                    validationStatus = ?,
                    trendScore = ?
                WHERE trendId = ?
                """,
                description,
                growth_rate,
                sentiment_score,
                validation_status,
                trend_score,
                trend_id
            )

            action = "updated"

        # ------------------------------------------
        # Create new Trend
        # ------------------------------------------
        else:
            cursor.execute(
                """
                INSERT INTO Trend (
                    categoryId,
                    name,
                    description,
                    growthRate,
                    sentimentScore,
                    confidenceScore,
                    validationStatus,
                    createdAt,
                    trendScore,
                    prediction
                )
                OUTPUT INSERTED.trendId
                VALUES (
                    ?, ?, ?, ?, ?,
                    NULL, ?, ?, ?, NULL
                )
                """,
                category_id,
                name,
                description,
                growth_rate,
                sentiment_score,
                validation_status,
                datetime.utcnow(),
                trend_score
            )

            trend_id = cursor.fetchone()[0]

            action = "created"

        connection.commit()

        return {
            "trend_id": trend_id,
            "action": action
        }

    finally:
        connection.close()


# ==================================================
# Update Trend Prediction
# ==================================================
def update_trend_prediction(
    trend_id,
    prediction,
    confidence_score
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            UPDATE Trend
            SET
                prediction = ?,
                confidenceScore = ?
            WHERE trendId = ?
            """,
            (
                prediction,
                confidence_score,
                trend_id
            )
        )

        connection.commit()

        return cursor.rowcount > 0

    finally:
        connection.close()


# ==================================================
# Get Trend ID
# ==================================================
def get_trend_id(
    category_id,
    name
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT trendId
            FROM Trend
            WHERE categoryId = ?
              AND name = ?
            """,
            (
                category_id,
                name
            )
        )

        row = cursor.fetchone()

        if row is None:
            return None

        return row[0]

    finally:
        connection.close()


# ==================================================
# Get Current Trend Score
# ==================================================
def get_trend_score(
    trend_id
):
    """
    Return the current trendScore stored in Trend.
    """

    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT trendScore
            FROM Trend
            WHERE trendId = ?
            """,
            (
                trend_id,
            )
        )

        row = cursor.fetchone()

        if row is None:
            return None

        if row[0] is None:
            return None

        return float(row[0])

    finally:
        connection.close()


# ==================================================
# Get Trends by Category
# ==================================================
def get_trends_by_category(
    category_id,
    keyword=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        if keyword:
            cursor.execute(
                """
                SELECT
                    trendId,
                    categoryId,
                    name,
                    description,
                    growthRate,
                    sentimentScore,
                    confidenceScore,
                    validationStatus,
                    trendScore,
                    prediction
                FROM Trend
                WHERE categoryId = ?
                  AND name = ?
                ORDER BY name
                """,
                (
                    category_id,
                    keyword
                )
            )

        else:
            cursor.execute(
                """
                SELECT
                    trendId,
                    categoryId,
                    name,
                    description,
                    growthRate,
                    sentimentScore,
                    confidenceScore,
                    validationStatus,
                    trendScore,
                    prediction
                FROM Trend
                WHERE categoryId = ?
                ORDER BY name
                """,
                (
                    category_id,
                )
            )

        rows = cursor.fetchall()

        trends = []

        for row in rows:
            trends.append({
                "trendId": row[0],
                "categoryId": row[1],
                "name": row[2],
                "description": row[3],

                "growthRate":
                    float(row[4])
                    if row[4] is not None
                    else None,

                "sentimentScore":
                    float(row[5])
                    if row[5] is not None
                    else None,

                "confidenceScore":
                    float(row[6])
                    if row[6] is not None
                    else None,

                "validationStatus": row[7],

                "trendScore":
                    float(row[8])
                    if row[8] is not None
                    else None,

                "prediction": row[9]
            })

        return trends

    finally:
        connection.close()