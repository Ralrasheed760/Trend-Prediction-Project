import re
from sentence_transformers import SentenceTransformer, util

exec(open("test_cases.py", encoding="utf-8").read().split("def score(")[0])

EXTRA = [
    
    ("Consumer Technology", "Smart Glasses", True),
    ("Consumer Technology", "Electric Scooter", True),
    ("Consumer Technology", "Noise Cancelling Headphones", True),
    ("Shopping & Consumer Trends", "Flash Sale", True),
    ("Shopping & Consumer Trends", "Subscription Boxes", True),
    ("Shopping & Consumer Trends", "Loyalty Programs", True),
    ("Fashion & Beauty", "Vintage Fashion", True),
    ("Fashion & Beauty", "Nail Art", True),
    ("Fashion & Beauty", "Hair Color Trends", True),
    ("Health & Wellness", "Pilates", True),
    ("Health & Wellness", "Vitamin Supplements", True),
    ("Health & Wellness", "Mindfulness Apps", True),
    ("Food & Lifestyle", "Specialty Coffee", True),
    ("Food & Lifestyle", "Meal Kits", True),
    ("Food & Lifestyle", "Organic Snacks", True),
    ("Gaming", "Nintendo Switch", True),
    ("Gaming", "Battle Royale", True),
    ("Gaming", "Gaming Mouse", True),
    ("Travel & Tourism", "Eco Tourism", True),
    ("Travel & Tourism", "Airline Tickets", True),
    ("Travel & Tourism", "Camping Gear", True),
    # غلط
    ("Consumer Technology", "Wedding Cake", False),
    ("Consumer Technology", "Soccer Match", False),
    ("Consumer Technology", "Mortgage Rates", False),
    ("Shopping & Consumer Trends", "Quantum Physics", False),
    ("Shopping & Consumer Trends", "Heart Surgery", False),
    ("Shopping & Consumer Trends", "Ancient Egypt", False),
    ("Fashion & Beauty", "Database Server", False),
    ("Fashion & Beauty", "Car Insurance", False),
    ("Fashion & Beauty", "Football Scores", False),
    ("Health & Wellness", "Nuclear Reactor", False),
    ("Health & Wellness", "Used Cars", False),
    ("Health & Wellness", "Cryptocurrency", False),
    ("Food & Lifestyle", "Spacecraft Launch", False),
    ("Food & Lifestyle", "Tax Returns", False),
    ("Food & Lifestyle", "Graphics Card", False),
    ("Gaming", "Insulin Pump", False),
    ("Gaming", "Tractor Engines", False),
    ("Gaming", "Kitchen Knives", False),
    ("Travel & Tourism", "Machine Learning", False),
    ("Travel & Tourism", "Calculus Homework", False),
    ("Travel & Tourism", "Hair Dye", False),
]
ALL = TESTS + EXTRA

MODELS = ["all-MiniLM-L6-v2", "all-mpnet-base-v2", "BAAI/bge-small-en-v1.5"]
STRATEGIES = ["baseline", "no_boilerplate", "name_examples", "top3_mean", "centroid"]


def clean(desc):
    return re.sub(r"^Trends related to\s*", "", desc, flags=re.I)


def targets_for(cat, strategy):
    desc, examples = CATEGORIES[cat]
    if strategy == "baseline":
        return [f"{cat}. {desc}"] + examples
    if strategy == "name_examples":
        return [cat] + examples
    return [f"{cat}. {clean(desc)}"] + examples      

def score(model, kw, targets, strategy):
    emb = model.encode([kw] + targets, convert_to_tensor=True, normalize_embeddings=True)
    sims = util.cos_sim(emb[0], emb[1:])[0]
    if strategy == "top3_mean":
        return float(sims.topk(min(3, len(sims))).values.mean())
    if strategy == "centroid":
        return float(util.cos_sim(emb[0], emb[1:].mean(dim=0))[0])
    return float(sims.max())


def evaluate(rows):
    pos = [s for _, _, e, s in rows if e]
    neg = [s for _, _, e, s in rows if not e]
    auc = sum((p > n) + 0.5 * (p == n) for p in pos for n in neg) / (len(pos) * len(neg))
    best = None
    for t in sorted(set(pos + neg)):
        fr = sum(1 for p in pos if p < t)
        fa = sum(1 for n in neg if n >= t)
        if best is None or (fr + fa) < best[1] + best[2]:
            best = (t, fr, fa)
    return auc, best, min(pos) - max(neg)


results = []
for m_name in MODELS:
    print(f"\nLoading {m_name} ...")
    model = SentenceTransformer(m_name)
    for strat in STRATEGIES:
        rows = [(c, k, e, score(model, k, targets_for(c, strat), strat)) for c, k, e in ALL]
        auc, (t, fr, fa), gap = evaluate(rows)
        results.append((m_name, strat, auc, t, fr, fa, gap, rows))
        print(f"{m_name:<26} {strat:<15} AUC={auc:.3f}  best_t={t:.3f}  "
              f"false_reject={fr}  false_accept={fa}  gap={gap:+.3f}")

best = min(results, key=lambda r: (r[4] + r[5], -r[2]))
m_name, strat, auc, t, fr, fa, gap, rows = best
print(f"\nBEST: {m_name} + {strat}  threshold={t:.3f}  errors={fr + fa}/{len(ALL)}")
print("Misclassified at that threshold:")
for c, k, e, s in rows:
    if (s >= t) != e:
        print(f"  {'SHOULD ACCEPT' if e else 'SHOULD REJECT'} | {s:.3f} | {c} | {k}")