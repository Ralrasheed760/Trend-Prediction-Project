from datetime import datetime, timezone

from database.db_connection import get_connection


# ==================================================
# Update Data Source Status
# ==================================================
def update_data_source_status(
    data_source_id,
    status,
    error_message=None
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        UPDATE DataSource
        SET
            status = ?,
            lastCheckedAt = ?,
            lastError = ?
        WHERE dataSourceId = ?
        """

        cursor.execute(
            query,
            status,
            datetime.now(timezone.utc).replace(tzinfo=None),
            error_message,
            data_source_id
        )

        connection.commit()

    finally:
        connection.close()


# ==================================================
# Get Active Primary Data Sources
# ==================================================
def get_active_primary_sources():
    """
    Return all data sources that are currently
    configured as Primary and Active.

    The validation logic therefore depends on the
    database configuration instead of hard-coded
    source names in Python.
    """

    connection = get_connection()

    try:
        cursor = connection.cursor()

        query = """
        SELECT
            dataSourceId,
            sourceName,
            sourceType,
            sourceRole,
            status
        FROM DataSource
        WHERE sourceRole = 'Primary'
          AND status = 'Active'
        ORDER BY dataSourceId
        """

        cursor.execute(query)

        return cursor.fetchall()

    finally:
        connection.close()