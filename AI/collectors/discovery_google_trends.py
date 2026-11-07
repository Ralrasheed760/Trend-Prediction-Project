
import logging
import re
import xml.etree.ElementTree as ET

import requests


logger = logging.getLogger(__name__)

GOOGLE_TRENDS_RSS_URL = (
    "https://trends.google.com/trending/rss"
)

HTTP_TIMEOUT = 30

HT_NAMESPACE = (
    "{https://trends.google.com/trending/rss}"
)


# ==================================================
# Category Relevance Signals
# ==================================================

# These terms describe category-related subjects.
# They are NOT predefined product keywords.
#
# RSS does not support our database categories,
# so these signals are used only to filter
# the topics returned by Google Trends.

CATEGORY_SIGNALS = {
    "Consumer Technology": [
        "smartphone", "phone", "tablet", "laptop",
        "computer", "smartwatch", "wearable",
        "earbuds", "headphones", "camera",
        "smart home", "speaker", "gadget",
        "electronics", "processor", "chipset",
        "graphics card", "power bank",
        "charger", "device", "tech product"
    ],

    "Shopping & Consumer Trends": [
        "shopping", "retail", "consumer product",
        "online store", "ecommerce", "e-commerce",
        "product launch", "best seller",
        "bestselling", "discount", "sale",
        "shopping deal", "brand launch"
    ],

    "Fashion & Beauty": [
        "fashion", "beauty", "skincare",
        "skin care", "makeup", "cosmetics",
        "fragrance", "perfume", "haircare",
        "hair care", "clothing", "apparel",
        "fashion collection", "beauty product"
    ],

    "Health & Wellness": [
        "fitness", "wellness", "workout",
        "exercise", "fitness tracker",
        "health device", "wellness product",
        "recovery device", "fitness equipment",
        "health technology"
    ],

    "Food & Lifestyle": [
        "food", "beverage", "drink", "snack",
        "coffee", "tea", "restaurant",
        "kitchen gadget", "kitchen appliance",
        "food product", "recipe", "nutrition",
        "lifestyle product"
    ],

    "Gaming": [
        "gaming", "video game", "game release",
        "game console", "gaming console",
        "gaming headset", "controller",
        "gaming hardware", "gaming laptop",
        "esports", "gameplay"
    ],

    "Travel & Tourism": [
        "travel", "tourism", "destination",
        "hotel", "airline", "flight",
        "vacation", "holiday travel",
        "travel gear", "luggage",
        "travel gadget", "travel technology"
    ]
}


# ==================================================
# Helpers
# ==================================================

def normalize_text(value):
    if not isinstance(value, str):
        return ""

    return re.sub(
        r"\s+",
        " ",
        value
    ).strip()


def normalize_limit(value, default=30):
    try:
        value = int(value)
    except (TypeError, ValueError):
        return default

    return max(1, min(value, 100))


def normalize_geo(value):
    geo = normalize_text(value).upper()

    if not re.fullmatch(r"[A-Z]{2}", geo):
        raise ValueError(
            "Geo must be a two-letter country code."
        )

    return geo


def contains_signal(text, signal):
    """
    Match complete words or phrases rather than
    arbitrary substrings.
    """

    pattern = (
        r"(?<!\w)"
        + re.escape(signal.casefold())
        + r"(?!\w)"
    )

    return bool(
        re.search(pattern, text.casefold())
    )


def calculate_category_relevance(
    keyword,
    news_items,
    category
):
    """
    Check whether a Google Trends topic has
    evidence related to the requested category.

    Returns:
        (is_relevant, matched_signals)

    This is category filtering, not a final
    trend validation or product extraction.
    """

    if category is None:
        return True, []

    category_name = normalize_text(
        category.get("name")
    )

    signals = CATEGORY_SIGNALS.get(
        category_name
    )

    if signals is None:
        description = normalize_text(
            category.get("description")
        )

        # Unknown database categories should not
        # automatically accept unrelated trends.
        signals = [
            description or category_name
        ]

    signals = [
        signal.casefold()
        for signal in signals
        if normalize_text(signal)
    ]

    if not signals:
        return False, []

    evidence_parts = [keyword]

    for item in news_items:
        evidence_parts.append(
            item.get("title") or ""
        )

    evidence_text = normalize_text(
        " ".join(evidence_parts)
    )

    matched_signals = [
        signal
        for signal in signals
        if contains_signal(
            evidence_text,
            signal
        )
    ]

    return bool(matched_signals), matched_signals


def extract_news_items(item):
    news_items = []

    for news_item in item.findall(
        f"{HT_NAMESPACE}news_item"
    ):
        news_title = normalize_text(
            news_item.findtext(
                f"{HT_NAMESPACE}news_item_title"
            )
        )

        news_url = normalize_text(
            news_item.findtext(
                f"{HT_NAMESPACE}news_item_url"
            )
        )

        news_source = normalize_text(
            news_item.findtext(
                f"{HT_NAMESPACE}news_item_source"
            )
        )

        if not news_title and not news_url:
            continue

        news_items.append({
            "title": news_title,
            "url": news_url,
            "source": news_source
        })

    return news_items


# ==================================================
# Main Discovery Collector
# ==================================================

def discover_google_trends(
    category=None,
    limit=30,
    geo="US"
):
    """
    Discover trending search topics from
    Google Trends RSS.

    When a category is supplied, retain only
    topics with category-related evidence.

    This is NOT a category-specific search
    endpoint. The RSS feed remains global
    for the selected geographic region.

    Read-only:
    - Does not save RawData
    - Does not create Keywords
    - Does not create Trends
    """

    category_id = (
        category.get("categoryId")
        if category
        else None
    )

    category_name = (
        category.get("name")
        if category
        else None
    )

    result = {
        "source": "Google Trends",
        "categoryId": category_id,
        "category": category_name,
        "status": "Error",
        "topics": [],
        "count": 0
    }

    try:
        limit = normalize_limit(limit)
        geo = normalize_geo(geo)

        response = requests.get(
            GOOGLE_TRENDS_RSS_URL,
            params={
                "geo": geo
            },
            headers={
                "User-Agent": (
                    "Mozilla/5.0 "
                    "(compatible; TrendDiscovery/1.0)"
                ),
                "Accept": (
                    "application/rss+xml, "
                    "application/xml, text/xml"
                )
            },
            timeout=HTTP_TIMEOUT
        )

        if response.status_code == 429:
            result["status"] = "RateLimited"
            result["message"] = (
                "Google Trends rate limit reached."
            )
            return result

        response.raise_for_status()

        root = ET.fromstring(
            response.content
        )

        topics = []
        seen_titles = set()

        total_feed_topics = 0
        filtered_out = 0

        # ==================================================
        # Process RSS Topics
        # ==================================================

        for item in root.findall(
            ".//channel/item"
        ):

            title = normalize_text(
                item.findtext("title")
            )

            if not title:
                continue

            normalized_title = title.casefold()

            if normalized_title in seen_titles:
                continue

            seen_titles.add(normalized_title)
            total_feed_topics += 1

            traffic = item.findtext(
                f"{HT_NAMESPACE}approx_traffic"
            )

            pub_date = item.findtext(
                "pubDate"
            )

            news_items = extract_news_items(
                item
            )

            # ==============================================
            # Category Relevance Filtering
            # ==============================================

            is_relevant, matched_signals = (
                calculate_category_relevance(
                    keyword=title,
                    news_items=news_items,
                    category=category
                )
            )

            if not is_relevant:
                filtered_out += 1
                continue

            topics.append({
                "keyword": title,
                "approxTraffic": traffic,
                "publishedAt": pub_date,
                "newsItems": news_items,
                "source": "Google Trends",
                "matchedCategorySignals": matched_signals
            })

            if len(topics) >= limit:
                break

        # ==================================================
        # Final Response
        # ==================================================

        result["status"] = "Success"
        result["topics"] = topics
        result["count"] = len(topics)

        result["totalFeedTopics"] = total_feed_topics
        result["filteredOut"] = filtered_out

        if category is not None and not topics:
            result["message"] = (
                "No category-relevant topics were found "
                "in the current Google Trends RSS feed."
            )

        return result

    except requests.RequestException:
        logger.exception(
            "Google Trends discovery request failed"
        )

        result["message"] = (
            "Google Trends RSS request failed."
        )
        return result

    except ET.ParseError:
        logger.exception(
            "Invalid Google Trends RSS response"
        )

        result["message"] = (
            "Google Trends returned invalid RSS/XML."
        )
        return result

    except (TypeError, ValueError):
        logger.exception(
            "Invalid Google Trends discovery parameters"
        )

        result["message"] = (
            "Invalid discovery parameters."
        )
        return result
