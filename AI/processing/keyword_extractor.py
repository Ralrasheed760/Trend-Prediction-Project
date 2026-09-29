import spacy

nlp = spacy.load("en_core_web_sm")


def extract_keywords(text):
    if not text or not text.strip():
        return []

    doc = nlp(text)

    keywords = []

    for token in doc:
        if (
            token.is_alpha
            and not token.is_stop
            and not token.is_punct
            and token.pos_ in {"NOUN", "PROPN", "ADJ"}
        ):
            keyword = token.lemma_.lower()

            if keyword not in keywords:
                keywords.append(keyword)

    return keywords