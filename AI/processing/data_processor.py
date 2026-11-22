
import json

from database.raw_data_repository import get_unprocessed_raw_data
from database.processed_data_repository import save_processed_data

from processing.text_cleaner import clean_text
from processing.nlp_processor import analyze_text
from processing.keyword_extractor import extract_keywords
from processing.sentiment_analyzer import analyze_sentiment
from processing.relevance_analyzer import calculate_relevance


def process_raw_data(
    limit=50,
    keyword=None,
    category_id=None
):
    rows = get_unprocessed_raw_data(
        limit=limit,
        keyword=keyword,
        category_id=category_id
    )

    processed_count = 0
    skipped_count = 0

    for row in rows:
        raw_data_id = row.rawDataId
        text_content = row.textContent
        raw_payload = row.rawPayload

        try:
            payload = json.loads(raw_payload) if raw_payload else {}
        except (json.JSONDecodeError, TypeError):
            payload = {}

        topic = payload.get("keyword")

        if not topic:
            print(
                f"Skipped RawData {raw_data_id}: "
                "collection keyword not found."
            )
            skipped_count += 1
            continue

        cleaned_text = clean_text(text_content)

        if not cleaned_text:
            print(
                f"Skipped RawData {raw_data_id}: "
                "text is empty after cleaning."
            )
            skipped_count += 1
            continue

        nlp_tokens = analyze_text(cleaned_text)

        extracted_keywords = extract_keywords(cleaned_text)

        keywords_json = json.dumps(
            extracted_keywords,
            ensure_ascii=False
        )

        sentiment_result = analyze_sentiment(cleaned_text)

        sentiment_label = sentiment_result["label"]
        sentiment_score = sentiment_result["score"]

        relevance_score = calculate_relevance(
            cleaned_text,
            topic
        )

        save_processed_data(
            raw_data_id=raw_data_id,
            clean_text=cleaned_text,
            keywords=keywords_json,
            sentiment=sentiment_label,
            relevance_score=relevance_score
        )

        processed_count += 1

        print(
            f"Processed RawData {raw_data_id} | "
            f"Topic: {topic} | "
            f"Sentiment: {sentiment_label} "
            f"({sentiment_score}) | "
            f"Relevance: {relevance_score} | "
            f"NLP Tokens: {len(nlp_tokens)}"
        )

    return {
        "processed": processed_count,
        "skipped": skipped_count,
        "remaining_in_batch": len(rows)
    }


def process_all_raw_data(
    batch_size=50,
    keyword=None,
    category_id=None
):
    """
    Process unprocessed RawData records.

    When keyword and category_id are provided,
    only matching records are processed.

    Without filters, all unprocessed records
    remain eligible for processing.
    """

    total_processed = 0
    total_skipped = 0

    while True:
        result = process_raw_data(
            limit=batch_size,
            keyword=keyword,
            category_id=category_id
        )

        total_processed += result["processed"]
        total_skipped += result["skipped"]

        if result["remaining_in_batch"] == 0:
            break

        if result["remaining_in_batch"] < batch_size:
            break

        if result["processed"] == 0:
            break

    return {
        "processed": total_processed,
        "skipped": total_skipped
    }
