from datetime import datetime, timezone

from database.db_connection import get_connection
from database.data_source_repository import get_active_primary_sources


def save_trend_evidence(trend_id, rows):
    """
    Save or update one evidence record for each
    Active Primary source that has evidence for
    the analyzed trend.

    Active Primary sources are retrieved dynamically
    from the DataSource table.
    """

    active_primary_sources = get_active_primary_sources()

    active_sources = {
        source.sourceName: source.dataSourceId
        for source in active_primary_sources
    }

    connection = get_connection()

    try:
        cursor = connection.cursor()

        saved_sources = []

        for source_name, data_source_id in active_sources.items():

            # ------------------------------------------
            # Get evidence rows for this source
            # ------------------------------------------
            source_rows = [
                row for row in rows
                if row.sourceName == source_name
                and row.relevanceScore is not None
            ]

            if not source_rows:
                continue

            # Rows from get_trend_data() are ordered
            # by timestamp ASC, so the last row is
            # the most recent available evidence.
            evidence_row = source_rows[-1]

            evidence_score = float(
                evidence_row.relevanceScore
            )

            checked_at = (
                datetime.now(timezone.utc)
                .replace(tzinfo=None)
            )

            # ------------------------------------------
            # Find ProcessedData ID
            # ------------------------------------------
            cursor.execute(
                """
                SELECT
                    processedDataId
                FROM ProcessedData
                WHERE rawDataId = ?
                """,
                evidence_row.rawDataId
            )

            processed_row = cursor.fetchone()

            if processed_row is None:
                continue

            processed_data_id = (
                processed_row.processedDataId
            )

            # ------------------------------------------
            # Check whether evidence already exists
            # for this Trend + Data Source
            # ------------------------------------------
            cursor.execute(
                """
                SELECT TOP 1
                    trendEvidenceId
                FROM TrendEvidence
                WHERE trendId = ?
                  AND dataSourceId = ?
                ORDER BY trendEvidenceId DESC
                """,
                trend_id,
                data_source_id
            )

            existing = cursor.fetchone()

            # ------------------------------------------
            # Update existing evidence
            # ------------------------------------------
            if existing:
                cursor.execute(
                    """
                    UPDATE TrendEvidence
                    SET
                        processedDataId = ?,
                        evidenceScore = ?,
                        checkedAt = ?
                    WHERE trendEvidenceId = ?
                    """,
                    processed_data_id,
                    evidence_score,
                    checked_at,
                    existing.trendEvidenceId
                )

            # ------------------------------------------
            # Create new evidence
            # ------------------------------------------
            else:
                cursor.execute(
                    """
                    INSERT INTO TrendEvidence (
                        trendId,
                        dataSourceId,
                        processedDataId,
                        evidenceScore,
                        checkedAt
                    )
                    VALUES (?, ?, ?, ?, ?)
                    """,
                    trend_id,
                    data_source_id,
                    processed_data_id,
                    evidence_score,
                    checked_at
                )

            saved_sources.append(
                source_name
            )

        connection.commit()

        return saved_sources

    finally:
        connection.close()