from database.db_connection import get_connection


# ==================================================
# Google Trends
# ==================================================
def calculate_google_trends_features():
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                r.rawDataId,
                r.engagement,
                r.[timestamp],
                JSON_VALUE(r.rawPayload, '$.keyword') AS keyword
            FROM RawData r
            INNER JOIN ProcessedData p
                ON p.rawDataId = r.rawDataId
            WHERE r.dataSourceId = 1
              AND r.engagement IS NOT NULL
              AND JSON_VALUE(r.rawPayload, '$.keyword') IS NOT NULL
            ORDER BY
                JSON_VALUE(r.rawPayload, '$.keyword'),
                r.[timestamp]
            """
        )

        rows = cursor.fetchall()

        updated_count = 0
        previous_by_keyword = {}

        for row in rows:
            keyword = row.keyword
            current_interest = float(row.engagement)

            # Google Trends interest index (0-100)
            volume = int(current_interest)

            previous_interest = previous_by_keyword.get(keyword)

            if previous_interest is None:
                velocity = 0.0
            else:
                velocity = (
                    current_interest - previous_interest
                )

            cursor.execute(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    velocity = ?
                WHERE rawDataId = ?
                """,
                volume,
                round(velocity, 4),
                row.rawDataId
            )

            previous_by_keyword[keyword] = current_interest
            updated_count += 1

        connection.commit()

        return {
            "updated": updated_count
        }

    finally:
        connection.close()


# ==================================================
# News API
# ==================================================
def calculate_news_features():
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                r.rawDataId,
                r.[timestamp],
                JSON_VALUE(r.rawPayload, '$.keyword') AS keyword
            FROM RawData r
            INNER JOIN ProcessedData p
                ON p.rawDataId = r.rawDataId
            WHERE r.dataSourceId = 2
              AND JSON_VALUE(r.rawPayload, '$.keyword') IS NOT NULL
            ORDER BY
                JSON_VALUE(r.rawPayload, '$.keyword'),
                r.[timestamp]
            """
        )

        rows = cursor.fetchall()

        # ------------------------------------------
        # Count articles per keyword per day
        # ------------------------------------------
        daily_counts = {}

        for row in rows:
            keyword = row.keyword
            article_date = row.timestamp.date()

            key = (
                keyword,
                article_date
            )

            daily_counts[key] = (
                daily_counts.get(key, 0) + 1
            )

        # ------------------------------------------
        # Calculate daily velocity per keyword
        # ------------------------------------------
        daily_velocity = {}

        keywords_dates = {}

        for keyword, article_date in daily_counts:
            if keyword not in keywords_dates:
                keywords_dates[keyword] = []

            keywords_dates[keyword].append(
                article_date
            )

        for keyword, dates in keywords_dates.items():
            sorted_dates = sorted(set(dates))

            previous_volume = None

            for article_date in sorted_dates:
                volume = daily_counts[
                    (keyword, article_date)
                ]

                if previous_volume is None:
                    velocity = 0.0
                else:
                    velocity = (
                        volume - previous_volume
                    )

                daily_velocity[
                    (keyword, article_date)
                ] = velocity

                previous_volume = volume

        # ------------------------------------------
        # Save features to every article record
        # ------------------------------------------
        updated_count = 0

        for row in rows:
            keyword = row.keyword
            article_date = row.timestamp.date()

            volume = daily_counts[
                (keyword, article_date)
            ]

            velocity = daily_velocity[
                (keyword, article_date)
            ]

            cursor.execute(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    velocity = ?
                WHERE rawDataId = ?
                """,
                volume,
                round(velocity, 4),
                row.rawDataId
            )

            updated_count += 1

        connection.commit()

        return {
            "updated": updated_count
        }

    finally:
        connection.close()


# ==================================================
# YouTube
# ==================================================
def calculate_youtube_features():
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                r.rawDataId,
                TRY_CONVERT(
                    BIGINT,
                    JSON_VALUE(
                        r.rawPayload,
                        '$.viewCount'
                    )
                ) AS viewCount,
                TRY_CONVERT(
                    BIGINT,
                    JSON_VALUE(
                        r.rawPayload,
                        '$.likeCount'
                    )
                ) AS likeCount,
                TRY_CONVERT(
                    BIGINT,
                    JSON_VALUE(
                        r.rawPayload,
                        '$.commentCount'
                    )
                ) AS commentCount
            FROM RawData r
            INNER JOIN ProcessedData p
                ON p.rawDataId = r.rawDataId
            WHERE r.dataSourceId = 4
            """
        )

        rows = cursor.fetchall()

        updated_count = 0

        for row in rows:
            views = int(row.viewCount or 0)
            likes = int(row.likeCount or 0)
            comments = int(row.commentCount or 0)

            # YouTube volume = views
            volume = views

            # Engagement rate (%)
            if views > 0:
                engagement = (
                    (likes + comments)
                    / views
                ) * 100
            else:
                engagement = 0.0

            cursor.execute(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    engagement = ?
                WHERE rawDataId = ?
                """,
                volume,
                round(engagement, 4),
                row.rawDataId
            )

            updated_count += 1

        connection.commit()

        return {
            "updated": updated_count
        }

    finally:
        connection.close()


# ==================================================
# Complete Feature Engineering
# ==================================================
def calculate_all_features():
    """
    Calculate source-specific features for all
    processed records, across all categories and
    all keywords currently stored in RawData.
    """

    google_result = (
        calculate_google_trends_features()
    )

    news_result = (
        calculate_news_features()
    )

    youtube_result = (
        calculate_youtube_features()
    )

    return {
        "google_trends": google_result["updated"],
        "news_api": news_result["updated"],
        "youtube": youtube_result["updated"],
        "total_updated": (
            google_result["updated"]
            + news_result["updated"]
            + youtube_result["updated"]
        )
    }