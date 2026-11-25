"""
Run the validation service on REAL keywords from a CSV file.

Input  : real_keywords.csv  with columns:  category,keyword,expected
         expected = accept | not_accept | (empty = observe only)
Output : real_results.csv + summary on screen

Put this file next to test_bulk.py (it reuses its category payload),
start the service on port 8001, then:   python test_real.py
"""
import csv
import sys
import urllib.error

from test_bulk import IDS, categories_payload, call

IN_CSV = "real_keywords.csv"
OUT_CSV = "real_results.csv"


def main():
    payload = categories_payload()
    rows = []
    with open(IN_CSV, encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f):
            cat = (r.get("category") or "").strip()
            kw = (r.get("keyword") or "").strip()
            exp = (r.get("expected") or "").strip().lower()
            if not kw:
                continue
            if cat not in IDS:
                print(f"Unknown category '{cat}' for '{kw}' - skipped")
                continue
            try:
                status, res = call(cat, kw, payload)
            except urllib.error.URLError as e:
                print(f"Cannot reach the service: {e}")
                sys.exit(1)
            if status != 200 or res is None:
                rows.append(dict(category=cat, keyword=kw, expected=exp, ok=False,
                                 decision=f"HTTP {status}", reason="", similarity="",
                                 best_category="", best_similarity="", message=""))
                print(f"FAIL | HTTP {status} | {cat} | {kw}")
                continue
            if exp == "accept":
                ok = res["decision"] == "accept"
            elif exp == "not_accept":
                ok = res["decision"] != "accept"
            else:
                ok = None
            rows.append(dict(category=cat, keyword=kw, expected=exp, ok=ok,
                             decision=res["decision"], reason=res["reason"],
                             similarity=res["similarity"], best_category=res["best_category"],
                             best_similarity=res["best_similarity"], message=res["message"]))
            tag = "OBS " if ok is None else ("OK  " if ok else "FAIL")
            print(f"{tag} | {res['decision']:<6} {res['reason']:<15} {res['similarity']:>5} | {cat} | {kw}")

    if not rows:
        print("No rows found in", IN_CSV)
        return

    with open(OUT_CSV, "w", newline="", encoding="utf-8-sig") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        w.writeheader()
        w.writerows(rows)

    labeled = [r for r in rows if r["ok"] is not None]
    false_rejects = [r for r in labeled if r["expected"] == "accept" and not r["ok"]]
    false_accepts = [r for r in labeled if r["expected"] == "not_accept" and not r["ok"]]
    print("\n================ SUMMARY ================")
    print(f"labeled: {len(labeled)} | ok: {sum(1 for r in labeled if r['ok'])} | "
          f"false rejects: {len(false_rejects)} | false accepts: {len(false_accepts)} | "
          f"observe only: {len(rows) - len(labeled)}")

    print("\n================ FAILURES ================")
    for r in labeled:
        if not r["ok"]:
            print(f"exp={r['expected']} got={r['decision']}/{r['reason']} sim={r['similarity']} "
                  f"best={r['best_category']}({r['best_similarity']}) | {r['category']} | {r['keyword']}")

    print("\n================ OBSERVE ================")
    for r in rows:
        if r["ok"] is None:
            print(f"{r['decision']}/{r['reason']} sim={r['similarity']} best={r['best_category']} "
                  f"| {r['category']} | {r['keyword']}")

    print("\n================ FOLLOW SUGGESTION ================")
    for r in rows:
        if r["reason"] == "other_category":
            status, res = call(r["best_category"], r["keyword"], payload)
            if status == 200:
                print(f"{res['decision']}/{res['reason']} sim={res['similarity']} | "
                      f"{r['category']} -> {r['best_category']} | {r['keyword']}")
    print(f"\nSaved: {OUT_CSV}")


if __name__ == "__main__":
    main()
