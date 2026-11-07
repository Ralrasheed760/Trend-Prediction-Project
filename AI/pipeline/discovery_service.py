
import logging
import re
import threading
from datetime import datetime, timezone

from collectors.discovery_news import discover_news
from collectors.discovery_youtube import discover_youtube
from collectors.discovery_google_trends import discover_google_trends

from processing.gemini_discovery import extract_products_with_gemini
from database.category_repository import get_all_categories
from database.keyword_repository import get_keyword_by_name_and_category


logger = logging.getLogger(__name__)

# ==================================================
# Configuration
# ==================================================

MAX_ALLOWED_CANDIDATES = 50

NEWS_LIMIT = 20
YOUTUBE_LIMIT = 20
GOOGLE_LIMIT = 50

MIN_EVIDENCE_COUNT = 2
MIN_SOURCE_COUNT = 2

GEMINI_BATCH_SIZE = 20

_discovery_lock = threading.Lock()


# ==================================================
# General Helpers
# ==================================================

def utc_now():
    return datetime.now(timezone.utc).isoformat()


def safe_integer(value, default=0):
    try:
        return int(value)
    except (TypeError, ValueError):
        return default


def normalize_text(value):
    if not isinstance(value, str):
        return ""

    return re.sub(r"\s+", " ", value).strip()


def normalize_product_tokens(value):
    """
    Normalize product names for comparison.

    Ignore:
    - Uppercase/lowercase differences
    - Punctuation
    - Extra spaces

    Different commercial names are not
    automatically considered equivalent.
    """
    if not isinstance(value, str):
        return []

    return re.findall(r"[a-z0-9]+", value.casefold())


def contains_product_name(product_name, text):
    """
    Check whether the complete product name
    appears as consecutive tokens in text.
    """
    name_tokens = normalize_product_tokens(product_name)
    text_tokens = normalize_product_tokens(text)

    if not name_tokens:
        return False

    if len(name_tokens) > len(text_tokens):
        return False

    size = len(name_tokens)

    for index in range(len(text_tokens) - size + 1):
        if text_tokens[index:index + size] == name_tokens:
            return True

    return False


def source_summary(result, source_name, category_id=None):
    if not isinstance(result, dict):
        result = {}

    summary = {
        "status": result.get("status", "Error"),
        "count": max(
            0,
            safe_integer(result.get("count"), 0)
        )
    }

    if category_id is not None:
        summary["categoryId"] = category_id

    if summary["status"] != "Success":
        summary["error"] = (
            result.get("error")
            or result.get("message")
            or f"{source_name} discovery failed"
        )

    return summary


def failed_source_result(
    source_name,
    category_id=None,
    message="Source collection failed"
):
    result = {
        "source": source_name,
        "status": "Error",
        "count": 0,
        "error": message
    }

    if category_id is not None:
        result["categoryId"] = category_id

    if source_name == "News API":
        result["articles"] = []

    elif source_name == "YouTube":
        result["videos"] = []

    elif source_name == "Google Trends":
        result["topics"] = []

    return result


def build_source_report(
    news_results,
    youtube_results,
    google_results
):
    news_report = [
        source_summary(
            result,
            "News API",
            result.get("categoryId")
        )
        for result in news_results
    ]

    youtube_report = [
        source_summary(
            result,
            "YouTube",
            result.get("categoryId")
        )
        for result in youtube_results
    ]

    google_report = [
        source_summary(result, "Google Trends")
        for result in google_results
    ]

    all_results = (
        news_report
        + youtube_report
        + google_report
    )

    successful = sum(
        1
        for result in all_results
        if result["status"] == "Success"
    )

    return {
        "news": news_report,
        "youtube": youtube_report,
        "google_trends": google_report,
        "successful_requests": successful,
        "failed_requests": len(all_results) - successful,
        "total_requests": len(all_results)
    }


# ==================================================
# Evidence Helpers
# ==================================================

def evidence_identity(item):
    return (
        item.get("source"),
        item.get("url")
    )


def refresh_candidate_counts(candidate):
    evidence = candidate.get("evidence") or []

    seen = set()
    unique_evidence = []

    for item in evidence:
        if not isinstance(item, dict):
            continue

        identity = evidence_identity(item)

        if not identity[1] or identity in seen:
            continue

        seen.add(identity)
        unique_evidence.append(item)

    candidate["evidence"] = unique_evidence

    sources = sorted({
        item["source"]
        for item in unique_evidence
        if item.get("source")
    })

    candidate["sources"] = sources
    candidate["sourceCount"] = len(sources)
    candidate["evidenceCount"] = len(unique_evidence)


def get_candidate_qualification(candidate):
    source_count = safe_integer(
        candidate.get("sourceCount")
    )

    evidence_count = safe_integer(
        candidate.get("evidenceCount")
    )

    reasons = []

    if source_count < MIN_SOURCE_COUNT:
        reasons.append(
            "Insufficient independent discovery sources"
        )

    if evidence_count < MIN_EVIDENCE_COUNT:
        reasons.append(
            "Insufficient discovery evidence"
        )

    if reasons:
        return {
            "qualificationStatus": "NeedsVerification",
            "qualified": False,
            "qualificationReasons": reasons
        }

    return {
        "qualificationStatus": "Qualified",
        "qualified": True,
        "qualificationReasons": []
    }


# ==================================================
# Prepare Evidence for Gemini
# ==================================================

def prepare_gemini_items(
    categories,
    news_results,
    youtube_results,
    google_results
):
    """
    Prepare collected source records for Gemini.

    Every record receives an evidence ID.
    No database writes are performed.
    """

    items = []
    evidence_lookup = {}

    valid_category_ids = {
        category["categoryId"]
        for category in categories
    }

    def add_item(
        item_id,
        source,
        record,
        category_id,
        title
    ):
        if not isinstance(record, dict):
            return

        title = normalize_text(title)

        if not title:
            return

        if category_id not in valid_category_ids:
            return

        url = record.get("url")

        if not isinstance(url, str) or not url.strip():
            return

        description = normalize_text(
            record.get("description")
        )

        prepared = {
            "id": item_id,
            "source": source,
            "title": title,
            "description": description,
            "categoryId": category_id,
            "url": url
        }

        items.append(prepared)

        evidence_lookup[item_id] = {
            **prepared,
            "publishedAt": record.get("publishedAt")
        }

    # ----------------------------------------------
    # News API
    # ----------------------------------------------

    counter = 0

    for result in news_results:
        if result.get("status") != "Success":
            continue

        category_id = result.get("categoryId")

        for article in result.get("articles") or []:
            if not isinstance(article, dict):
                continue

            counter += 1

            add_item(
                item_id=f"news_{counter}",
                source="News API",
                record=article,
                category_id=category_id,
                title=article.get("title")
            )

    # ----------------------------------------------
    # YouTube
    # ----------------------------------------------

    counter = 0

    for result in youtube_results:
        if result.get("status") != "Success":
            continue

        category_id = result.get("categoryId")

        for video in result.get("videos") or []:
            if not isinstance(video, dict):
                continue

            counter += 1

            video_record = dict(video)

            if not video_record.get("url"):
                video_id = video_record.get("videoId")

                if video_id:
                    video_record["url"] = (
                        "https://www.youtube.com/watch?v="
                        + str(video_id)
                    )

            add_item(
                item_id=f"youtube_{counter}",
                source="YouTube",
                record=video_record,
                category_id=category_id,
                title=video.get("title")
            )

    # ----------------------------------------------
    # Google Trends
    # ----------------------------------------------

    counter = 0

    for result in google_results:
        if result.get("status") != "Success":
            continue

        for topic in result.get("topics") or []:
            if not isinstance(topic, dict):
                continue

            category_id = topic.get("categoryId")

            if category_id not in valid_category_ids:
                continue

            counter += 1

            add_item(
                item_id=f"google_{counter}",
                source="Google Trends",
                record=topic,
                category_id=category_id,
                title=(
                    topic.get("title")
                    or topic.get("keyword")
                    or topic.get("name")
                )
            )

    return items, evidence_lookup


# ==================================================
# Product Evidence Grounding
# ==================================================

def product_is_grounded(product_name, evidence):
    """
    Verify that the complete product name
    appears in the title or description.

    Minor punctuation and case differences
    are accepted.

    Different commercial names are not
    automatically merged.
    """

    if not isinstance(evidence, dict):
        return False

    title = normalize_text(
        evidence.get("title")
    )

    description = normalize_text(
        evidence.get("description")
    )

    return (
        contains_product_name(product_name, title)
        or contains_product_name(product_name, description)
    )


# ==================================================
# Build Candidates from Gemini
# ==================================================

def build_gemini_candidates(
    gemini_products,
    evidence_lookup
):
    """
    Build grounded Discovery candidates.

    - Normalize minor name differences.
    - Verify evidence against original records.
    - Deduplicate source evidence.
    - Keep categories separate.
    - Do not write to the database.
    """

    candidates = {}

    for product in gemini_products:
        if not isinstance(product, dict):
            continue

        keyword = normalize_text(
            product.get("name")
        )

        category_id = product.get("categoryId")

        if not keyword or type(category_id) is not int:
            continue

        normalized_name = tuple(
            normalize_product_tokens(keyword)
        )

        if not normalized_name:
            continue

        key = (
            category_id,
            normalized_name
        )

        if key not in candidates:
            candidates[key] = {
                "keyword": keyword,
                "categoryId": category_id,
                "evidence": [],
                "sources": [],
                "sourceCount": 0,
                "evidenceCount": 0
            }

        candidate = candidates[key]

        for evidence_id in product.get("evidence_ids") or []:
            evidence = evidence_lookup.get(
                evidence_id
            )

            if not isinstance(evidence, dict):
                continue

            if evidence.get("categoryId") != category_id:
                continue

            if not product_is_grounded(
                keyword,
                evidence
            ):
                continue

            candidate["evidence"].append({
                "source": evidence.get("source"),
                "title": evidence.get("title"),
                "url": evidence.get("url"),
                "publishedAt": evidence.get("publishedAt")
            })

    result = []

    for candidate in candidates.values():
        refresh_candidate_counts(candidate)

        if candidate["evidenceCount"] > 0:
            result.append(candidate)

    return result


# ==================================================
# Public Discovery Entry Point
# ==================================================

def run_discovery(
    category_id=None,
    dry_run=True,
    max_candidates=10
):
    started_at = utc_now()

    # Validate dry_run
    if type(dry_run) is not bool:
        return {
            "status": "InvalidRequest",
            "message": "dry_run must be a boolean.",
            "dry_run": dry_run
        }

    # Validate max_candidates
    if (
        type(max_candidates) is not int
        or max_candidates < 1
        or max_candidates > MAX_ALLOWED_CANDIDATES
    ):
        return {
            "status": "InvalidRequest",
            "message": (
                "max_candidates must be between 1 and 50."
            ),
            "dry_run": dry_run
        }

    # Validate category_id
    if (
        category_id is not None
        and (
            type(category_id) is not int
            or category_id < 1
        )
    ):
        return {
            "status": "InvalidRequest",
            "message": (
                "category_id must be a positive integer."
            ),
            "dry_run": dry_run
        }

    # Prevent direct automatic writes
    if not dry_run:
        return {
            "status": "WriteDisabled",
            "dry_run": False,
            "message": (
                "Automatic keyword creation is disabled."
            ),
            "database_modified": False
        }

    # Prevent concurrent discovery requests
    if not _discovery_lock.acquire(blocking=False):
        return {
            "status": "AlreadyRunning",
            "dry_run": True,
            "message": (
                "Another discovery request is running."
            ),
            "database_modified": False
        }

    try:
        return _execute_discovery(
            category_id=category_id,
            max_candidates=max_candidates,
            started_at=started_at
        )

    finally:
        _discovery_lock.release()


# ==================================================
# Discovery Implementation
# ==================================================

def _execute_discovery(
    category_id,
    max_candidates,
    started_at
):
    # ----------------------------------------------
    # 1. Load Categories
    # ----------------------------------------------

    try:
        categories = get_all_categories()

    except Exception:
        logger.exception(
            "Failed to load discovery categories"
        )

        return {
            "status": "CategoryLoadFailed",
            "dry_run": True,
            "message": "Could not load categories.",
            "database_modified": False
        }

    if not isinstance(categories, (list, tuple)):
        return {
            "status": "CategoryLoadFailed",
            "dry_run": True,
            "message": "Unexpected category response.",
            "database_modified": False
        }

    categories = [
        category
        for category in categories
        if isinstance(category, dict)
        and type(category.get("categoryId")) is int
        and isinstance(category.get("name"), str)
        and category.get("name").strip()
    ]

    if category_id is not None:
        categories = [
            category
            for category in categories
            if category["categoryId"] == category_id
        ]

    if not categories:
        return {
            "status": "NoMatchingCategories",
            "dry_run": True,
            "message": "No matching categories found.",
            "total_candidates": 0,
            "candidates": [],
            "database_modified": False
        }

    # ----------------------------------------------
    # 2. Collect Source Data
    # ----------------------------------------------

    news_results = []
    youtube_results = []
    google_results = []

    for category in categories:
        current_category_id = category["categoryId"]

        # News API
        try:
            result = discover_news(
                category=category,
                limit=NEWS_LIMIT
            )

            if not isinstance(result, dict):
                raise ValueError(
                    "Invalid News API response"
                )

            result["categoryId"] = current_category_id
            news_results.append(result)

        except Exception:
            logger.exception(
                "News discovery failed for category %s",
                current_category_id
            )

            news_results.append(
                failed_source_result(
                    "News API",
                    current_category_id
                )
            )

        # YouTube
        try:
            result = discover_youtube(
                category=category,
                limit=YOUTUBE_LIMIT
            )

            if not isinstance(result, dict):
                raise ValueError(
                    "Invalid YouTube response"
                )

            result["categoryId"] = current_category_id
            youtube_results.append(result)

        except Exception:
            logger.exception(
                "YouTube discovery failed for category %s",
                current_category_id
            )

            youtube_results.append(
                failed_source_result(
                    "YouTube",
                    current_category_id
                )
            )

    # Google Trends
    try:
        result = discover_google_trends(
            limit=GOOGLE_LIMIT
        )

        if not isinstance(result, dict):
            raise ValueError(
                "Invalid Google Trends response"
            )

        google_results.append(result)

    except Exception:
        logger.exception(
            "Google Trends discovery failed"
        )

        google_results.append(
            failed_source_result("Google Trends")
        )

    # ----------------------------------------------
    # 3. Source Report
    # ----------------------------------------------

    source_report = build_source_report(
        news_results,
        youtube_results,
        google_results
    )

    if source_report["successful_requests"] == 0:
        return {
            "status": "CollectionFailed",
            "dry_run": True,
            "message": "All discovery sources failed.",
            "total_candidates": 0,
            "candidates": [],
            "source_results": source_report,
            "database_modified": False,
            "started_at": started_at,
            "finished_at": utc_now()
        }

    # ----------------------------------------------
    # 4. Prepare Gemini Input
    # ----------------------------------------------

    items, evidence_lookup = prepare_gemini_items(
        categories=categories,
        news_results=news_results,
        youtube_results=youtube_results,
        google_results=google_results
    )

    # ----------------------------------------------
    # 5. Gemini Extraction
    # ----------------------------------------------

    try:
        gemini_result = extract_products_with_gemini(
            items=items,
            categories=categories,
            batch_size=GEMINI_BATCH_SIZE
        )

    except Exception:
        logger.exception(
            "Gemini Discovery extraction failed"
        )

        gemini_result = {
            "status": "Error",
            "products": [],
            "processed_items": len(items),
            "successful_batches": 0,
            "failed_batches": 1,
            "message": "Gemini extraction failed."
        }

    if gemini_result.get("status") not in (
        "Success",
        "PartialSuccess"
    ):
        return {
            "status": "ExtractionFailed",
            "dry_run": True,
            "message": gemini_result.get("message"),
            "database_modified": False,
            "total_candidates": 0,
            "candidates": [],
            "source_results": source_report,
            "gemini_extraction": gemini_result,
            "started_at": started_at,
            "finished_at": utc_now()
        }

    # ----------------------------------------------
    # 6. Build Grounded Candidates
    # ----------------------------------------------

    candidates = build_gemini_candidates(
        gemini_products=gemini_result.get(
            "products",
            []
        ),
        evidence_lookup=evidence_lookup
    )

    # ----------------------------------------------
    # 7. Qualification Report
    # ----------------------------------------------

    verification_report = {
        "status": "Completed",
        "method": (
            "GeminiSemanticVerification"
            "+TitleDescriptionGrounding"
        ),
        "requests_made": 0,
        "successful_requests": 0,
        "failed_requests": 0,
        "candidates_verified": sum(
            1
            for candidate in candidates
            if get_candidate_qualification(
                candidate
            )["qualified"]
        ),
        "evidence_added": 0,
        "details": [],
        "message": (
            "Gemini evidence was checked against "
            "product names in source titles or "
            "descriptions. No additional API "
            "verification requests were made."
        )
    }

    # ----------------------------------------------
    # 8. Rank Candidates
    # ----------------------------------------------

    candidates.sort(
        key=lambda item: (
            -int(
                get_candidate_qualification(
                    item
                )["qualified"]
            ),
            -item.get("sourceCount", 0),
            -item.get("evidenceCount", 0),
            item.get("keyword", "").casefold()
        )
    )

    candidates = candidates[:max_candidates]

    # ----------------------------------------------
    # 9. Read-Only Keyword Lookup
    # ----------------------------------------------

    candidate_results = []

    for candidate in candidates:
        keyword = candidate["keyword"]
        candidate_category_id = candidate["categoryId"]

        qualification = get_candidate_qualification(
            candidate
        )

        try:
            existing = get_keyword_by_name_and_category(
                keyword=keyword,
                category_id=candidate_category_id
            )

            keyword_status = (
                "Existing"
                if existing is not None
                else "New"
            )

        except Exception:
            logger.exception(
                "Keyword lookup failed for %s",
                keyword
            )

            keyword_status = "LookupError"

            qualification = {
                "qualificationStatus": "Blocked",
                "qualified": False,
                "qualificationReasons": [
                    "Database keyword lookup failed"
                ]
            }

        candidate_results.append({
            **candidate,
            **qualification,
            "keywordStatus": keyword_status
        })

    # ----------------------------------------------
    # 10. Final Response
    # ----------------------------------------------

    qualified_count = sum(
        1
        for candidate in candidate_results
        if candidate["qualified"]
    )

    new_qualified_count = sum(
        1
        for candidate in candidate_results
        if candidate["qualified"]
        and candidate["keywordStatus"] == "New"
    )

    return {
        "status": "DryRun",
        "dry_run": True,
        "database_modified": False,

        "category_id": category_id,

        "total_candidates": len(candidate_results),
        "qualified_candidates": qualified_count,
        "new_qualified_candidates": new_qualified_count,

        "candidates": candidate_results,
        "source_results": source_report,

        "gemini_extraction": {
            "status": gemini_result.get("status"),
            "processed_items": gemini_result.get(
                "processed_items",
                0
            ),
            "successful_batches": gemini_result.get(
                "successful_batches",
                0
            ),
            "failed_batches": gemini_result.get(
                "failed_batches",
                0
            ),
            "extracted_products": len(
                gemini_result.get("products") or []
            )
        },

        "verification": verification_report,

        "qualification_rules": {
            "min_source_count": MIN_SOURCE_COUNT,
            "min_evidence_count": MIN_EVIDENCE_COUNT
        },

        "started_at": started_at,
        "finished_at": utc_now()
    }

