import json

from database.raw_data_repository import get_unprocessed_raw_data
from database.processed_data_repository import save_processed_data

from processing.text_cleaner import clean_text
from processing.nlp_processor import analyze_text
from processing.keyword_extractor import extract_keywords
from processing.sentiment_analyzer import analyze_sentiment
from processing.relevance_analyzer import calculate_relevance


def process_raw_data(limit=50):
    rows = get_unprocessed_raw_data(limit)

    processed_count = 0
    skipped_count = 0

    for row in rows:
        raw_data_id = row.rawDataId
        text_content = row.textContent
        raw_payload = row.rawPayload

        # ------------------------------------------
        # 1. Read the keyword used during collection
        # ------------------------------------------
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

        # ------------------------------------------
        # 2. Clean the raw text
        # ------------------------------------------
        cleaned_text = clean_text(text_content)

        if not cleaned_text:
            print(
                f"Skipped RawData {raw_data_id}: "
                "text is empty after cleaning."
            )
            skipped_count += 1
            continue

        # ------------------------------------------
        # 3. NLP analysis
        # ------------------------------------------
        nlp_tokens = analyze_text(cleaned_text)

        # ------------------------------------------
        # 4. Keyword extraction
        # ------------------------------------------
        extracted_keywords = extract_keywords(cleaned_text)

        keywords_json = json.dumps(
            extracted_keywords,
            ensure_ascii=False
        )

        # ------------------------------------------
        # 5. Sentiment analysis
        # ------------------------------------------
        sentiment_result = analyze_sentiment(cleaned_text)

        sentiment_label = sentiment_result["label"]
        sentiment_score = sentiment_result["score"]

        # ------------------------------------------
        # 6. Semantic relevance
        # ------------------------------------------
        relevance_score = calculate_relevance(
            cleaned_text,
            topic
        )

        # ------------------------------------------
        # 7. Save to ProcessedData
        # ------------------------------------------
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


def process_all_raw_data(batch_size=50):
    """
    Process all RawData records that do not yet
    have a corresponding ProcessedData record.
    """

    total_processed = 0
    total_skipped = 0

    while True:
        result = process_raw_data(
            limit=batch_size
        )

        total_processed += result["processed"]
        total_skipped += result["skipped"]

        # No unprocessed records were returned.
        if result["remaining_in_batch"] == 0:
            break

        # The last batch contained fewer records
        # than the requested batch size.
        if result["remaining_in_batch"] < batch_size:
            break

        # Safety: if a complete batch was returned
        # but nothing could be processed, stop to
        # avoid an endless loop.
        if result["processed"] == 0:
            break

    return {
        "processed": total_processed,
        "skipped": total_skipped
    }