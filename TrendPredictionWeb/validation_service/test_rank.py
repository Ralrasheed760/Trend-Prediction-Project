from sentence_transformers import SentenceTransformer, util

# نقرأ البيانات (CATEGORIES و TESTS) من test_cases.py بدون ما نشغل اختباره
exec(open("test_cases.py", encoding="utf-8").read().split("def score(")[0])

model = SentenceTransformer("all-MiniLM-L6-v2")


def cat_score(keyword, name, desc, examples):
    targets = [f"{name}. {desc}"] + examples
    emb = model.encode([keyword] + targets, convert_to_tensor=True)
    return float(util.cos_sim(emb[0], emb[1:])[0].max())


rows = []
for cat, kw, expected in TESTS:
    scores = {c: cat_score(kw, c, d, ex) for c, (d, ex) in CATEGORIES.items()}
    own = scores[cat]
    ranked = sorted(scores, key=scores.get, reverse=True)
    best_other = max(v for c, v in scores.items() if c != cat)
    rows.append({"exp": expected, "own": own, "rank": ranked.index(cat) + 1,
                 "margin": own - best_other})
    print(f"{'VALID  ' if expected else 'INVALID'} | own={own:.3f} | rank={ranked.index(cat) + 1}"
          f" | best_other={best_other:.3f} | {cat} | {kw}")


def evaluate(rule):
    fr = sum(1 for r in rows if r["exp"] and not rule(r))
    fa = sum(1 for r in rows if not r["exp"] and rule(r))
    return fr, fa


print("\nRule                                   false_rejects  false_accepts")
for t in (0.15, 0.20, 0.25, 0.30):
    rules = {
        f"own >= {t}": lambda r, t=t: r["own"] >= t,
        f"own >= {t} and rank == 1": lambda r, t=t: r["own"] >= t and r["rank"] == 1,
        f"own >= {t} and margin >= -0.05": lambda r, t=t: r["own"] >= t and r["margin"] >= -0.05,
        f"own >= {t} and margin >= -0.10": lambda r, t=t: r["own"] >= t and r["margin"] >= -0.10,
    }
    for name, rule in rules.items():
        fr, fa = evaluate(rule)
        print(f"{name:<38} {fr:<14} {fa}")