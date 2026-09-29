import os
from datetime import datetime

import requests
from dotenv import load_dotenv

from database.raw_data_repository import (
    save_raw_data,
    raw_data_exists
)

from database.data_source_repository import (
    update_data_source_status
)

from database.keyword_repository import (
    get_active_keywords
)


load_dotenv()

NEWS_API_KEY = os.getenv("NEWS_API_KEY")

DATA_SOURCE_ID = 2


def get_news(keyword):
    url = "https://newsapi.org/v2/everything"

    params = {
        "q": keyword,
        "apiKey": NEWS_API_KEY,
        "language": "en",
        "pageSize": 5
    }

    response = requests.get(
        url,
        params=params,
        timeout=30
    )

    response.raise_for_status()

    return response.json()


def collect_news(keyword, category_id):
    try:
        data = get_news(keyword)

        articles = data.get("articles", [])

        saved_count = 0
        skipped_count = 0

        for article in articles:
            external_id = article.get("url")

            if not external_id:
                continue

            if raw_data_exists(
                DATA_SOURCE_ID,
                external_id
            ):
                skipped_count += 1
                continue

            published_at = datetime.fromisoformat(
                article["publishedAt"].replace(
                    "Z",
                    "+00:00"
                )
            ).replace(tzinfo=None)

            text_content = " ".join(
                filter(
                    None,
                    [
                        article.get("title"),
                        article.get("description"),
                        article.get("content")
                    ]
                )
            )

            # Keep the original News API payload
            # and add the searched keyword.
            raw_payload = dict(article)
            raw_payload["keyword"] = keyword

            save_raw_data(
                data_source_id=DATA_SOURCE_ID,
                external_id=external_id,
                text_content=text_content,
                timestamp=published_at,
                engagement=None,
                raw_payload=raw_payload,
                category_id=category_id
            )

            saved_count += 1

        return {
            "keyword": keyword,
            "saved": saved_count,
            "skipped": skipped_count
        }

    except Exception:
        raise


def collect_all_news():
    """
    Collect News API data for every active keyword
    stored in the Keyword table.
    """

    keywords = get_active_keywords()

    results = []
    failed = []

    for row in keywords:
        try:
            result = collect_news(
                keyword=row.keyword,
                category_id=row.categoryId
            )

            results.append(result)

        except Exception as error:
            failed.append({
                "keyword": row.keyword,
                "error": str(error)
            })

            # One failed keyword should not stop
            # the remaining keywords.
            continue

    if failed:
        status = "PartialError"
        error_message = (
            f"{len(failed)} keyword(s) failed during "
            f"News API collection."
        )
    else:
        status = "Active"
        error_message = None

    update_data_source_status(
        data_source_id=DATA_SOURCE_ID,
        status=status,
        error_message=error_message
    )

    return {
        "total_keywords": len(keywords),
        "successful_keywords": len(results),
        "failed_keywords": len(failed),
        "results": results,
        "failures": failed
    }