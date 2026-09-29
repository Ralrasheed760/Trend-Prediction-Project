import spacy

nlp = spacy.load("en_core_web_sm")


def analyze_text(text):
    if not text:
        return []

    doc = nlp(text)

    tokens = []

    for token in doc:
        if (
            not token.is_stop
            and not token.is_punct
            and not token.is_space
        ):
            tokens.append(token.lemma_.lower())

    return tokens