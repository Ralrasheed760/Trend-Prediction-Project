import json
import os
import re
from typing import Dict, List, Optional
import torch
from fastapi import FastAPI, HTTPException
from pydantic import BaseModel, Field
from sentence_transformers import SentenceTransformer, util
from spellchecker import SpellChecker

MODEL_NAME = "all-MiniLM-L6-v2"
CONFIG_PATH = os.path.join(os.path.dirname(os.path.abspath(__file__)), "validation_config.json")
with open(CONFIG_PATH, encoding="utf-8") as f:
    CONFIG: dict = json.load(f)

model = SentenceTransformer(MODEL_NAME)
spell = SpellChecker(language="en")

all_known_words = []
for terms in CONFIG.get("category_keywords", {}).values():
    all_known_words.extend(terms)
for key in ("known_words", "generic_keywords", "ambiguous_keywords"):
    all_known_words.extend(CONFIG.get(key, []))
spell.word_frequency.load_words([w.lower() for w in all_known_words])

app = FastAPI(title="Keyword Validation")

class CategoryIn(BaseModel):
    category_id: int
    name: str
    description: Optional[str] = None
    examples: List[str] = []

class ValidateRequest(BaseModel):
    keyword: str = Field(min_length=2, max_length=150)
    selected_category_id: int
    categories: List[CategoryIn]

class CategorySimilarity(BaseModel):
    category_id: int
    name: str
    similarity: float

class ValidateResponse(BaseModel):
    decision: str
    reason: str
    similarity: float
    required: float
    selected_category: str
    best_category: str
    best_similarity: float
    out_of_scope_similarity: float
    misspelled: List[str]
    scores: List[CategorySimilarity]
    message: str


_cache: Dict[str, torch.Tensor] = {}

def embed(texts: List[str]) -> torch.Tensor:
    if len(_cache) > 20000:
        _cache.clear()
    missing = [t for t in dict.fromkeys(texts) if t not in _cache]
    if missing:
        vecs = model.encode(missing, convert_to_tensor=True, normalize_embeddings=True)
        for t, v in zip(missing, vecs):
            _cache[t] = v
    return torch.stack([_cache[t] for t in texts])

def clean_description(desc: str) -> str:
    return re.sub(r"^Trends related to\s*", "", desc.strip(), flags=re.I)

def category_anchors(c: CategoryIn) -> List[str]:
    text = c.name.strip()
    if c.description:
        text += ". " + clean_description(c.description)
    
    category_specific_terms = CONFIG.get("category_keywords", {}).get(c.name, [])
    
    return [text] + [e.strip() for e in c.examples[:30] if e.strip()] + category_specific_terms

def top_mean(sims: torch.Tensor, k: int) -> float:
    k = max(1, min(k, len(sims)))
    return float(sims.topk(k).values.mean())

def core_name(kw: str, cfg: dict) -> str:
    """Strip version numbers and edition words: 'iPhone 17 Pro Max' -> 'iphone'."""
    drop = {w.lower() for w in cfg.get("model_suffix_words", [])}
    tokens = []
    for t in kw.lower().split():
        if any(ch.isdigit() for ch in t) or t in drop:
            continue
        tokens.append(t)
    return " ".join(tokens)

def compute_scores(kw: str, categories: List[CategoryIn]) -> dict:
    variants = [kw]
    core = core_name(kw, CONFIG)
    if core and core != kw.lower():
        variants.append(core)

    cats = {c.category_id: 0.0 for c in categories}
    oos = 0.0
    oos_anchors = CONFIG.get("out_of_scope_anchors", [])
    for v in variants:
        kv = embed([v])[0]
        for c in categories:
            sims = util.cos_sim(kv, embed(category_anchors(c)))[0]
            cats[c.category_id] = max(cats[c.category_id], top_mean(sims, CONFIG.get("top_k", 3)))
        if oos_anchors:
            sims = util.cos_sim(kv, embed(oos_anchors))[0]
            oos = max(oos, top_mean(sims, CONFIG.get("out_of_scope_top_k", 1)))
    return {"cats": cats, "oos": oos}

def local_known_terms(categories: List[CategoryIn]) -> set:
    words = set()
    for c in categories:
        for text in [c.name, c.description or ""] + list(c.examples):
            words.update(w.lower() for w in re.findall(r"[A-Za-z]+", text))
    return words

def _is_compound(w: str) -> bool:
    return any(w[:i] in spell and w[i:] in spell for i in range(3, len(w) - 2))

def spelling_hints(kw: str, known: set) -> List[dict]:
    hints = []
    for tok in re.findall(r"[A-Za-z]+", kw):
        w = tok.lower()
        if len(w) < 4 or w in known or w in spell or _is_compound(w):
            continue
        suggestion = spell.correction(w)
        if suggestion and suggestion != w:
            hints.append({"word": tok, "suggestion": suggestion})
    return hints

def _normalize(text: str) -> str:
    return re.sub(r"\s+", " ", text.strip().lower())

def known_specific_terms(categories: List[CategoryIn]) -> set:
    terms = set()
    for c in categories:
        terms.update(_normalize(e) for e in c.examples if e.strip())
    for words in CONFIG.get("category_keywords", {}).values():
        terms.update(_normalize(w) for w in words)
    return terms

def specificity_issue(kw: str, categories: List[CategoryIn], cfg: dict) -> Optional[str]:
    norm = _normalize(kw)
    if norm in known_specific_terms(categories):
        return None
    tokens = re.findall(r"[a-z]+", norm)
    if not tokens:
        return None
    ambiguous = {w.lower() for w in cfg.get("ambiguous_keywords", [])}
    if len(tokens) == 1 and tokens[0] in ambiguous:
        return "ambiguous"
    generic = {w.lower() for w in cfg.get("generic_keywords", [])}
    for c in categories:
        generic.update(re.findall(r"[a-z]+", c.name.lower()))
    if all(t in generic for t in tokens):
        return "too_generic"
    return None

def decide(kw: str, selected: CategoryIn, categories: List[CategoryIn],
           scores: dict, hints: List[dict], cfg: dict) -> ValidateResponse:
    cats = scores["cats"]
    names = {c.category_id: c.name for c in categories}
    sel_sim = cats[selected.category_id]
    best_id = max(cats, key=cats.get)
    best_sim = cats[best_id]
    oos = scores["oos"]

    acc_t = cfg["accept_threshold"]
    rej_t = cfg["reject_threshold"]
    margin = cfg["category_margin"]
    sel_name = selected.name
    best_name = names[best_id]
    specificity = specificity_issue(kw, categories, cfg)

    def pct(x: float) -> float:
        return round(max(0.0, x) * 100, 1)

    if not re.search(r"[A-Za-z]", kw):
        decision, reason = "reject", "invalid"
        msg = f'"{kw}" is not a valid keyword.'
    elif oos > best_sim + cfg.get("out_of_scope_margin", 0.0):
        decision, reason = "reject", "out_of_scope"
        msg = f'"{kw}" does not match any of our topics.'
    elif cfg.get("spellcheck", True) and hints:
        decision, reason = "review", "spelling"
        parts = [f'"{h["word"]}" (did you mean "{h["suggestion"]}"?)' for h in hints]
        msg = "Please check the spelling of: " + ", ".join(parts) + "."
    elif specificity == "too_generic":
        decision, reason = "review", "too_generic"
        msg = "Please provide a more specific topic."
    elif specificity == "ambiguous":
        decision, reason = "review", "ambiguous"
        msg = "Could you clarify what you mean by this keyword?"
    elif sel_sim >= acc_t and sel_sim >= best_sim - margin:
        decision, reason = "accept", "matched"
        msg = f'"{kw}" matches "{sel_name}".'
    elif best_id != selected.category_id and best_sim >= acc_t:
        decision, reason = "review", "other_category"
        msg = (f'"{kw}" seems more related to "{best_name}" than to '
               f'"{sel_name}". Please add it under "{best_name}" instead.')
    elif sel_sim >= rej_t:
        decision, reason = "review", "too_vague"
        msg = f'"{kw}" is not clear enough for "{sel_name}". Try a more specific phrase.'
    else:
        decision, reason = "reject", "unrelated"
        msg = f'"{kw}" does not match the selected topic.'

    return ValidateResponse(
        decision=decision,
        reason=reason,
        similarity=pct(sel_sim),
        required=pct(acc_t),
        selected_category=sel_name,
        best_category=best_name,
        best_similarity=pct(best_sim),
        out_of_scope_similarity=pct(oos),
        misspelled=[h["word"] for h in hints],
        scores=[CategorySimilarity(category_id=c.category_id, name=c.name, similarity=pct(cats[c.category_id]))
                for c in sorted(categories, key=lambda c: -cats[c.category_id])],
        message=msg,
    )

def evaluate(req: ValidateRequest) -> ValidateResponse:
    if not req.categories:
        raise HTTPException(status_code=400, detail="categories is empty")
    selected = next((c for c in req.categories if c.category_id == req.selected_category_id), None)
    if selected is None:
        raise HTTPException(status_code=400, detail="selected_category_id not found in categories")

    kw = re.sub(r"\s+", " ", req.keyword).strip()
    scores = compute_scores(kw, req.categories)
    hints = spelling_hints(kw, local_known_terms(req.categories))
    return decide(kw, selected, req.categories, scores, hints, CONFIG)

@app.post("/validate", response_model=ValidateResponse)
def validate(req: ValidateRequest):
    return evaluate(req)