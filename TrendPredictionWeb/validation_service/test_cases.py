import json
import urllib.error
import urllib.request

URL = "http://127.0.0.1:8001/validate"

CATEGORIES = {
    "Consumer Technology": (
        "Technology products and devices used by consumers.",
        ["Smartwatch", "Wireless Earbuds", "Foldable Phone", "Power Bank", "Smart Home Devices"]
    ),
    "Shopping & Consumer Trends": (
        "Trends related to shopping and consumer behavior.",
        ["Online Shopping", "Black Friday", "Fashion Trends", "Consumer Behavior", "Sustainable Products"]
    ),
    "Fashion & Beauty": (
        "Trends related to fashion, beauty, and personal care.",
        ["Skincare Routine", "Makeup Trends", "Sustainable Fashion", "Sneakers", "Perfume"]
    ),
    "Health & Wellness": (
        "Trends related to health, wellness, fitness, and lifestyle.",
        ["Mental Health Awareness", "Home Workout", "Weight Loss", "Skincare", "Sleep Tracking"]
    ),
    "Food & Lifestyle": (
        "Trends related to food, nutrition, and lifestyle.",
        ["Healthy Food", "Food Delivery", "Coffee Trends", "Plant-based Food", "Meal Prep"]
    ),
    "Gaming": (
        "Trends related to games, gaming culture, esports, and gaming products.",
        ["New Game Releases", "Gaming Setup", "Esports Merchandise", "Mobile Gaming"]
    ),
    "Travel & Tourism": (
        "Trends related to travel, destinations, tourism, and travel products.",
        ["Travel Destinations", "Staycation", "Budget Travel", "Travel Gadgets"]
    ),
}
IDS = {name: i for i, name in enumerate(CATEGORIES, start=1)}

def categories_payload():
    return [
        {"category_id": IDS[n], "name": n, "description": d, "examples": ex}
        for n, (d, ex) in CATEGORIES.items()
    ]

def post(body):
    req = urllib.request.Request(URL, json.dumps(body).encode(), {"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            return r.status, json.load(r)
    except urllib.error.HTTPError as e:
        return e.code, None

def validate(category, keyword):
    return post({
        "keyword": keyword,
        "selected_category_id": IDS[category],
        "categories": categories_payload(),
    })

# (category, keyword, expected, expected_reason)
# expected: "accept" | "not_accept" | "review" | "reject"
TESTS = [
    ("Consumer Technology", "Virtual Reality Headset", "accept", None),
    ("Consumer Technology", "Laptop", "accept", None),
    ("Consumer Technology", "Wireless Charger", "accept", None),
    ("Shopping & Consumer Trends", "Cyber Monday", "accept", None),
    ("Shopping & Consumer Trends", "Buy Now Pay Later", "accept", None),
    ("Fashion & Beauty", "Hair Care", "accept", None),
    ("Fashion & Beauty", "Streetwear", "accept", None),
    ("Health & Wellness", "Yoga", "accept", None),
    ("Health & Wellness", "Intermittent Fasting", "accept", None),
    ("Health & Wellness", "Pilates", "accept", None),
    ("Food & Lifestyle", "Vegan Recipes", "accept", None),
    ("Food & Lifestyle", "Air Fryer Recipes", "accept", None),
    ("Gaming", "PlayStation", "accept", None),
    ("Gaming", "Twitch Streaming", "accept", None),
    ("Travel & Tourism", "Hotel Booking", "accept", None),
    ("Travel & Tourism", "Solo Travel", "accept", None),
    ("Consumer Technology", "Apple iPhone", "accept", None),
    # unrelated / other category
    ("Consumer Technology", "Pizza", "not_accept", None),
    ("Shopping & Consumer Trends", "Volcano Eruption", "not_accept", None),
    ("Fashion & Beauty", "Tractor Engines", "not_accept", None),
    ("Health & Wellness", "Stock Market", "not_accept", None),
    ("Health & Wellness", "Gaming Setup", "not_accept", None),
    ("Food & Lifestyle", "Smartphone", "not_accept", None),
    ("Gaming", "Wedding Dresses", "not_accept", None),
    ("Travel & Tourism", "Cryptocurrency", "not_accept", None),
    # generic / ambiguous (new policy, needs team approval)
    ("Consumer Technology", "Product", "review", "too_generic"),
    ("Consumer Technology", "Technology", "review", "too_generic"),
    ("Consumer Technology", "Apple", "review", "ambiguous"),
    # spelling
    ("Consumer Technology", "Smartwach", "review", "spelling"),
]

EDGE_CASES = [
    ("empty keyword", {"keyword": "", "selected_category_id": 1, "categories": categories_payload()}, 422),
    ("keyword too long", {"keyword": "a" * 151, "selected_category_id": 1, "categories": categories_payload()}, 422),
    ("unknown category id", {"keyword": "Laptop", "selected_category_id": 999, "categories": categories_payload()}, 400),
    ("empty categories", {"keyword": "Laptop", "selected_category_id": 1, "categories": []}, 400),
]

REQUIRED_KEYS = {"decision", "reason", "similarity", "message", "scores"}

def matches(expected, expected_reason, res):
    if expected == "accept":
        return res["decision"] == "accept"
    if expected == "not_accept":
        return res["decision"] != "accept"
    ok = res["decision"] == expected
    return ok and (expected_reason is None or res["reason"] == expected_reason)

false_accepts, false_rejects, mismatches = [], [], []
for cat, kw, expected, exp_reason in TESTS:
    status, res = validate(cat, kw)
    if status != 200:
        print(f"HTTP {status} | {cat} | {kw}")
        mismatches.append((cat, kw, f"HTTP {status}"))
        continue
    missing = REQUIRED_KEYS - res.keys()
    if missing:
        print(f"MISSING KEYS {missing} | {kw}")
    ok = matches(expected, exp_reason, res)
    print(f"{'OK  ' if ok else 'FAIL'} | exp={expected:<10} got={res['decision']:<6} "
          f"{res['reason']:<15} {res['similarity']:>5} | {cat} | {kw}")
    if not ok:
        mismatches.append((cat, kw, f"{res['decision']}/{res['reason']}"))
        if expected == "accept":
            false_rejects.append((cat, kw))
        elif res["decision"] == "accept":
            false_accepts.append((cat, kw))

print("\nEdge cases:")
for name, body, exp_status in EDGE_CASES:
    status, _ = post(body)
    print(f"{'OK  ' if status == exp_status else 'FAIL'} | {name} | expected {exp_status}, got {status}")

print(f"\nTotal: {len(TESTS)} | mismatches: {len(mismatches)} | "
      f"false accepts: {len(false_accepts)} | false rejects: {len(false_rejects)}")
for m in mismatches:
    print("  review manually:", m)