import json
import urllib.request

URL = "http://127.0.0.1:8001/validate"

# الفئات والكلمات الجاهزة من قاعدة رزان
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

# (الفئة، الكلمة، هل المفروض تنقبل؟)
TESTS = [
    ("Consumer Technology", "Virtual Reality Headset", True),
    ("Consumer Technology", "Laptop", True),
    ("Consumer Technology", "Wireless Charger", True),
    ("Shopping & Consumer Trends", "Cyber Monday", True),
    ("Shopping & Consumer Trends", "Buy Now Pay Later", True),
    ("Fashion & Beauty", "Hair Care", True),
    ("Fashion & Beauty", "Streetwear", True),
    ("Health & Wellness", "Yoga", True),
    ("Health & Wellness", "Intermittent Fasting", True),
    ("Food & Lifestyle", "Vegan Recipes", True),
    ("Food & Lifestyle", "Air Fryer Recipes", True),
    ("Gaming", "PlayStation", True),
    ("Gaming", "Twitch Streaming", True),
    ("Travel & Tourism", "Hotel Booking", True),
    ("Travel & Tourism", "Solo Travel", True),
    ("Consumer Technology", "Pizza", False),
    ("Shopping & Consumer Trends", "Volcano Eruption", False),
    ("Fashion & Beauty", "Tractor Engines", False),
    ("Health & Wellness", "Stock Market", False),
    ("Health & Wellness", "Gaming Setup", False),
    ("Food & Lifestyle", "Smartphone", False),
    ("Gaming", "Wedding Dresses", False),
    ("Travel & Tourism", "Cryptocurrency", False),
]

def score(category, keyword):
    desc, examples = CATEGORIES[category]
    body = json.dumps({
        "keyword": keyword,
        "category_name": category,
        "category_description": desc,
        "examples": examples,
    }).encode()
    req = urllib.request.Request(URL, body, {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=120) as r:
        return json.load(r)["score"]

rows = []
for cat, kw, expected in TESTS:
    s = score(cat, kw)
    rows.append((cat, kw, expected, s))
    print(f"{'VALID  ' if expected else 'INVALID'} | {s:.3f} | {cat} | {kw}")

valid = [s for _, _, e, s in rows if e]
invalid = [s for _, _, e, s in rows if not e]

print("\nLowest valid score :", min(valid))
print("Highest invalid    :", max(invalid))

print("\nThreshold  correct/total  (false rejects, false accepts)")
best = None
for i in range(10, 71, 5):
    t = i / 100
    fr = sum(1 for s in valid if s < t)
    fa = sum(1 for s in invalid if s >= t)
    ok = len(rows) - fr - fa
    print(f"{t:.2f}       {ok}/{len(rows)}         ({fr}, {fa})")
    if best is None or ok > best[1]:
        best = (t, ok)

print("\nBest threshold in this test:", best[0])