import time

from pytrends.request import TrendReq
from pytrends.exceptions import TooManyRequestsError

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


DATA_SOURCE_ID = 1


def get_google_trends(
    keyword,
    max_retries=3,
    retry_delay=10
):
    """
    Retrieve Google Trends data.

    If Google temporarily returns HTTP 429,
    retry the request before reporting failure.
    """

    last_error = None

    for attempt in range(1, max_retries + 1):
        try:
            pytrends = TrendReq(
                hl="en-US",
                tz=0
            )

            pytrends.build_payload(
                [keyword],
                timeframe="today 3-m"
            )

            return pytrends.interest_over_time()

        except TooManyRequestsError as error:
            last_error = error

            if attempt < max_retries:
                time.sleep(retry_delay)

    raise last_error


def collect_google_trends(keyword, category_id):
    try:
        data = get_google_trends(keyword)

        saved_count = 0
        skipped_count = 0
        partial_count = 0

        if data.empty:
            return {
                "keyword": keyword,
                "saved": 0,
                "skipped": 0,
                "partial": 0,
                "status": "NoData"
            }

        for date, row in data.iterrows():

            # Do not save incomplete points
            if bool(row["isPartial"]):
                partial_count += 1
                continue

            interest_value = int(row[keyword])

            external_id = (
                f"google-trends|"
                f"{keyword.lower()}|"
                f"{date.strftime('%Y-%m-%d')}"
            )

            # Prevent duplicate records
            if raw_data_exists(
                DATA_SOURCE_ID,
                external_id
            ):
                skipped_count += 1
                continue

            raw_payload = {
                "keyword": keyword,
                "interest": interest_value,
                "isPartial": False,
                "date": date.strftime("%Y-%m-%d")
            }

            save_raw_data(
                data_source_id=DATA_SOURCE_ID,
                external_id=external_id,
                text_content=keyword,
                timestamp=date.to_pydatetime(),
                engagement=interest_value,
                raw_payload=raw_payload,
                category_id=category_id
            )

            saved_count += 1

        update_data_source_status(
            data_source_id=DATA_SOURCE_ID,
            status="Active",
            error_message=None
        )

        return {
            "keyword": keyword,
            "saved": saved_count,
            "skipped": skipped_count,
            "partial": partial_count,
            "status": "Success"
        }

    except TooManyRequestsError as error:

        error_message = (
            "Google Trends temporarily rejected the "
            "request because of rate limiting (HTTP 429)."
        )

        update_data_source_status(
            data_source_id=DATA_SOURCE_ID,
            status="PartialError",
            error_message=error_message
        )

        return {
            "keyword": keyword,
            "saved": 0,
            "skipped": 0,
            "partial": 0,
            "status": "RateLimited",
            "error": str(error)
        }

    except Exception as error:

        error_message = str(error)

        update_data_source_status(
            data_source_id=DATA_SOURCE_ID,
            status="PartialError",
            error_message=error_message
        )

        return {
            "keyword": keyword,
            "saved": 0,
            "skipped": 0,
            "partial": 0,
            "status": "Error",
            "error": error_message
        }


def collect_all_google_trends():
    """
    Collect Google Trends data for every active keyword
    stored in the Keyword table.
    """

    keywords = get_active_keywords()

    results = []
    failed = []

    for row in keywords:
        try:
            result = collect_google_trends(
                keyword=row.keyword,
                category_id=row.categoryId
            )

            if result.get("status") in (
                "RateLimited",
                "Error"
            ):
                failed.append({
                    "keyword": row.keyword,
                    "error": result.get("error")
                })
            else:
                results.append(result)

        except Exception as error:
            failed.append({
                "keyword": row.keyword,
                "error": str(error)
            })

            # Continue with the remaining keywords
            # instead of stopping the whole collection.
            continue

    if failed:
        status = "PartialError"
        error_message = (
            f"{len(failed)} keyword(s) failed during "
            f"Google Trends collection."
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