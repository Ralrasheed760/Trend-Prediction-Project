
from database.db_connection import get_connection


def build_keyword_filters(keyword=None, category_id=None):
    conditions = []
    params = []

    if keyword is not None:
        conditions.append(
            "JSON_VALUE(r.rawPayload, '$.keyword') = ?"
        )
        params.append(keyword)

    if category_id is not None:
        conditions.append("r.categoryId = ?")
        params.append(category_id)

    if not conditions:
        return "", []

    return " AND " + " AND ".join(conditions), params


# ==================================================
# Google Trends
# ==================================================

def calculate_google_trends_features(
    keyword=None,
    category_id=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        filters, params = build_keyword_filters(
            keyword,
            category_id
        )

        query = """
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
        """ + filters + """
            ORDER BY
                JSON_VALUE(r.rawPayload, '$.keyword'),
                r.[timestamp]
        """

        cursor.execute(query, *params)
        rows = cursor.fetchall()

        updates = []
        previous_by_keyword = {}

        for row in rows:
            current_keyword = row.keyword
            current_interest = float(row.engagement)

            volume = int(current_interest)

            previous_interest = previous_by_keyword.get(
                current_keyword
            )

            if previous_interest is None:
                velocity = 0.0
            else:
                velocity = (
                    current_interest - previous_interest
                )

            updates.append((
                volume,
                round(velocity, 4),
                row.rawDataId
            ))

            previous_by_keyword[current_keyword] = (
                current_interest
            )

        if updates:
            cursor.executemany(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    velocity = ?
                WHERE rawDataId = ?
                """,
                updates
            )

        connection.commit()

        return {
            "updated": len(updates)
        }

    finally:
        connection.close()


# ==================================================
# News API
# ==================================================

def calculate_news_features(
    keyword=None,
    category_id=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        filters, params = build_keyword_filters(
            keyword,
            category_id
        )

        query = """
            SELECT
                r.rawDataId,
                r.[timestamp],
                JSON_VALUE(r.rawPayload, '$.keyword') AS keyword
            FROM RawData r
            INNER JOIN ProcessedData p
                ON p.rawDataId = r.rawDataId
            WHERE r.dataSourceId = 2
              AND JSON_VALUE(r.rawPayload, '$.keyword') IS NOT NULL
        """ + filters + """
            ORDER BY
                JSON_VALUE(r.rawPayload, '$.keyword'),
                r.[timestamp]
        """

        cursor.execute(query, *params)
        rows = cursor.fetchall()

        daily_counts = {}

        for row in rows:
            current_keyword = row.keyword
            article_date = row.timestamp.date()

            key = (
                current_keyword,
                article_date
            )

            daily_counts[key] = (
                daily_counts.get(key, 0) + 1
            )

        daily_velocity = {}
        keywords_dates = {}

        for current_keyword, article_date in daily_counts:
            if current_keyword not in keywords_dates:
                keywords_dates[current_keyword] = []

            keywords_dates[current_keyword].append(
                article_date
            )

        for current_keyword, dates in keywords_dates.items():
            sorted_dates = sorted(set(dates))

            previous_volume = None

            for article_date in sorted_dates:
                volume = daily_counts[
                    (current_keyword, article_date)
                ]

                if previous_volume is None:
                    velocity = 0.0
                else:
                    velocity = (
                        volume - previous_volume
                    )

                daily_velocity[
                    (current_keyword, article_date)
                ] = velocity

                previous_volume = volume

        updates = []

        for row in rows:
            current_keyword = row.keyword
            article_date = row.timestamp.date()

            volume = daily_counts[
                (current_keyword, article_date)
            ]

            velocity = daily_velocity[
                (current_keyword, article_date)
            ]

            updates.append((
                volume,
                round(velocity, 4),
                row.rawDataId
            ))

        if updates:
            cursor.executemany(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    velocity = ?
                WHERE rawDataId = ?
                """,
                updates
            )

        connection.commit()

        return {
            "updated": len(updates)
        }

    finally:
        connection.close()


# ==================================================
# YouTube
# ==================================================

def calculate_youtube_features(
    keyword=None,
    category_id=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        filters, params = build_keyword_filters(
            keyword,
            category_id
        )

        query = """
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
        """ + filters

        cursor.execute(query, *params)
        rows = cursor.fetchall()

        updates = []

        for row in rows:
            views = int(row.viewCount or 0)
            likes = int(row.likeCount or 0)
            comments = int(row.commentCount or 0)

            volume = views

            if views > 0:
                engagement = (
                    (likes + comments) / views
                ) * 100
            else:
                engagement = 0.0

            updates.append((
                volume,
                round(engagement, 4),
                row.rawDataId
            ))

        if updates:
            cursor.executemany(
                """
                UPDATE ProcessedData
                SET
                    volume = ?,
                    engagement = ?
                WHERE rawDataId = ?
                """,
                updates
            )

        connection.commit()

        return {
            "updated": len(updates)
        }

    finally:
        connection.close()


# ==================================================
# Complete Feature Engineering
# ==================================================

def calculate_all_features(
    keyword=None,
    category_id=None
):
    google_result = calculate_google_trends_features(
        keyword=keyword,
        category_id=category_id
    )

    news_result = calculate_news_features(
        keyword=keyword,
        category_id=category_id
    )

    youtube_result = calculate_youtube_features(
        keyword=keyword,
        category_id=category_id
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
