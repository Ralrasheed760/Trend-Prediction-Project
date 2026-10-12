import re

exec(open("test_improve.py", encoding="utf-8").read().split("MODELS = [")[0])

REAL_WRONG = [
]
REAL_RIGHT = [
]

DATA = ALL + [(c, k, False) for c, k in REAL_WRONG] + [(c, k, True) for c, k in REAL_RIGHT]

model = SentenceTransformer("all-MiniLM-L6-v2")


def clean(desc):
    return re.sub(r"^Trends related to\s*", "", desc, flags=re.I)


def top3(cat, kw):
    desc, examples = CATEGORIES[cat]
    targets = [f"{cat}. {clean(desc)}"] + examples
    emb = model.encode([kw] + targets, convert_to_tensor=True, normalize_embeddings=True)
    sims = util.cos_sim(emb[0], emb[1:])[0]
    return float(sims.topk(min(3, len(sims))).values.mean())


rows = [(top3(c, k), e, c, k) for c, k, e in DATA]
pos = sorted([r for r in rows if r[1]])
neg = sorted([r for r in rows if not r[1]], reverse=True)

print("Lowest 6 CORRECT words:")
for s, _, c, k in pos[:6]:
    print(f"  {s:.3f} | {c} | {k}")
print("\nHighest 6 WRONG words:")
for s, _, c, k in neg[:6]:
    print(f"  {s:.3f} | {c} | {k}")

lo, hi = pos[0][0], neg[0][0]
print(f"\nlowest correct = {lo:.3f}   highest wrong = {hi:.3f}   margin = {lo - hi:+.3f}")
if lo > hi:
    print(f"Suggested threshold (midpoint): {(lo + hi) / 2:.3f}")
else:
    print("OVERLAP: no single threshold separates them. See the lists above.")