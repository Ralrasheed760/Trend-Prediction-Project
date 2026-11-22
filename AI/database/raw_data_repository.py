
import json
from datetime import datetime, timezone

from database.db_connection import get_connection


def raw_data_exists(data_source_id, external_id):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT COUNT(*)
            FROM RawData
            WHERE dataSourceId = ? AND externalId = ?
            """,
            data_source_id,
            external_id
        )

        count = cursor.fetchone()[0]

        return count > 0

    finally:
        connection.close()


def save_raw_data(
    data_source_id,
    external_id,
    text_content,
    timestamp,
    engagement,
    raw_payload,
    category_id
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        INSERT INTO RawData
        (
            dataSourceId,
            externalId,
            textContent,
            timestamp,
            engagement,
            collectedAt,
            rawPayload,
            categoryId
        )
        VALUES (?, ?, ?, ?, ?, ?, ?, ?)
        """

        cursor.execute(
            query,
            data_source_id,
            external_id,
            text_content,
            timestamp,
            engagement,
            datetime.now(timezone.utc).replace(tzinfo=None),
            json.dumps(raw_payload),
            category_id
        )

        connection.commit()

    finally:
        connection.close()


def get_unprocessed_raw_data(
    limit=5,
    keyword=None,
    category_id=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        SELECT TOP (?)
            r.rawDataId,
            r.dataSourceId,
            r.textContent,
            r.engagement,
            r.timestamp,
            r.categoryId,
            r.rawPayload
        FROM RawData r
        WHERE r.textContent IS NOT NULL
          AND NOT EXISTS (
              SELECT 1
              FROM ProcessedData p
              WHERE p.rawDataId = r.rawDataId
          )
        """

        params = [limit]

        if keyword is not None:
            query += """
              AND JSON_VALUE(r.rawPayload, '$.keyword') = ?
            """
            params.append(keyword)

        if category_id is not None:
            query += """
              AND r.categoryId = ?
            """
            params.append(category_id)

        query += """
        ORDER BY r.collectedAt ASC
        """

        cursor.execute(query, *params)

        rows = cursor.fetchall()

        return rows

    finally:
        connection.close()
