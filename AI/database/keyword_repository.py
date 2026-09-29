from database.db_connection import get_connection


def get_active_keywords():
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                keywordId,
                keyword,
                categoryId,
                keywordType
            FROM Keyword
            WHERE status = 'Active'
            ORDER BY categoryId, keywordId
            """
        )

        rows = cursor.fetchall()

        return rows

    finally:
        connection.close()


def get_keyword_by_name_and_category(
    keyword,
    category_id
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                keywordId,
                categoryId,
                keyword,
                keywordType,
                createdByUserId,
                status,
                createdAt
            FROM Keyword
            WHERE categoryId = ?
              AND LOWER(keyword) = LOWER(?)
            """,
            (
                category_id,
                keyword.strip()
            )
        )

        row = cursor.fetchone()

        if row is None:
            return None

        return {
            "keywordId": row[0],
            "categoryId": row[1],
            "keyword": row[2],
            "keywordType": row[3],
            "createdByUserId": row[4],
            "status": row[5],
            "createdAt": row[6]
        }

    finally:
        connection.close()


def create_user_defined_keyword(
    keyword,
    category_id,
    created_by_user_id
):
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            INSERT INTO Keyword
            (
                categoryId,
                keyword,
                keywordType,
                createdByUserId,
                status,
                createdAt
            )
            OUTPUT INSERTED.keywordId
            VALUES
            (
                ?,
                ?,
                'UserDefined',
                ?,
                'Active',
                SYSDATETIME()
            )
            """,
            (
                category_id,
                keyword.strip(),
                created_by_user_id
            )
        )

        row = cursor.fetchone()

        connection.commit()

        return row[0]

    finally:
        connection.close()