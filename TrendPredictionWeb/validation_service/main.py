from typing import List, Optional
from fastapi import FastAPI
from pydantic import BaseModel, Field
from sentence_transformers import SentenceTransformer, util

model = SentenceTransformer("all-MiniLM-L6-v2")

THRESHOLD = 0.25

app = FastAPI(title="Keyword Validation")

class ValidateRequest(BaseModel):
    keyword: str = Field(min_length=2, max_length=150)
    category_name: str
    category_description: Optional[str] = None
    examples: List[str] = []

class ValidateResponse(BaseModel):
    is_relevant: bool
    score: float
    threshold: float

@app.post("/validate", response_model=ValidateResponse)
def validate(req: ValidateRequest):
    category_text = req.category_name.strip()
    if req.category_description:
        category_text += ". " + req.category_description.strip()
    
    targets = [category_text] + req.examples[:30]
    embeddings = model.encode([req.keyword.strip()] + targets, convert_to_tensor=True)
    sims = util.cos_sim(embeddings[0], embeddings[1:])[0]
    score = round(max(0.0, min(1.0, float(sims.max()))), 4)
    
    return ValidateResponse(
        is_relevant=score >= THRESHOLD,
        score=score,
        threshold=THRESHOLD
    )