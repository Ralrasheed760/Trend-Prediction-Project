from sentence_transformers import SentenceTransformer, util

# Load the model once when the application starts
model = SentenceTransformer("all-MiniLM-L6-v2")


def calculate_relevance(text, topic):
    if not text or not text.strip():
        return 0.0

    if not topic or not topic.strip():
        return 0.0

    embeddings = model.encode(
        [topic, text],
        convert_to_tensor=True
    )

    similarity = util.cos_sim(
        embeddings[0],
        embeddings[1]
    ).item()

    # Keep the score between 0 and 1
    relevance_score = max(0.0, min(1.0, similarity))

    return round(relevance_score, 4)