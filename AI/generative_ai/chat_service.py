import os
import time

from dotenv import load_dotenv
from google import genai

from generative_ai.prompt_builder import build_trend_chat_prompt


# ==================================================
# Environment Configuration
# ==================================================

load_dotenv()

GEMINI_API_KEY = os.getenv("GEMINI_API_KEY")

if not GEMINI_API_KEY:
    raise ValueError(
        "GEMINI_API_KEY was not found in the .env file."
    )


# ==================================================
# Gemini Client
# ==================================================

client = genai.Client(
    api_key=GEMINI_API_KEY
)


# ==================================================
# Gemini Model Configuration
# ==================================================

GEMINI_MODEL = "gemini-3.1-flash-lite"

MAX_RETRIES = 2
RETRY_DELAY_SECONDS = 2


# ==================================================
# Generative AI Trend Chat
# ==================================================

def generate_trend_chat_response(
    keyword,
    category_id,
    question,
    prediction,
    confidence,
    trend_score,
    validation_status,
    features,
    shap_values
):
    """
    Generate a natural-language explanation of the
    system's existing trend analysis and ML results.

    Gemini only explains the results produced by the
    system. It does not create, replace, or recalculate
    the ML prediction.
    """

    # ----------------------------------------------
    # Build grounded prompt
    # ----------------------------------------------

    prompt = build_trend_chat_prompt(
        keyword=keyword,
        category_id=category_id,
        question=question,
        prediction=prediction,
        confidence=confidence,
        trend_score=trend_score,
        validation_status=validation_status,
        features=features,
        shap_values=shap_values
    )

    # ----------------------------------------------
    # Send request to Gemini
    # Retry temporary service failures
    # ----------------------------------------------

    for attempt in range(MAX_RETRIES + 1):

        try:
            response = client.models.generate_content(
                model=GEMINI_MODEL,
                contents=prompt
            )

            if not response.text:
                return {
                    "status": "Error",
                    "answer": None,
                    "message": (
                        "The AI assistant returned "
                        "an empty response."
                    )
                }

            return {
                "status": "Success",
                "answer": response.text,
                "message": None
            }

        except Exception as error:

            error_message = str(error)

            # --------------------------------------
            # Temporary Gemini service error
            # --------------------------------------

            is_temporary_error = (
                "503" in error_message
                or "UNAVAILABLE" in error_message
                or "high demand" in error_message.lower()
            )

            if (
                is_temporary_error
                and attempt < MAX_RETRIES
            ):
                time.sleep(RETRY_DELAY_SECONDS)
                continue

            # --------------------------------------
            # Free-tier / rate-limit error
            # --------------------------------------

            is_rate_limit = (
                "429" in error_message
                or "RESOURCE_EXHAUSTED" in error_message
                or "rate limit" in error_message.lower()
                or "quota" in error_message.lower()
            )

            if is_rate_limit:
                return {
                    "status": "Unavailable",
                    "answer": None,
                    "message": (
                        "The AI assistant has reached "
                        "its current usage limit. "
                        "Please try again later."
                    )
                }

            # --------------------------------------
            # Gemini temporarily unavailable
            # --------------------------------------

            if is_temporary_error:
                return {
                    "status": "Unavailable",
                    "answer": None,
                    "message": (
                        "The AI assistant is temporarily "
                        "unavailable due to high demand. "
                        "Please try again shortly."
                    )
                }

            # --------------------------------------
            # Other unexpected API error
            # --------------------------------------

            return {
                "status": "Error",
                "answer": None,
                "message": (
                    "The AI assistant could not process "
                    "the request at this time."
                )
            }

    # ----------------------------------------------
    # Safety fallback
    # ----------------------------------------------

    return {
        "status": "Unavailable",
        "answer": None,
        "message": (
            "The AI assistant is temporarily unavailable."
        )
    }