from database.keyword_repository import (
    get_keyword_by_name_and_category,
    create_user_defined_keyword
)


def get_or_create_keyword(
    keyword,
    category_id,
    created_by_user_id
):
    # Clean user input
    keyword = keyword.strip()

    if not keyword:
        return {
            "status": "Error",
            "message": "Keyword cannot be empty."
        }

    # Check whether the keyword already exists
    existing_keyword = get_keyword_by_name_and_category(
        keyword=keyword,
        category_id=category_id
    )

    if existing_keyword is not None:
        return {
            "status": "Existing",
            "keyword": existing_keyword
        }

    # Create a new UserDefined keyword
    keyword_id = create_user_defined_keyword(
        keyword=keyword,
        category_id=category_id,
        created_by_user_id=created_by_user_id
    )

    return {
        "status": "Created",
        "keyword": {
            "keywordId": keyword_id,
            "categoryId": category_id,
            "keyword": keyword,
            "keywordType": "UserDefined",
            "createdByUserId": created_by_user_id,
            "status": "Active"
        }
    }