import os

import requests
from dotenv import load_dotenv
from datetime import datetime, timedelta, timezone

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

YOUTUBE_API_KEY = os.getenv("YOUTUBE_API_KEY")

DATA_SOURCE_ID = 4


# --------------------------------------------------
# Search for recent YouTube videos
# --------------------------------------------------
def get_youtube_videos(keyword, days=30):
    url = "https://www.googleapis.com/youtube/v3/search"

    published_after = (
        datetime.now(timezone.utc) - timedelta(days=days)
    ).isoformat().replace("+00:00", "Z")

    params = {
        "part": "snippet",
        "q": keyword,
        "type": "video",
        "maxResults": 5,
        "publishedAfter": published_after,
        "order": "relevance",
        "key": YOUTUBE_API_KEY
    }

    response = requests.get(
        url,
        params=params,
        timeout=30
    )

    response.raise_for_status()

    return response.json()


# --------------------------------------------------
# Get statistics for one or more videos
# --------------------------------------------------
def get_video_statistics(video_ids):
    url = "https://www.googleapis.com/youtube/v3/videos"

    params = {
        "part": "statistics",
        "id": ",".join(video_ids),
        "key": YOUTUBE_API_KEY
    }

    response = requests.get(
        url,
        params=params,
        timeout=30
    )

    response.raise_for_status()

    return response.json()


# --------------------------------------------------
# Get comments temporarily for later NLP analysis
# Comments are NOT stored permanently in RawData
# --------------------------------------------------
def get_video_comments(video_id, max_results=10):
    url = "https://www.googleapis.com/youtube/v3/commentThreads"

    params = {
        "part": "snippet",
        "videoId": video_id,
        "maxResults": max_results,
        "textFormat": "plainText",
        "order": "relevance",
        "key": YOUTUBE_API_KEY
    }

    response = requests.get(
        url,
        params=params,
        timeout=30
    )

    response.raise_for_status()

    return response.json()


# --------------------------------------------------
# Collect YouTube data for one keyword
# --------------------------------------------------
def collect_youtube(keyword, category_id):
    try:
        data = get_youtube_videos(
            keyword=keyword,
            days=30
        )

        saved_count = 0
        skipped_count = 0

        for item in data.get("items", []):
            video_id = item["id"]["videoId"]
            snippet = item["snippet"]

            # Do not save the same video twice
            if raw_data_exists(
                DATA_SOURCE_ID,
                video_id
            ):
                skipped_count += 1
                continue

            statistics_data = get_video_statistics(
                [video_id]
            )

            statistics_items = statistics_data.get(
                "items",
                []
            )

            if statistics_items:
                statistics = statistics_items[0].get(
                    "statistics",
                    {}
                )
            else:
                statistics = {}

            views = statistics.get("viewCount")
            likes = statistics.get("likeCount")
            comments = statistics.get("commentCount")

            published_at = datetime.fromisoformat(
                snippet["publishedAt"].replace(
                    "Z",
                    "+00:00"
                )
            ).replace(tzinfo=None)

            # Text used later by the NLP pipeline
            text_content = " ".join(
                filter(
                    None,
                    [
                        snippet.get("title"),
                        snippet.get("description")
                    ]
                )
            )

            raw_payload = {
                "keyword": keyword,
                "videoId": video_id,
                "title": snippet.get("title"),
                "description": snippet.get("description"),
                "publishedAt": snippet.get("publishedAt"),
                "channelTitle": snippet.get("channelTitle"),
                "viewCount": views,
                "likeCount": likes,
                "commentCount": comments
            }

            save_raw_data(
                data_source_id=DATA_SOURCE_ID,
                external_id=video_id,
                text_content=text_content,
                timestamp=published_at,
                engagement=(
                    int(views)
                    if views is not None
                    else None
                ),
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


# --------------------------------------------------
# Collect YouTube data for all active keywords
# --------------------------------------------------
def collect_all_youtube():
    """
    Collect YouTube data for every active keyword
    stored in the Keyword table.
    """

    keywords = get_active_keywords()

    results = []
    failed = []

    for row in keywords:
        try:
            result = collect_youtube(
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
            f"YouTube collection."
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