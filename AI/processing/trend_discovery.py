
import logging
import re
import unicodedata
from difflib import SequenceMatcher

import spacy


logger = logging.getLogger(__name__)
nlp = spacy.load("en_core_web_sm")


# ==================================================
# Category Vocabulary
# ==================================================

CATEGORY_TERMS = {
    "Consumer Technology": {
        "smartphone", "phone", "laptop", "tablet",
        "smartwatch", "wearable", "headphones",
        "earbuds", "camera", "processor", "chip",
        "battery", "charger", "gpu", "cpu",
        "smart home", "foldable", "gadget",
        "device", "electronics", "wireless",
        "power bank", "speaker", "computer",
        "monitor", "technology", "tech"
    },
    "Shopping & Consumer Trends": {
        "shopping", "retail", "ecommerce",
        "e-commerce", "marketplace", "consumer",
        "online store", "discount", "subscription",
        "shopping app", "products"
    },
    "Fashion & Beauty": {
        "fashion", "beauty", "makeup", "cosmetics",
        "skincare", "haircare", "clothing",
        "outfit", "dress", "perfume", "fragrance",
        "lipstick", "serum", "sunscreen"
    },
    "Health & Wellness": {
        "health", "wellness", "fitness", "workout",
        "exercise", "sleep", "therapy", "gym",
        "yoga", "pilates", "recovery",
        "fitness tracker", "fitness equipment"
    },
    "Food & Lifestyle": {
        "food", "recipe", "coffee", "restaurant",
        "nutrition", "meal", "snack", "drink",
        "cooking", "beverage", "matcha", "dessert",
        "kitchen", "appliance"
    },
    "Gaming": {
        "gaming", "game", "console", "playstation",
        "xbox", "nintendo", "esports", "steam",
        "controller", "gameplay"
    },
    "Travel & Tourism": {
        "travel", "tourism", "hotel", "flight",
        "destination", "vacation", "resort",
        "airline", "airport", "cruise", "holiday",
        "luggage"
    }
}


# Recognition hints, not fixed trend keywords.

BRANDS = {
    "samsung", "apple", "sony", "asus",
    "dell", "lenovo", "xiaomi", "redmi",
    "realme", "motorola", "google", "pixel",
    "nvidia", "amd", "intel", "hp",
    "acer", "huawei", "honor", "oppo",
    "oneplus", "nothing", "anker",
    "bose", "jbl", "logitech", "razer",
    "microsoft", "amazon", "dyson",
    "garmin", "fitbit", "meta",
    "nintendo", "sephora", "nike",
    "adidas", "puma", "loreal"
}


PRODUCT_FAMILIES = {
    "galaxy", "zenbook", "vivobook", "thinkpad",
    "ideapad", "macbook", "iphone", "ipad",
    "pixel", "redmi", "razr", "xps",
    "inspiron", "latitude", "surface",
    "echo", "airpods", "geforce",
    "radeon", "ryzen", "core", "watch",
    "tab", "buds", "techlife", "powerbank",
    "homepod", "playstation", "xbox",
    "switch", "chromebook", "googlebook",
    "rog", "tuf", "predator"
}


PRODUCT_TYPES = {
    "phone", "smartphone", "tablet", "laptop",
    "notebook", "smartwatch", "watch", "earbuds",
    "headphones", "speaker", "camera", "monitor",
    "keyboard", "mouse", "charger", "battery",
    "power bank", "console", "controller",
    "headset", "projector", "router", "tv",
    "vacuum", "drone", "printer", "gpu",
    "processor", "device", "serum", "perfume",
    "lipstick", "sunscreen", "skincare", "makeup",
    "fragrance", "sneakers", "shoes", "bag",
    "luggage", "suitcase", "appliance", "coffee",
    "snack", "drink", "beverage", "game"
}


STOP_PHRASES = {
    "review", "reviews", "unboxing", "tested",
    "testing", "comparison", "compared",
    "launch", "launches", "launched",
    "unveils", "unveiled", "introduces",
    "introduced", "announces", "announced",
    "deals", "deal", "discount", "discounts",
    "sale", "sales", "price", "prices",
    "buy", "buying", "bought", "worth",
    "best", "coolest", "latest", "new",
    "free", "gift", "card", "offer",
    "offers", "hands-on", "hands", "first",
    "look", "explained", "guide",
    "versus", "vs", "against",
    "features", "specifications", "specs",
    "event", "fair", "conference",
    "expo", "summit", "debut",
    "kicks", "off", "global",
    "everyone", "actually", "fire",
    "products", "gadgets", "finds",
    "years", "months", "days",
    "lakh", "million", "billion"
}


GENERIC_TERMS = {
    "you", "your", "yours", "that", "this",
    "these", "those", "they", "them", "their",
    "we", "our", "us", "he", "she", "it",
    "who", "what", "where", "when", "why",
    "how", "someone", "something", "anything",
    "everything", "everyone", "anyone",
    "people", "person", "thing", "things",
    "hand", "hands", "way", "ways",
    "day", "days", "week", "month", "year",
    "news", "update", "latest", "today",
    "tomorrow", "yesterday", "video",
    "official", "story", "report",
    "article", "information", "details",
    "result", "results", "question",
    "answer", "one", "two", "three",
    "more", "most"
}


GENERIC_SINGLE_WORDS = {
    "phone", "phones", "headphones",
    "earbuds", "camera", "cameras",
    "battery", "batteries", "laptop",
    "laptops", "tablet", "tablets",
    "shopping", "fashion", "beauty",
    "health", "fitness", "food",
    "gaming", "travel", "technology",
    "speaker", "watch", "device",
    "gadgets", "products", "review"
}


# Explicit brand/family relationships are used
# only to reconstruct a brand that appears
# separately from its product name in a title.

BRAND_FAMILIES = {
    "asus": {"zenbook", "vivobook", "rog", "tuf"},
    "samsung": {"galaxy"},
    "apple": {
        "iphone", "ipad", "macbook",
        "airpods", "homepod"
    },
    "dell": {"xps", "inspiron", "latitude"},
    "lenovo": {"thinkpad", "ideapad"},
    "google": {"pixel"},
    "nvidia": {"geforce"},
    "amd": {"radeon", "ryzen"},
    "microsoft": {"surface"}
}


# ==================================================
# Normalization
# ==================================================

def normalize_keyword(value):
    if not isinstance(value, str):
        return ""

    value = unicodedata.normalize("NFKC", value)
    value = value.replace("’", "'")
    value = re.sub(r"\s+", " ", value).strip()

    return value.casefold()


def clean_phrase(value):
    if not isinstance(value, str):
        return ""

    value = unicodedata.normalize("NFKC", value)
    value = value.replace("’", "'")
    value = re.sub(r"\s+", " ", value).strip()

    # Remove standalone promotional "new",
    # including when it appears mid-phrase.
    value = re.sub(
        r"\bnew\b",
        " ",
        value,
        flags=re.IGNORECASE
    )

    value = re.sub(
        r"^(?:the|a|an|best|top|latest)\s+",
        "",
        value,
        flags=re.IGNORECASE
    )

    value = re.sub(
        r"^[^\w]+|[^\w]+$",
        "",
        value
    )

    value = re.sub(r"\s+", " ", value).strip()

    return value


def words_of(value):
    return re.findall(
        r"[a-z0-9]+",
        normalize_keyword(value)
    )


def contains_term(text, term):
    return bool(
        re.search(
            r"(?<!\w)"
            + re.escape(term.casefold())
            + r"(?!\w)",
            normalize_keyword(text)
        )
    )


def has_any_term(text, terms):
    return any(
        contains_term(text, term)
        for term in terms
    )


def has_model_identifier(value):
    words = words_of(value)

    return any(
        any(char.isalpha() for char in word)
        and any(char.isdigit() for char in word)
        for word in words
    ) or any(
        word.isdigit() and len(word) <= 4
        for word in words
    )


def model_tokens(value):
    return {
        word
        for word in words_of(value)
        if any(char.isdigit() for char in word)
    }


def get_lemmas(value):
    if not isinstance(value, str):
        return set()

    doc = nlp(value)

    return {
        token.lemma_.casefold()
        for token in doc
        if not token.is_space
        and not token.is_punct
        and not token.is_stop
        and token.lemma_.casefold()
        not in GENERIC_TERMS
    }


# ==================================================
# Candidate Quality
# ==================================================

def is_valid_candidate(keyword):
    keyword = clean_phrase(keyword)
    normalized = normalize_keyword(keyword)

    if not normalized:
        return False

    if len(normalized) < 3 or len(normalized) > 80:
        return False

    words = words_of(keyword)

    if not 2 <= len(words) <= 8:
        return False

    if not re.search(r"[a-z]", normalized):
        return False

    if normalized in GENERIC_TERMS:
        return False

    if normalized in GENERIC_SINGLE_WORDS:
        return False

    if words[0] in STOP_PHRASES:
        return False

    if words[-1] in STOP_PHRASES:
        return False

    if any(
        word in {
            "review", "unboxing", "deals",
            "launches", "launched", "unveiled",
            "event", "fair", "conference"
        }
        for word in words
    ):
        return False

    if re.match(r"^\s*[$£€₹]\s*\d", keyword):
        return False

    if words[0].isdigit():
        return False

    if re.match(
        r"^\d+(?:mah|w|gb|tb|hz)\b",
        normalized
    ):
        return False

    has_brand = has_any_term(keyword, BRANDS)
    has_family = has_any_term(
        keyword,
        PRODUCT_FAMILIES
    )
    has_type = has_any_term(
        keyword,
        PRODUCT_TYPES
    )
    has_model = has_model_identifier(keyword)

    if not (
        (has_brand and (has_family or has_type or has_model))
        or (has_family and has_model)
    ):
        return False

    return True


def product_quality_score(keyword):
    if not is_valid_candidate(keyword):
        return 0

    words = words_of(keyword)
    score = 0

    if has_any_term(keyword, BRANDS):
        score += 4

    if has_any_term(keyword, PRODUCT_FAMILIES):
        score += 4

    if has_any_term(keyword, PRODUCT_TYPES):
        score += 2

    if has_model_identifier(keyword):
        score += 5

    if 3 <= len(words) <= 6:
        score += 2

    if len(words) > 6:
        score -= 2

    return score


# ==================================================
# Product Extraction
# ==================================================

def split_title_segments(text):
    if not isinstance(text, str):
        return []

    text = unicodedata.normalize("NFKC", text)

    text = re.sub(
        r"#[A-Za-z0-9_]+",
        " ",
        text
    )

    segments = re.split(
        r"\s+[—–|]\s+|[!?]+|:\s+",
        text
    )

    return [
        segment.strip()
        for segment in segments
        if segment.strip()
    ]


def extract_brand_model_spans(text):
    doc = nlp(text[:3000])
    phrases = []

    for index, token in enumerate(doc):
        token_word = token.text.casefold()

        if (
            token_word not in BRANDS
            and token_word not in PRODUCT_FAMILIES
        ):
            continue

        start = index
        end = index + 1

        if index > 0:
            previous = doc[index - 1]

            if previous.text.casefold() in BRANDS:
                start = index - 1

        while end < len(doc) and end - start < 9:
            current = doc[end]
            word = current.text.casefold()

            if current.is_punct:
                if current.text in {"-", "+"}:
                    end += 1
                    continue
                break

            if current.is_stop:
                break

            if word in STOP_PHRASES:
                break

            if current.pos_ in {
                "VERB", "AUX", "ADP",
                "DET", "PRON", "CCONJ"
            }:
                break

            if current.pos_ in {
                "PROPN", "NOUN", "NUM", "ADJ"
            }:
                end += 1
                continue

            if has_model_identifier(current.text):
                end += 1
                continue

            break

        phrase = clean_phrase(
            doc[start:end].text
        )

        if is_valid_candidate(phrase):
            phrases.append(phrase)

    return phrases


def attach_explicit_brand(phrase, segment):
    """
    Attach a brand only when a known family
    relationship is present in the same segment.

    Example:
    ASUS Kicks Off ... Zenbook 14
    -> ASUS Zenbook 14

    This does not infer brands for unknown
    product families.
    """

    phrase = clean_phrase(phrase)

    if not is_valid_candidate(phrase):
        return phrase

    if has_any_term(phrase, BRANDS):
        return phrase

    for brand, families in BRAND_FAMILIES.items():

        if not contains_term(segment, brand):
            continue

        if not has_any_term(phrase, families):
            continue

        # Only one explicit brand in the segment
        # avoids attaching a brand from an
        # unrelated product mentioned alongside it.
        present_brands = [
            item
            for item in BRANDS
            if contains_term(segment, item)
        ]

        if len(present_brands) != 1:
            continue

        brand_text = next(
            (
                word
                for word in segment.split()
                if word.casefold().strip(".,:;!?")
                == brand
            ),
            brand.title()
        )

        combined = clean_phrase(
            f"{brand_text} {phrase}"
        )

        if is_valid_candidate(combined):
            return combined

    return phrase


def extract_candidate_phrases(text, max_phrases=30):
    if not isinstance(text, str) or not text.strip():
        return []

    try:
        max_phrases = max(
            1,
            min(int(max_phrases), 100)
        )
    except (TypeError, ValueError):
        max_phrases = 30

    raw_phrases = []

    for segment in split_title_segments(text):

        segment_phrases = extract_brand_model_spans(
            segment
        )

        doc = nlp(segment[:3000])

        for chunk in doc.noun_chunks:
            segment_phrases.append(chunk.text)

        for entity in doc.ents:
            if entity.label_ in {
                "ORG", "PRODUCT", "WORK_OF_ART"
            }:
                segment_phrases.append(entity.text)

        for phrase in segment_phrases:
            phrase = clean_phrase(phrase)

            if not is_valid_candidate(phrase):
                continue

            phrase = attach_explicit_brand(
                phrase,
                segment
            )

            raw_phrases.append(phrase)

    valid_phrases = []
    seen = set()

    for raw_phrase in raw_phrases:
        phrase = clean_phrase(raw_phrase)
        normalized = normalize_keyword(phrase)

        if normalized in seen:
            continue

        if not is_valid_candidate(phrase):
            continue

        seen.add(normalized)
        valid_phrases.append(phrase)

    # Remove incomplete prefixes/suffixes of
    # a more specific product name.
    filtered = []

    for phrase in valid_phrases:
        phrase_words = words_of(phrase)
        phrase_models = model_tokens(phrase)

        is_incomplete = False

        for other in valid_phrases:
            if phrase == other:
                continue

            other_words = words_of(other)

            if len(other_words) <= len(phrase_words):
                continue

            if phrase_models and not phrase_models.issubset(
                model_tokens(other)
            ):
                continue

            phrase_text = normalize_keyword(phrase)
            other_text = normalize_keyword(other)

            if (
                other_text.startswith(phrase_text + " ")
                or other_text.endswith(" " + phrase_text)
            ):
                is_incomplete = True
                break

        if not is_incomplete:
            filtered.append(phrase)

    filtered.sort(
        key=lambda phrase: (
            -product_quality_score(phrase),
            -len(words_of(phrase)),
            phrase.casefold()
        )
    )

    return filtered[:max_phrases]


# ==================================================
# Category Classification
# ==================================================

def match_category_terms(text, category_name):
    terms = CATEGORY_TERMS.get(
        category_name,
        set()
    )

    return {
        term
        for term in terms
        if contains_term(text, term)
    }


def classify_candidate(
    keyword,
    categories,
    context="",
    suggested_category=None
):
    if not is_valid_candidate(keyword):
        return None

    scores = {}

    for category in categories:
        category_id = category.get("categoryId")
        category_name = category.get("name")

        if not category_name:
            continue

        keyword_matches = match_category_terms(
            keyword,
            category_name
        )

        context_matches = match_category_terms(
            context,
            category_name
        )

        score = (
            4 * len(keyword_matches)
            + min(len(context_matches), 4)
        )

        if category_id == suggested_category:
            if keyword_matches or context_matches:
                score += 2

        if score > 0:
            scores[category_id] = score

    if not scores:
        return None

    best_score = max(scores.values())

    winners = [
        category_id
        for category_id, score in scores.items()
        if score == best_score
    ]

    if len(winners) != 1:
        return None

    return next(
        (
            category
            for category in categories
            if category.get("categoryId") == winners[0]
        ),
        None
    )


# ==================================================
# Conservative Candidate Matching
# ==================================================

def candidate_similarity(first, second):
    first_normalized = normalize_keyword(first)
    second_normalized = normalize_keyword(second)

    if first_normalized == second_normalized:
        return 1.0

    first_models = model_tokens(first)
    second_models = model_tokens(second)

    if (
        first_models
        and second_models
        and first_models != second_models
    ):
        return 0.0

    first_lemmas = get_lemmas(first)
    second_lemmas = get_lemmas(second)

    if not first_lemmas or not second_lemmas:
        return 0.0

    shared = first_lemmas & second_lemmas
    union = first_lemmas | second_lemmas

    if len(shared) < 2:
        return 0.0

    jaccard = len(shared) / len(union)

    similarity = SequenceMatcher(
        None,
        first_normalized,
        second_normalized
    ).ratio()

    return (
        0.7 * jaccard
        + 0.3 * similarity
    )


def find_matching_candidate(
    candidates,
    category_id,
    keyword,
    threshold=0.84
):
    best_key = None
    best_score = 0.0

    for key, candidate in candidates.items():
        if candidate["categoryId"] != category_id:
            continue

        score = candidate_similarity(
            keyword,
            candidate["keyword"]
        )

        if (
            score >= threshold
            and score > best_score
        ):
            best_score = score
            best_key = key

    return best_key


# ==================================================
# Candidate Building
# ==================================================

def build_discovery_candidates(
    categories,
    news_results=None,
    youtube_results=None,
    google_results=None,
    max_candidates=50
):
    """
    Read-only discovery candidate builder.

    Compatible with discovery_service.py.
    Does not modify Active Keywords or SQL Server.
    """

    try:
        max_candidates = max(
            1,
            min(int(max_candidates), 100)
        )
    except (TypeError, ValueError):
        max_candidates = 50

    candidates = {}

    def add_candidate(
        keyword,
        source,
        context="",
        suggested_category=None,
        evidence_id=None,
        evidence_url=None,
        evidence_title=None,
        published_at=None
    ):
        phrase = clean_phrase(keyword)

        if not is_valid_candidate(phrase):
            return

        category = classify_candidate(
            keyword=phrase,
            categories=categories,
            context=context,
            suggested_category=suggested_category
        )

        if category is None:
            return

        category_id = category["categoryId"]
        normalized = normalize_keyword(phrase)
        exact_key = (category_id, normalized)

        if exact_key in candidates:
            key = exact_key
        else:
            key = find_matching_candidate(
                candidates,
                category_id,
                phrase
            )

        if key is None:
            key = exact_key

            candidates[key] = {
                "keyword": phrase,
                "categoryId": category_id,
                "category": category["name"],
                "sources": set(),
                "evidence": [],
                "evidence_ids": set()
            }

        candidate = candidates[key]
        candidate["sources"].add(source)

        if evidence_id is None:
            return

        evidence_key = (
            source,
            str(evidence_id)
        )

        if evidence_key in candidate["evidence_ids"]:
            return

        candidate["evidence_ids"].add(
            evidence_key
        )

        candidate["evidence"].append({
            "source": source,
            "title": evidence_title or phrase,
            "url": evidence_url,
            "publishedAt": published_at
        })

    # --------------------------------------------------
    # News API
    # --------------------------------------------------

    for result in news_results or []:
        if not isinstance(result, dict):
            continue

        if result.get("status") != "Success":
            continue

        for article in result.get("articles") or []:
            if not isinstance(article, dict):
                continue

            title = article.get("title") or ""
            description = article.get("description") or ""
            url = article.get("url")

            if not url:
                continue

            for phrase in extract_candidate_phrases(title):
                add_candidate(
                    keyword=phrase,
                    source="News API",
                    context=f"{title} {description}",
                    suggested_category=article.get(
                        "categoryId",
                        result.get("categoryId")
                    ),
                    evidence_id=url,
                    evidence_url=url,
                    evidence_title=title,
                    published_at=article.get(
                        "publishedAt"
                    )
                )

    # --------------------------------------------------
    # YouTube
    # --------------------------------------------------

    for result in youtube_results or []:
        if not isinstance(result, dict):
            continue

        if result.get("status") != "Success":
            continue

        for video in result.get("videos") or []:
            if not isinstance(video, dict):
                continue

            title = video.get("title") or ""
            description = video.get("description") or ""
            video_id = video.get("videoId")

            if not video_id:
                continue

            url = (
                video.get("url")
                or (
                    "https://www.youtube.com/watch?v="
                    + str(video_id)
                )
            )

            for phrase in extract_candidate_phrases(title):
                add_candidate(
                    keyword=phrase,
                    source="YouTube",
                    context=f"{title} {description}",
                    suggested_category=video.get(
                        "categoryId",
                        result.get("categoryId")
                    ),
                    evidence_id=video_id,
                    evidence_url=url,
                    evidence_title=title,
                    published_at=video.get(
                        "publishedAt"
                    )
                )

    # --------------------------------------------------
    # Google Trends
    # --------------------------------------------------

    for result in google_results or []:
        if not isinstance(result, dict):
            continue

        if result.get("status") != "Success":
            continue

        for topic in result.get("topics") or []:
            if not isinstance(topic, dict):
                continue

            keyword = topic.get("keyword") or ""
            news_items = topic.get("newsItems") or []

            context_parts = []

            for item in news_items:
                if isinstance(item, dict):
                    context_parts.append(
                        item.get("title") or ""
                    )

            add_candidate(
                keyword=keyword,
                source="Google Trends",
                context=" ".join(context_parts),
                suggested_category=result.get(
                    "categoryId"
                ),
                evidence_id=normalize_keyword(
                    keyword
                ),
                evidence_title=keyword,
                published_at=topic.get(
                    "publishedAt"
                )
            )

    # --------------------------------------------------
    # Ranking and Output
    # --------------------------------------------------

    ranked = []

    for candidate in candidates.values():
        sources = sorted(candidate["sources"])
        evidence = candidate["evidence"]

        ranked.append({
            "keyword": candidate["keyword"],
            "categoryId": candidate["categoryId"],
            "category": candidate["category"],
            "sources": sources,
            "evidenceCount": len(evidence),
            "sourceCount": len(sources),
            "evidence": evidence
        })

    ranked.sort(
        key=lambda item: (
            -item["sourceCount"],
            -item["evidenceCount"],
            -product_quality_score(
                item["keyword"]
            ),
            item["keyword"].casefold()
        )
    )

    return ranked[:max_candidates]

