"""
Bulk test for the keyword validation service (POST /validate).

Run the service first (port 8001), then:   python test_bulk.py
Results are printed and saved to bulk_results.csv.
Send me: the SUMMARY block, the FAILURES block, and the OBSERVE block.
"""
import csv
import json
import sys
import urllib.error
import urllib.request
from collections import Counter, OrderedDict
from itertools import cycle

URL = "http://127.0.0.1:8001/validate"
OUT_CSV = "bulk_results.csv"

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
NAMES = list(CATEGORIES)
IDS = {name: i for i, name in enumerate(CATEGORIES, start=1)}

# expected: "accept" | "not_accept" | "observe" | "review:<reason>" | "reject:<reason>"
CASES = []  # (group, expected, category, keyword)


def add(group, expected, category, keywords):
    for kw in keywords:
        CASES.append((group, expected, category, kw))


def spread(group, expected, keywords):
    for kw, cat in zip(keywords, cycle(NAMES)):
        CASES.append((group, expected, cat, kw))


# ---------------------------------------------------------------- valid
add("valid", "accept", "Consumer Technology", [
    "Virtual Reality Headset", "Laptop", "Wireless Charger", "Smartwatch", "Wireless Earbuds",
    "Foldable Phone", "Power Bank", "iPhone 16", "Samsung Galaxy S25", "Apple iPhone",
    "MacBook Air", "iPad Pro", "AirPods Pro", "Noise Cancelling Headphones", "Mechanical Keyboard",
    "Gaming Laptop", "4K Monitor", "Smart TV", "Robot Vacuum", "Drone", "Action Camera",
    "Bluetooth Speaker", "Tablet", "Smart Glasses", "Portable Projector", "USB-C Hub",
    "Fitness Tracker", "Google Pixel", "Kindle", "E-reader", "Smart Doorbell", "3D Printer",
    "Mini PC", "Wireless Mouse", "Webcam", "Smart Ring",
])
add("valid", "accept", "Shopping & Consumer Trends", [
    "Cyber Monday", "Buy Now Pay Later", "Black Friday", "Online Shopping", "Flash Sale",
    "Discount Codes", "Amazon Prime Day", "Singles Day", "Blind Box", "Labubu", "Thrift Shopping",
    "Secondhand Clothing", "Unboxing Videos", "Limited Edition Drops", "Gift Ideas",
    "Subscription Boxes", "Loyalty Programs", "Cashback Offers", "Dropshipping", "Social Commerce",
    "Live Shopping", "Price Comparison", "Eco-friendly Packaging", "Collector Toys",
])
add("valid", "accept", "Fashion & Beauty", [
    "Hair Care", "Streetwear", "Skincare Routine", "Korean Skincare", "Retinol Serum", "Sunscreen",
    "Lip Gloss", "Wide Leg Jeans", "Cargo Pants", "Oversized Blazer", "Sneakers", "Perfume",
    "Nail Art", "Gel Nails", "Hair Extensions", "Vintage Fashion", "Sustainable Fashion",
    "Makeup Trends", "Foundation Shades", "Mascara", "Crossbody Bags", "Gold Jewelry",
    "Leather Jacket", "Abaya Fashion", "Modest Fashion", "Oud Perfume", "Hair Growth Serum",
    "Face Mask",
])
add("valid", "accept", "Health & Wellness", [
    "Yoga", "Intermittent Fasting", "Pilates", "Strength Training", "Weight Loss",
    "Mental Health Awareness", "Home Workout", "Meditation", "Mindfulness", "Creatine",
    "Protein Powder", "Sleep Tracking", "HIIT Workout", "Running Shoes", "Massage Gun",
    "Foam Rolling", "Cold Plunge", "Gut Health", "Magnesium Supplements", "Multivitamins",
    "Walking Pad", "Stress Relief", "Marathon Training", "CrossFit", "Calisthenics",
    "Physical Therapy", "Electrolytes",
])
add("valid", "accept", "Food & Lifestyle", [
    "Vegan Recipes", "Air Fryer Recipes", "Matcha", "Cold Brew", "Meal Prep", "Healthy Food",
    "Plant-based Food", "Specialty Coffee", "Sourdough Bread", "Protein Bars", "Boba Tea",
    "Kombucha", "Acai Bowl", "Keto Diet", "Gluten-free Recipes", "Espresso Machine",
    "Food Delivery", "Dalgona Coffee", "Overnight Oats", "Cottage Cheese Recipes", "Sushi",
    "Ramen", "Bubble Tea", "Smoothie Bowls",
])
add("valid", "accept", "Gaming", [
    "PlayStation", "Twitch Streaming", "Xbox Series X", "Nintendo Switch", "Steam Deck", "Esports",
    "Gaming Chair", "Mobile Gaming", "New Game Releases", "Gaming Setup", "Fortnite", "Minecraft",
    "Valorant", "Roblox", "Elden Ring", "GTA 6", "Indie Games", "Retro Gaming", "Board Games",
    "Anime", "Cosplay", "Gaming Headset", "Graphics Card", "Call of Duty", "League of Legends",
    "Genshin Impact", "Esports Merchandise", "VR Gaming",
])
add("valid", "accept", "Travel & Tourism", [
    "Hotel Booking", "Solo Travel", "Travel Destinations", "Staycation", "Budget Travel",
    "Travel Gadgets", "Road Trip", "Backpacking", "Cruise Vacation", "Flight Deals",
    "Digital Nomad", "Camping Gear", "Luxury Resorts", "Beach Vacation", "City Break",
    "Travel Insurance", "Airbnb", "Japan Travel", "Santorini", "Maldives", "Travel Photography",
    "Glamping", "Visa Free Countries", "Eco Tourism",
])

# ------------------------------------------------- unrelated (out of scope)
add("unrelated", "not_accept", "Consumer Technology", [
    "Pizza", "Presidential Election", "Bank Loan", "Quantum Physics", "Prayer Times", "Court Case",
])
add("unrelated", "not_accept", "Shopping & Consumer Trends", [
    "Volcano Eruption", "Mortgage Rates", "Chemistry Lab", "Hurricane Warning", "Political Party",
])
add("unrelated", "not_accept", "Fashion & Beauty", [
    "Tractor Engines", "Real Estate Investment", "Tax Return", "Military Weapons", "Wheat Farming",
])
add("unrelated", "not_accept", "Health & Wellness", [
    "Stock Market", "Oil Prices", "Construction Cranes", "University Exams",
])
add("unrelated", "not_accept", "Food & Lifestyle", [
    "Earthquake", "Homework Help", "Nuclear Weapons", "Interest Rates",
])
add("unrelated", "not_accept", "Gaming", [
    "Wedding Dresses", "Heavy Machinery", "Divorce Lawyer", "Bank Account",
])
add("unrelated", "not_accept", "Travel & Tourism", [
    "Cryptocurrency", "Software Engineering", "Parliament Elections", "Blood Test Results",
])

# ------------------------------------------ clear keyword, wrong category
add("wrong_category", "not_accept", "Health & Wellness", ["Gaming Setup", "Xbox Series X", "Foldable Phone"])
add("wrong_category", "not_accept", "Food & Lifestyle", ["Smartphone", "Foldable Phone", "Nintendo Switch"])
add("wrong_category", "not_accept", "Gaming", ["Smartwatch", "Protein Powder", "Retinol Serum", "Hotel Booking"])
add("wrong_category", "not_accept", "Consumer Technology", ["Esports Merchandise", "Meal Prep", "Lip Gloss", "Yoga"])
add("wrong_category", "not_accept", "Fashion & Beauty", ["Hotel Booking", "Xbox Series X", "Laptop"])
add("wrong_category", "not_accept", "Travel & Tourism", ["Lip Gloss", "Protein Powder", "Gaming Chair"])
add("wrong_category", "not_accept", "Shopping & Consumer Trends", ["Pilates", "Strength Training"])

# ---------------------------------------------------- too generic (new rule)
spread("generic", "review:too_generic", [
    "Product", "Products", "Technology", "Tech", "Gadgets", "Devices", "Item", "Things", "Stuff",
    "Trends", "Topic", "Ideas", "General", "New", "Best", "Latest", "Popular", "Trending",
    "Top Products", "Best Products", "New Gadgets", "Latest Technology", "Popular Trends",
    "Good Ideas", "Device", "Gadget", "Best Items",
])
# category names used as keywords (policy decision: treated as generic)
for cat, kw in [
    ("Gaming", "Gaming"), ("Travel & Tourism", "Travel"), ("Travel & Tourism", "Tourism"),
    ("Fashion & Beauty", "Fashion"), ("Fashion & Beauty", "Beauty"), ("Health & Wellness", "Health"),
    ("Health & Wellness", "Wellness"), ("Food & Lifestyle", "Food"), ("Food & Lifestyle", "Lifestyle"),
    ("Shopping & Consumer Trends", "Shopping"), ("Consumer Technology", "Consumer"),
]:
    CASES.append(("category_name_as_keyword", "review:too_generic", cat, kw))

# ------------------------------------------------- ambiguous (listed words)
spread("ambiguous", "review:ambiguous", [
    "Apple", "Amazon", "Jaguar", "Mercury", "Java", "Orange", "Blackberry",
])

# ------------------------------------------------------------- spelling
add("spelling", "review:spelling", "Consumer Technology", [
    "Smartwach", "Wireles Earbuds", "Labtop", "Bluetoth Speaker", "Mechanicl Keyboard",
])
add("spelling", "review:spelling", "Gaming", ["Playstaton", "Nintedo Switch", "Gamin Chair"])
add("spelling", "review:spelling", "Fashion & Beauty", ["Skincre", "Sunscren", "Perfum", "Sneekers"])
add("spelling", "review:spelling", "Health & Wellness", [
    "Intermitent Fasting", "Meditaton", "Mindfulnes", "Protien Powder",
])
add("spelling", "review:spelling", "Food & Lifestyle", ["Vegn Recipes", "Esprsso Machine", "Smoothy Bowls"])
add("spelling", "review:spelling", "Travel & Tourism", ["Travl Destinations", "Hotle Booking", "Solo Travle"])

# ------------------------------------------------------------- invalid
add("invalid", "reject:invalid", "Consumer Technology", [
    "سماعات", "12345", "!!!", "؟؟؟", "2025", "---", "عطر", "لابتوب",
])

# --------------------------------------------------- formatting variants
add("formatting", "accept", "Consumer Technology", ["LAPTOP", "laptop", "  Laptop  "])
add("formatting", "accept", "Gaming", ["PLAYSTATION", "playstation"])
add("formatting", "accept", "Health & Wellness", ["PILATES", "pilates"])

# ---------------------------------------------- observe only (no pass/fail)
add("observe_brands", "observe", "Consumer Technology", ["Samsung", "Sony", "Tesla", "Xiaomi", "Huawei"])
add("observe_brands", "observe", "Fashion & Beauty", ["Nike", "Adidas", "Zara", "Shein", "Lululemon", "Sephora"])
add("observe_brands", "observe", "Food & Lifestyle", ["Starbucks", "IKEA", "McDonalds", "Stanley Cup"])
add("observe_brands", "observe", "Shopping & Consumer Trends", ["Temu", "Noon", "Shein", "Amazon Prime"])
add("observe_ambiguous", "observe", "Consumer Technology", ["Python", "Mustang", "Pandora", "Oracle", "Mars", "Shell"])
add("observe_ambiguous", "observe", "Fashion & Beauty", ["Puma", "Fossil", "Pandora", "Coach", "Guess"])
add("observe_ambiguous", "observe", "Gaming", ["Cricket", "Switch", "Steam", "Sims"])
add("observe_mixed", "observe", "Consumer Technology", [
    "Smart Watch", "Smart   Watch", "Wireless-Earbuds", "عطر Perfume", "Apple iPhone 16 Pro Max",
    "best wireless earbuds for running under 100 dollars", "iphone", "android phone",
])
add("observe_borderline", "observe", "Consumer Technology", [
    "Electric Scooter", "Electric Car", "Smart Home", "AI Chatbot", "ChatGPT", "Artificial Intelligence",
])
add("observe_borderline", "observe", "Health & Wellness", [
    "Weighted Blanket", "Red Light Therapy", "Hair Loss Treatment", "Dental Care", "Detox Tea", "Vitamin D",
])
add("observe_borderline", "observe", "Travel & Tourism", [
    "Umrah Packages", "Hajj Travel", "Medical Tourism", "Study Abroad", "Airport Lounge", "Car Rental",
])
add("observe_borderline", "observe", "Food & Lifestyle", [
    "Date Syrup", "Camel Milk", "Saudi Coffee", "Arabic Coffee", "Home Decor", "Candles",
])
add("observe_borderline", "observe", "Shopping & Consumer Trends", [
    "Gold Prices", "Used Cars", "Furniture", "Electronics Deals", "Gift Cards", "Perfume Offers",
])
add("observe_borderline", "observe", "Gaming", [
    "Chess", "Football Manager", "FIFA", "Netflix", "Movie Night", "K-pop",
])


# ------------------------------------------------------------------ runner
def categories_payload():
    return [
        {"category_id": IDS[n], "name": n, "description": d, "examples": ex}
        for n, (d, ex) in CATEGORIES.items()
    ]


def call(category, keyword, payload):
    body = json.dumps({
        "keyword": keyword,
        "selected_category_id": IDS[category],
        "categories": payload,
    }).encode()
    req = urllib.request.Request(URL, body, {"Content-Type": "application/json"})
    try:
        with urllib.request.urlopen(req, timeout=120) as r:
            return r.status, json.load(r)
    except urllib.error.HTTPError as e:
        return e.code, None


def passed(expected, res):
    if expected == "observe":
        return None
    if expected == "accept":
        return res["decision"] == "accept"
    if expected == "not_accept":
        return res["decision"] != "accept"
    decision, reason = expected.split(":")
    return res["decision"] == decision and res["reason"] == reason


def main():
    payload = categories_payload()
    print(f"Running {len(CASES)} cases against {URL}\n")
    rows = []
    for group, expected, cat, kw in CASES:
        try:
            status, res = call(cat, kw, payload)
        except urllib.error.URLError as e:
            print(f"Cannot reach the service at {URL}: {e}")
            sys.exit(1)
        if status != 200 or res is None:
            rows.append(dict(group=group, expected=expected, category=cat, keyword=kw, ok=False,
                             decision=f"HTTP {status}", reason="", similarity="", best_category="",
                             best_similarity="", message=""))
            print(f"FAIL | HTTP {status} | {cat} | {kw}")
            continue
        ok = passed(expected, res)
        rows.append(dict(group=group, expected=expected, category=cat, keyword=kw, ok=ok,
                         decision=res["decision"], reason=res["reason"], similarity=res["similarity"],
                         best_category=res["best_category"], best_similarity=res["best_similarity"],
                         message=res["message"]))
        tag = "OBS " if ok is None else ("OK  " if ok else "FAIL")
        print(f"{tag} | {res['decision']:<6} {res['reason']:<15} {res['similarity']:>5} | "
              f"{group} | {cat} | {kw}")

    with open(OUT_CSV, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        w.writeheader()
        w.writerows(rows)

    # ------------------------------------------------------------ summary
    stats = OrderedDict()
    for r in rows:
        s = stats.setdefault(r["group"], Counter())
        s["total"] += 1
        if r["ok"] is True:
            s["ok"] += 1
        elif r["ok"] is False:
            s["fail"] += 1

    print("\n================ SUMMARY ================")
    for g, s in stats.items():
        if g.startswith("observe"):
            print(f"{g:<26} total={s['total']}  (observe only)")
        else:
            print(f"{g:<26} total={s['total']:<4} ok={s['ok']:<4} fail={s['fail']}")
    false_rejects = [r for r in rows if r["expected"] == "accept" and r["ok"] is False]
    false_accepts = [r for r in rows if r["expected"] == "not_accept" and r["ok"] is False]
    print(f"\nFALSE REJECTS (should accept, did not): {len(false_rejects)}")
    print(f"FALSE ACCEPTS (should not accept, did): {len(false_accepts)}")

    print("\n================ FAILURES ================")
    for r in rows:
        if r["ok"] is False:
            print(f"[{r['group']}] exp={r['expected']} got={r['decision']}/{r['reason']} "
                  f"sim={r['similarity']} best={r['best_category']}({r['best_similarity']}) "
                  f"| {r['category']} | {r['keyword']}")

    print("\n================ OBSERVE ================")
    for r in rows:
        if r["ok"] is None:
            print(f"{r['decision']}/{r['reason']} sim={r['similarity']} best={r['best_category']} "
                  f"| {r['category']} | {r['keyword']}")

    print("\n================ FOLLOW SUGGESTION ================")
    for r in rows:
        if r["reason"] == "other_category" and r["group"] in (
                "unrelated", "observe_borderline", "observe_brands", "observe_ambiguous"):
            status, res = call(r["best_category"], r["keyword"], payload)
            if status == 200:
                print(f"{res['decision']}/{res['reason']} sim={res['similarity']} | "
                      f"{r['category']} -> {r['best_category']} | {r['keyword']}")

    print(f"\nSaved: {OUT_CSV}")


if __name__ == "__main__":
    main()