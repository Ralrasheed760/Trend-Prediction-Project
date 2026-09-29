from database.db_connection import get_connection


def get_all_categories():
    connection = get_connection()

    try:
        cursor = connection.cursor()

        cursor.execute(
            """
            SELECT
                categoryId,
                name,
                description
            FROM Category
            ORDER BY categoryId
            """
        )

        rows = cursor.fetchall()

        categories = []

        for row in rows:
            categories.append({
                "categoryId": row[0],
                "name": row[1],
                "description": row[2]
            })

        return categories

    finally:
        connection.close()