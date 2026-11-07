
import logging
import os
import re
from datetime import datetime, timedelta, timezone

import requests
from dotenv import load_dotenv


load_dotenv()

logger = logging.getLogger(__name__)

YOUTUBE_API_KEY = os.getenv("YOUTUBE_API_KEY")

YOUTUBE_SEARCH_URL = (
    "https://www.googleapis.com/youtube/v3/search"
)

YOUTUBE_VIDEOS_URL = (
    "https://www.googleapis.com/youtube/v3/videos"
)


# ==================================================
# Category Discovery Queries
# ==================================================

# Broad product-oriented searches.
# These are product types and discovery signals,
# NOT predefined brands or product models.

CATEGORY_QUERIES = {
    "Consumer Technology": [
        "new smartphone laptop tablet launch review",
        "new earbuds smartwatch wearable review",
        "new consumer electronics gadgets products",
        "new smart home devices cameras review"
    ],

    "Shopping & Consumer Trends": [
        "trending consumer products review",
        "new products shopping finds",
        "popular products product recommendations",
        "new consumer brands product launches"
    ],

    "Fashion & Beauty": [
        "new skincare makeup product review",
        "beauty product launches",
        "trending beauty products review",
        "new fashion products accessories"
    ],

    "Health & Wellness": [
        "new fitness tracker wellness device review",
        "new home fitness equipment products",
        "health wellness product launches",
        "new recovery fitness gadgets"
    ],

    "Food & Lifestyle": [
        "new food snack beverage products",
        "new coffee products kitchen gadgets",
        "trending food products review",
        "new kitchen appliances product review"
    ],

    "Gaming": [
        "new gaming console hardware review",
        "new gaming headset controller review",
        "new video game release gameplay",
        "gaming accessories product launches"
    ],

    "Travel & Tourism": [
        "new travel gadgets accessories review",
        "smart luggage travel gear review",
        "new travel products equipment",
        "travel technology product launches"
    ]
}


# ==================================================
# Helpers
# ==================================================

def normalize_text(value):
    if not isinstance(value, str):
        return ""

    return re.sub(r"\s+", " ", value).strip()


def safe_int(value):
    try:
        return max(0, int(value))
    except (TypeError, ValueError):
        return 0


def normalize_limit(value, default=30):
    try:
        value = int(value)
    except (TypeError, ValueError):
        return default

    return max(1, min(value, 50))


def get_youtube_discovery_queries(category):
    category_name = normalize_text(
        category.get("name")
    )

    if category_name in CATEGORY_QUERIES:
        return CATEGORY_QUERIES[category_name]

    description = normalize_text(
        category.get("description")
    )

    search_base = description or category_name

    if not search_base:
        return []

    return [
        f"{search_base} new products review",
        f"{search_base} product launch"
    ]


def is_relevant_video(title):
    if not title:
        return False

    excluded_patterns = [
        r"\bprank\b",
        r"\bfunny moments\b",
        r"\bcompilation\b",
        r"\bcat memes\b",
        r"\bhow to make a homemade\b",
        r"\bstolen rental\b"
    ]

    for pattern in excluded_patterns:
        if re.search(
            pattern,
            title,
            flags=re.IGNORECASE
        ):
            return False

    return True


def request_youtube(url, params):
    response = requests.get(
        url,
        params=params,
        timeout=30
    )

    if response.status_code in (403, 429):
        raise YouTubeAccessError(
            "YouTube API access denied or quota exceeded."
        )

    response.raise_for_status()

    data = response.json()

    if not isinstance(data, dict):
        raise ValueError(
            "Invalid YouTube API response."
        )

    return data


class YouTubeAccessError(Exception):
    pass


# ==================================================
# Main Discovery Collector
# ==================================================

def discover_youtube(
    category,
    limit=30,
    region_code="US"
):
    """
    Discover product-related videos across a category.

    Uses YouTube Search API to find recent videos
    without requiring a predefined product keyword.

    Retrieves statistics using YouTube Videos API.

    Read-only:
    - Does not save RawData
    - Does not create Keywords
    - Does not create Trends

    Returns the same structure used by
    discovery_service.py.
    """

    category_id = category["categoryId"]
    category_name = category["name"]

    result = {
        "source": "YouTube",
        "categoryId": category_id,
        "category": category_name,
        "status": "Error",
        "videos": [],
        "count": 0
    }

    if not YOUTUBE_API_KEY:
        result["message"] = (
            "YOUTUBE_API_KEY is missing."
        )
        return result

    queries = get_youtube_discovery_queries(category)

    if not queries:
        result["message"] = (
            "No discovery queries available."
        )
        return result

    limit = normalize_limit(limit)

    region_code = normalize_text(
        region_code
    ).upper()

    if not re.fullmatch(r"[A-Z]{2}", region_code):
        result["message"] = "Invalid region code."
        return result

    published_after = (
        datetime.now(timezone.utc)
        - timedelta(days=30)
    ).strftime("%Y-%m-%dT%H:%M:%SZ")

    seen_ids = set()
    video_ids = []

    successful_requests = 0
    failed_requests = 0
    rate_limited = False

    # Search results may contain duplicate videos
    # across queries, so request a small surplus.
    query_count = len(queries)

    per_query_limit = min(
        50,
        max(
            5,
            (limit + query_count - 1) // query_count + 3
        )
    )

    # ==================================================
    # 1. Discover Videos
    # ==================================================

    for query in queries:

        if len(video_ids) >= limit:
            break

        params = {
            "part": "snippet",
            "q": query,
            "type": "video",
            "order": "date",
            "publishedAfter": published_after,
            "regionCode": region_code,
            "relevanceLanguage": "en",
            "maxResults": per_query_limit,
            "key": YOUTUBE_API_KEY
        }

        try:
            data = request_youtube(
                YOUTUBE_SEARCH_URL,
                params
            )

            successful_requests += 1

            for item in data.get("items") or []:

                if not isinstance(item, dict):
                    continue

                id_data = item.get("id") or {}

                if not isinstance(id_data, dict):
                    continue

                video_id = id_data.get("videoId")

                if not video_id or video_id in seen_ids:
                    continue

                snippet = item.get("snippet") or {}

                title = normalize_text(
                    snippet.get("title")
                )

                if not is_relevant_video(title):
                    continue

                seen_ids.add(video_id)
                video_ids.append(video_id)

                if len(video_ids) >= limit:
                    break

        except YouTubeAccessError:
            rate_limited = True
            failed_requests += 1

            logger.warning(
                "YouTube access or quota issue "
                "for category %s",
                category_id
            )

            break

        except (requests.RequestException, ValueError, TypeError):
            failed_requests += 1

            logger.exception(
                "YouTube discovery search failed "
                "for category %s",
                category_id
            )

    # ==================================================
    # 2. Retrieve Video Details and Statistics
    # ==================================================

    videos = []

    if video_ids:

        params = {
            "part": "snippet,statistics",
            "id": ",".join(video_ids),
            "key": YOUTUBE_API_KEY
        }

        try:
            data = request_youtube(
                YOUTUBE_VIDEOS_URL,
                params
            )

            for item in data.get("items") or []:

                if not isinstance(item, dict):
                    continue

                video_id = item.get("id")

                if not video_id:
                    continue

                snippet = item.get("snippet") or {}
                statistics = item.get("statistics") or {}

                title = normalize_text(
                    snippet.get("title")
                )

                description = normalize_text(
                    snippet.get("description")
                )

                if not is_relevant_video(title):
                    continue

                videos.append({
                    "videoId": video_id,
                    "title": title,
                    "description": description,
                    "publishedAt": snippet.get(
                        "publishedAt"
                    ),
                    "channelTitle": snippet.get(
                        "channelTitle"
                    ),
                    "youtubeCategoryId": snippet.get(
                        "categoryId"
                    ),
                    "viewCount": safe_int(
                        statistics.get("viewCount")
                    ),
                    "likeCount": safe_int(
                        statistics.get("likeCount")
                    ),
                    "commentCount": safe_int(
                        statistics.get("commentCount")
                    ),
                    "url": (
                        "https://www.youtube.com/watch?v="
                        + video_id
                    ),
                    "categoryId": category_id
                })

        except YouTubeAccessError:
            rate_limited = True
            failed_requests += 1

            logger.warning(
                "YouTube statistics request "
                "denied for category %s",
                category_id
            )

        except (requests.RequestException, ValueError, TypeError):
            failed_requests += 1

            logger.exception(
                "YouTube video details failed "
                "for category %s",
                category_id
            )

    # ==================================================
    # 3. Final Response
    # ==================================================

    result["videos"] = videos
    result["count"] = len(videos)

    result["successfulRequests"] = successful_requests
    result["failedRequests"] = failed_requests

    if videos:
        result["status"] = "Success"

        if failed_requests:
            result["message"] = (
                "Partial YouTube discovery results."
            )

    elif rate_limited:
        result["status"] = "RateLimited"
        result["message"] = (
            "YouTube API quota exceeded or access denied."
        )

    elif successful_requests > 0:
        result["status"] = "Success"
        result["message"] = (
            "No matching videos were found."
        )

    else:
        result["status"] = "Error"
        result["message"] = (
            "YouTube discovery requests failed."
        )

    return result
