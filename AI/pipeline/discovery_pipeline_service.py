
import logging
import threading

from pipeline.discovery_service import run_discovery

from processing.keyword_service import (
    get_or_create_keyword
)

from pipeline.pipeline_service import (
    run_keyword_pipeline
)

from database.trend_repository import (
    get_trends_by_category
)


logger = logging.getLogger(__name__)

_pipeline_lock = threading.Lock()

MAX_PIPELINE_PRODUCTS = 5


def get_saved_trends(keyword, category_id):
    """
    Retrieve saved trends for one keyword.
    """
    return get_trends_by_category(
        category_id=category_id,
        keyword=keyword
    )


def analyze_qualified_product(candidate, user_id):
    """
    Process one server-verified Discovery candidate.

    Existing keywords:
        Read saved trend results.

    New keywords:
        Create keyword using existing service.
        Run the original ML pipeline.
        Retrieve saved trend results.
    """

    keyword = candidate["keyword"]
    category_id = candidate["categoryId"]

    # ------------------------------------------
    # 1. Validate candidate qualification
    # ------------------------------------------

    if (
        candidate.get("qualified") is not True
        or candidate.get("qualificationStatus")
        != "Qualified"
        or candidate.get("keywordStatus")
        == "LookupError"
    ):
        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "NotQualified",
            "pipelineExecuted": False
        }

    # ------------------------------------------
    # 2. Existing keyword
    # ------------------------------------------

    if candidate.get("keywordStatus") == "Existing":
        try:
            trends = get_saved_trends(
                keyword,
                category_id
            )

            return {
                "keyword": keyword,
                "categoryId": category_id,
                "status": "Existing",
                "pipelineExecuted": False,
                "trends": trends,
                "message": (
                    "Existing keyword. "
                    "Saved trends were retrieved."
                )
            }

        except Exception:
            logger.exception(
                "Failed to retrieve trends for %s",
                keyword
            )

            return {
                "keyword": keyword,
                "categoryId": category_id,
                "status": "TrendRetrievalFailed",
                "pipelineExecuted": False
            }

    # ------------------------------------------
    # 3. Create new keyword
    # ------------------------------------------

    try:
        keyword_result = get_or_create_keyword(
            keyword=keyword,
            category_id=category_id,
            created_by_user_id=user_id
        )

    except Exception:
        logger.exception(
            "Keyword creation failed for %s",
            keyword
        )

        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "KeywordCreationFailed",
            "pipelineExecuted": False
        }

    creation_status = keyword_result.get("status")

    # Handle keyword created by another request.
    if creation_status == "Existing":
        try:
            trends = get_saved_trends(
                keyword,
                category_id
            )

            return {
                "keyword": keyword,
                "categoryId": category_id,
                "status": "Existing",
                "pipelineExecuted": False,
                "trends": trends
            }

        except Exception:
            logger.exception(
                "Trend lookup failed for %s",
                keyword
            )

            return {
                "keyword": keyword,
                "categoryId": category_id,
                "status": "TrendRetrievalFailed",
                "pipelineExecuted": False
            }

    if creation_status != "Created":
        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "KeywordCreationFailed",
            "pipelineExecuted": False,
            "details": keyword_result
        }

    created_keyword = keyword_result["keyword"]

    # ------------------------------------------
    # 4. Run original ML pipeline
    # ------------------------------------------

    try:
        pipeline_result = run_keyword_pipeline(
            keyword=created_keyword["keyword"],
            category_id=created_keyword["categoryId"]
        )

    except Exception:
        logger.exception(
            "ML pipeline failed for %s",
            keyword
        )

        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "PipelineFailed",
            "keywordCreated": True,
            "pipelineExecuted": True,
            "message": (
                "Keyword was created, "
                "but the pipeline raised an error."
            )
        }

    if not isinstance(pipeline_result, dict):
        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "PipelineFailed",
            "keywordCreated": True,
            "pipelineExecuted": True,
            "message": "Invalid pipeline response."
        }

    if pipeline_result.get("status") != "Completed":
        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "PipelineIncomplete",
            "keywordCreated": True,
            "pipelineExecuted": True,
            "pipeline": pipeline_result
        }

    # ------------------------------------------
    # 5. Verify history persistence
    # ------------------------------------------

    history_saved = (
        pipeline_result.get("history_saved") is True
    )

    # ------------------------------------------
    # 6. Retrieve stored trend
    # ------------------------------------------

    try:
        trends = get_saved_trends(
            keyword,
            category_id
        )

    except Exception:
        logger.exception(
            "Failed to retrieve saved trend for %s",
            keyword
        )

        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "TrendRetrievalFailed",
            "keywordCreated": True,
            "pipelineExecuted": True,
            "historySaved": history_saved,
            "trendId": pipeline_result.get("trend_id")
        }

    if not trends:
        return {
            "keyword": keyword,
            "categoryId": category_id,
            "status": "TrendNotFound",
            "keywordCreated": True,
            "pipelineExecuted": True,
            "historySaved": history_saved,
            "trendId": pipeline_result.get("trend_id")
        }

    # ------------------------------------------
    # 7. Return ML analysis
    # ------------------------------------------

    return {
        "keyword": keyword,
        "categoryId": category_id,
        "status": (
            "Completed"
            if history_saved
            else "HistorySaveFailed"
        ),
        "keywordCreated": True,
        "pipelineExecuted": True,
        "trendId": pipeline_result.get("trend_id"),
        "prediction": pipeline_result.get("prediction"),
        "confidence": pipeline_result.get("confidence"),
        "trendScore": pipeline_result.get("trend_score"),
        "validationStatus": pipeline_result.get(
            "validation_status"
        ),
        "shap": pipeline_result.get("shap"),
        "historySaved": history_saved,
        "trends": trends
    }


def run_discovery_with_ml(
    category_id,
    user_id=None,
    execute_pipeline=False,
    max_candidates=20,
    max_pipeline_products=3
):
    """
    Complete Discovery -> ML integration.

    Preview:
        Discover products and show qualification.
        No keyword creation or ML execution.

    Execute:
        Discover products.
        Select qualified products.
        Run existing keyword + ML pipeline.
        Retrieve saved trend results.

    No manual keyword input is required.
    """

    # ------------------------------------------
    # 1. Validate parameters
    # ------------------------------------------

    if (
        type(category_id) is not int
        or category_id < 1
    ):
        return {
            "status": "InvalidRequest",
            "message": "Invalid category_id."
        }

    if type(execute_pipeline) is not bool:
        return {
            "status": "InvalidRequest",
            "message": "execute_pipeline must be boolean."
        }

    if (
        type(max_candidates) is not int
        or not 1 <= max_candidates <= 50
    ):
        return {
            "status": "InvalidRequest",
            "message": "max_candidates must be 1-50."
        }

    if (
        type(max_pipeline_products) is not int
        or not 1 <= max_pipeline_products
        <= MAX_PIPELINE_PRODUCTS
    ):
        return {
            "status": "InvalidRequest",
            "message": (
                "max_pipeline_products must be 1-5."
            )
        }

    if execute_pipeline and (
        type(user_id) is not int
        or user_id < 1
    ):
        return {
            "status": "InvalidRequest",
            "message": (
                "A valid user_id is required "
                "when executing the pipeline."
            )
        }

    # ------------------------------------------
    # 2. Prevent concurrent executions
    # ------------------------------------------

    if not _pipeline_lock.acquire(blocking=False):
        return {
            "status": "AlreadyRunning",
            "message": (
                "Another Discovery ML request "
                "is currently running."
            )
        }

    try:
        # --------------------------------------
        # 3. Run read-only Discovery once
        # --------------------------------------

        discovery_result = run_discovery(
            category_id=category_id,
            dry_run=True,
            max_candidates=max_candidates
        )

        if discovery_result.get("status") != "DryRun":
            return {
                "status": "DiscoveryFailed",
                "discoveryStatus": discovery_result.get(
                    "status"
                ),
                "message": discovery_result.get(
                    "message",
                    "Discovery did not complete."
                ),
                "pipelineExecuted": False,
                "results": []
            }

        candidates = discovery_result.get(
            "candidates", []
        )

        # --------------------------------------
        # 4. Select qualified candidates
        # --------------------------------------

        qualified = [
            candidate
            for candidate in candidates
            if (
                candidate.get("qualified") is True
                and candidate.get(
                    "qualificationStatus"
                ) == "Qualified"
                and candidate.get("keywordStatus")
                in ("New", "Existing")
            )
        ]

        # --------------------------------------
        # 5. Preview mode (no DB writes)
        # --------------------------------------

        if not execute_pipeline:
            return {
                "status": "Preview",
                "categoryId": category_id,
                "executePipeline": False,
                "databaseModified": False,
                "totalCandidates": len(candidates),
                "qualifiedCandidates": len(qualified),
                "candidates": candidates,
                "sourceResults": discovery_result.get(
                    "source_results"
                ),
                "geminiExtraction": discovery_result.get(
                    "gemini_extraction"
                ),
                "results": []
            }

        # --------------------------------------
        # 6. Automatic ML handoff
        # --------------------------------------

        selected = qualified[:max_pipeline_products]

        results = []

        for candidate in selected:
            result = analyze_qualified_product(
                candidate=candidate,
                user_id=user_id
            )

            results.append(result)

        # --------------------------------------
        # 7. Summarize results
        # --------------------------------------

        completed = sum(
            1 for result in results
            if result["status"] == "Completed"
        )

        existing = sum(
            1 for result in results
            if result["status"] == "Existing"
        )

        failed = sum(
            1 for result in results
            if result["status"] not in (
                "Completed",
                "Existing"
            )
        )

        return {
            "status": (
                "NoQualifiedProducts"
                if not selected
                else (
                    "Completed"
                    if failed == 0
                    else "PartialSuccess"
                )
            ),
            "categoryId": category_id,
            "executePipeline": True,
            "totalCandidates": len(candidates),
            "qualifiedCandidates": len(qualified),
            "selectedProducts": len(selected),
            "completedProducts": completed,
            "existingProducts": existing,
            "failedProducts": failed,
            "results": results,
            "sourceResults": discovery_result.get(
                "source_results"
            ),
            "geminiExtraction": discovery_result.get(
                "gemini_extraction"
            )
        }

    except Exception:
        logger.exception(
            "Automatic Discovery ML execution failed"
        )

        return {
            "status": "Error",
            "message": (
                "Automatic Discovery ML execution failed."
            ),
            "results": []
        }

    finally:
        _pipeline_lock.release()
