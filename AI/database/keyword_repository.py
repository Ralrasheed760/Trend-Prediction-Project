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

def create_auto_discovered_keyword(keyword, category_id):
    """
    Save an automatically discovered keyword.
    Preserve existing keywords and their original types.
    """
    keyword = keyword.strip()

    if not keyword:
        return {
            "status": "Error",
            "message": "Keyword cannot be empty."
        }

    connection = get_connection()

    try:
        cursor = connection.cursor()

        # Prevent concurrent discovery requests from
        # inserting the same keyword twice.
        cursor.execute("SET XACT_ABORT ON")
        cursor.execute(
            "SET TRANSACTION ISOLATION LEVEL SERIALIZABLE"
        )
        cursor.execute("BEGIN TRANSACTION")

        cursor.execute(
            """
            SELECT TOP (1)
                keywordId,
                keywordType,
                status
            FROM Keyword WITH (UPDLOCK, HOLDLOCK, TABLOCKX)
            WHERE categoryId = ?
              AND LOWER(keyword) = LOWER(?)
            ORDER BY keywordId
            """,
            (category_id, keyword)
        )

        existing = cursor.fetchone()

        if existing is not None:
            connection.commit()

            return {
                "status": "Existing",
                "keywordId": existing[0],
                "keywordType": existing[1],
                "keywordStatus": existing[2]
            }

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
                'System',
                NULL,
                'Active',
                SYSDATETIME()
            )
            """,
            (category_id, keyword)
        )

        keyword_id = cursor.fetchone()[0]
        connection.commit()

        return {
            "status": "Created",
            "keywordId": keyword_id,
            "keywordType": "System",
            "keywordStatus": "Active"
        }

    except Exception:
        connection.rollback()
        raise

    finally:
        connection.close()