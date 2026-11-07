
import logging
import os
import re
from datetime import datetime, timedelta, timezone

import requests
from dotenv import load_dotenv


load_dotenv()

logger = logging.getLogger(__name__)

NEWS_API_KEY = os.getenv("NEWS_API_KEY")
NEWS_API_URL = "https://newsapi.org/v2/everything"


# ==================================================
# Category Discovery Queries
# ==================================================

CATEGORY_QUERIES = {
    "Consumer Technology": [
        '"new smartphone" OR "new laptop" OR "new tablet"',
        '"new earbuds" OR "new smartwatch" OR "new gadget"',
        '"smart home device" OR "new wearable" OR "new camera"',
        '"consumer electronics" AND (launch OR unveiled OR review)'
    ],
    "Shopping & Consumer Trends": [
        '"trending products" OR "popular products"',
        '"new consumer products" OR "shopping trends"',
        '"best selling products" OR "product launches"',
        '"online shopping" AND (products OR brands)'
    ],
    "Fashion & Beauty": [
        '"new skincare product" OR "new makeup product"',
        '"beauty product launch" OR "new cosmetics"',
        '"trending beauty products" OR "popular skincare"',
        '"fashion collection" OR "new fashion brand"'
    ],
    "Health & Wellness": [
        '"new fitness tracker" OR "new wellness device"',
        '"health product launch" OR "fitness equipment"',
        '"wellness products" OR "recovery devices"',
        '"fitness technology" OR "new health device"'
    ],
    "Food & Lifestyle": [
        '"new food product" OR "new beverage"',
        '"food product launch" OR "new snack"',
        '"trending food products" OR "popular drinks"',
        '"new kitchen gadget" OR "new coffee product"'
    ],
    "Gaming": [
        '"new gaming console" OR "gaming hardware"',
        '"gaming product launch" OR "gaming accessories"',
        '"new video game" OR "game release"',
        '"gaming headset" OR "gaming controller"'
    ],
    "Travel & Tourism": [
        '"new travel gadget" OR "travel accessories"',
        '"travel products" OR "smart luggage"',
        '"new travel service" OR "travel technology"',
        '"travel gear" OR "new travel equipment"'
    ]
}


EXCLUDED_TITLE_PATTERNS = [
    r"^\[removed\]$",
    r"^\s*new\s*\|\s*phs\d+",
    r"\bclinical trial\b",
    r"\bgenomic risk assessment\b",
    r"\bstock price\b",
    r"\bshare price\b",
    r"\bstock market\b",
    r"\bearnings report\b",
    r"\bquarterly earnings\b",
    r"\bhiring surge\b",
    r"\bjob vacancies\b"
]


# ==================================================
# Helpers
# ==================================================

def normalize_text(value):
    if not isinstance(value, str):
        return ""
    return re.sub(r"\s+", " ", value).strip()


def normalize_limit(value, default, maximum):
    try:
        value = int(value)
    except (TypeError, ValueError):
        return default
    return max(1, min(value, maximum))


def is_relevant_article(title):
    if not title:
        return False

    return not any(
        re.search(pattern, title, flags=re.IGNORECASE)
        for pattern in EXCLUDED_TITLE_PATTERNS
    )


def get_news_discovery_queries(category):
    category_name = normalize_text(category.get("name"))

    if category_name in CATEGORY_QUERIES:
        return CATEGORY_QUERIES[category_name]

    description = normalize_text(category.get("description"))
    search_base = (description or category_name).replace('"', "")

    if not search_base:
        return []

    return [
        f'"{search_base}" AND (product OR device)',
        f'"{search_base}" AND (launch OR review)'
    ]


def get_news_discovery_query(category):
    queries = get_news_discovery_queries(category)
    return queries[0] if queries else ""


def parse_article(article, category_id):
    if not isinstance(article, dict):
        return None

    title = normalize_text(article.get("title"))
    description = normalize_text(article.get("description"))
    url = normalize_text(article.get("url"))

    if not title or not url or not is_relevant_article(title):
        return None

    source = article.get("source") or {}
    if not isinstance(source, dict):
        source = {}

    return {
        "title": title,
        "description": description,
        "url": url,
        "sourceName": source.get("name"),
        "publishedAt": article.get("publishedAt"),
        "categoryId": category_id
    }


def request_news(params):
    response = requests.get(
        NEWS_API_URL,
        params={**params, "apiKey": NEWS_API_KEY},
        timeout=30
    )

    if response.status_code == 429:
        return None, "RateLimited"

    response.raise_for_status()
    data = response.json()

    if not isinstance(data, dict) or data.get("status") != "ok":
        return None, "Error"

    return data, "Success"


# ==================================================
# General Category Discovery
# ==================================================

def discover_news(category, days=7, limit=30):
    category_id = category["categoryId"]
    category_name = category["name"]

    result = {
        "source": "News API",
        "categoryId": category_id,
        "category": category_name,
        "status": "Error",
        "articles": [],
        "count": 0
    }

    if not NEWS_API_KEY:
        result["message"] = "NEWS_API_KEY is missing."
        return result

    queries = get_news_discovery_queries(category)

    if not queries:
        result["message"] = "No discovery queries available."
        return result

    days = normalize_limit(days, 7, 30)
    limit = normalize_limit(limit, 30, 100)

    from_date = (
        datetime.now(timezone.utc) - timedelta(days=days)
    ).strftime("%Y-%m-%d")

    seen_urls = set()
    articles = []
    successful_requests = 0
    failed_requests = 0
    rate_limited = False

    query_count = len(queries)
    page_size = min(
        100,
        max(10, (limit + query_count - 1) // query_count + 5)
    )

    for query in queries:
        if len(articles) >= limit:
            break

        params = {
            "q": query,
            "from": from_date,
            "language": "en",
            "sortBy": "publishedAt",
            "pageSize": page_size
        }

        try:
            data, status = request_news(params)

            if status == "RateLimited":
                rate_limited = True
                failed_requests += 1
                break

            if status != "Success":
                failed_requests += 1
                continue

            successful_requests += 1

            for article in data.get("articles") or []:
                parsed = parse_article(article, category_id)

                if not parsed:
                    continue

                if parsed["url"] in seen_urls:
                    continue

                seen_urls.add(parsed["url"])
                articles.append(parsed)

                if len(articles) >= limit:
                    break

        except (requests.RequestException, ValueError, TypeError):
            failed_requests += 1
            logger.exception(
                "News discovery failed for category %s",
                category_id
            )

    result["articles"] = articles
    result["count"] = len(articles)
    result["successfulRequests"] = successful_requests
    result["failedRequests"] = failed_requests

    if successful_requests > 0:
        result["status"] = "Success"

        if failed_requests:
            result["message"] = "Partial discovery results."

    elif rate_limited:
        result["status"] = "RateLimited"
        result["message"] = "News API rate limit reached."

    else:
        result["message"] = "All News API discovery queries failed."

    return result


# ==================================================
# Product-Specific Verification
# ==================================================

def product_name_matches(keyword, text):
    """
    Conservative exact-token product matching.

    Does not allow:
    Galaxy Tab S12 -> Galaxy Tab S13

    Checks title first; a description alone
    is not sufficient verification.
    """

    keyword = normalize_text(keyword)
    text = normalize_text(text)

    if not keyword or not text:
        return False

    keyword_tokens = re.findall(
        r"[a-z0-9]+",
        keyword.casefold()
    )

    text_tokens = re.findall(
        r"[a-z0-9]+",
        text.casefold()
    )

    if len(keyword_tokens) < 2:
        return False

    size = len(keyword_tokens)

    return any(
        text_tokens[index:index + size] == keyword_tokens
        for index in range(len(text_tokens) - size + 1)
    )


def verify_product_news(
    keyword,
    category_id=None,
    days=30,
    limit=5
):
    """
    Search News API for one discovered product.

    Read-only verification.
    No RawData, Keyword, or Trend writes.
    """

    keyword = normalize_text(keyword)

    result = {
        "source": "News API",
        "keyword": keyword,
        "categoryId": category_id,
        "status": "Error",
        "articles": [],
        "count": 0
    }

    if not NEWS_API_KEY:
        result["message"] = "NEWS_API_KEY is missing."
        return result

    if (
        len(keyword) < 3
        or len(keyword) > 100
        or not re.fullmatch(
            r"[\w\s+./-]+",
            keyword,
            flags=re.UNICODE
        )
    ):
        result["status"] = "InvalidKeyword"
        result["message"] = "Invalid product keyword."
        return result

    days = normalize_limit(days, 30, 30)
    limit = normalize_limit(limit, 5, 10)

    from_date = (
        datetime.now(timezone.utc) - timedelta(days=days)
    ).strftime("%Y-%m-%d")

    safe_keyword = keyword.replace('"', " ")

    params = {
        "q": f'"{safe_keyword}"',
        "searchIn": "title",
        "from": from_date,
        "language": "en",
        "sortBy": "publishedAt",
        "pageSize": min(100, max(20, limit * 4))
    }

    try:
        data, status = request_news(params)

        if status != "Success":
            result["status"] = status
            result["message"] = "News verification request failed."
            return result

        seen_urls = set()
        articles = []

        for article in data.get("articles") or []:
            parsed = parse_article(article, category_id)

            if not parsed:
                continue

            if not product_name_matches(
                keyword,
                parsed["title"]
            ):
                continue

            if parsed["url"] in seen_urls:
                continue

            seen_urls.add(parsed["url"])
            articles.append(parsed)

            if len(articles) >= limit:
                break

        result["status"] = "Success"
        result["articles"] = articles
        result["count"] = len(articles)

        return result

    except (requests.RequestException, ValueError, TypeError):
        logger.exception(
            "News verification failed for product %s",
            keyword
        )

        result["message"] = "News verification request failed."
        return result
