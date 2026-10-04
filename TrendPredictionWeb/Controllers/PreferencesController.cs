using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize]
public class PreferencesController : Controller
{
    private readonly TrendPredictionDbContext _db;
    public PreferencesController(TrendPredictionDbContext db) => _db = db;

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // 2.1 عرض الفئات + التفضيلات المحفوظة (للتعديل)
    [HttpGet]
    public async Task<IActionResult> Index()
        => View(await BuildModelAsync(CurrentUserId, null, null));

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Index(PreferencesViewModel model)
    {
        ModelState.Clear();
        var userId = CurrentUserId;

        var postedCats = model.Categories.Where(c => c.Selected).Select(c => c.CategoryId).ToHashSet();
        var postedText = model.Categories.ToDictionary(c => c.CategoryId, c => c.KeywordsText ?? "");

        async Task<IActionResult> Fail(string message)
        {
            ModelState.AddModelError("", message);
            return View(await BuildModelAsync(userId, postedCats, postedText));
        }

        // 2.3 Validate Input Rules
        if (postedCats.Count == 0)
            return await Fail("Please select at least one category.");

        var validCount = await _db.Categories.CountAsync(c => postedCats.Contains(c.CategoryId));
        if (validCount != postedCats.Count)
            return await Fail("One of the selected categories is invalid.");

        var termsByCat = new Dictionary<int, List<string>>();
        foreach (var catId in postedCats)
        {
            var terms = postedText[catId]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var bad = terms.FirstOrDefault(t => t.Length < 2 || t.Length > 150 ||
                                                !Regex.IsMatch(t, @"^[\p{L}\p{N}\s\-&']+$"));
            if (bad != null)
                return await Fail($"Invalid keyword: \"{bad}\". Use letters, numbers, spaces, - or & (2 to 150 characters).");

            termsByCat[catId] = terms;
        }

        var allKeywords = await _db.Keywords
            .Where(k => postedCats.Contains(k.CategoryId) && k.Status == "Active")
            .ToListAsync();

        // 2.4 Analyze Keyword Matching + 2.5 Determine Match Level (لكل فئة)
        var desiredByCat = new Dictionary<int, List<Keyword>>();
        var toCreate = new List<Keyword>();
        var rejected = new List<string>();
        var warnings = new List<string>();

        foreach (var (catId, terms) in termsByCat)
        {
            var desired = new List<Keyword>();
            var catKeywords = allKeywords.Where(k => k.CategoryId == catId).ToList();

            foreach (var term in terms)
            {
                var full = catKeywords.FirstOrDefault(k =>
                    k.Keyword1.Equals(term, StringComparison.OrdinalIgnoreCase));
                if (full != null) { desired.Add(full); continue; }          // Full match

                var partial = catKeywords.FirstOrDefault(k =>
                    k.KeywordType == "Predefined" &&
                    (k.Keyword1.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                     term.Contains(k.Keyword1, StringComparison.OrdinalIgnoreCase)));
                if (partial != null)                                        // Partial match
                {
                    var nk = new Keyword
                    {
                        CategoryId = catId,
                        Keyword1 = term,
                        KeywordType = "Custom",
                        CreatedByUserId = userId,
                        Status = "Active",
                        CreatedAt = DateTime.Now
                    };
                    toCreate.Add(nk);
                    desired.Add(nk);
                    warnings.Add($"\"{term}\" is only partially related to \"{partial.Keyword1}\".");
                    continue;
                }

                rejected.Add(term);                                         // No match
            }
            desiredByCat[catId] = desired;
        }

        if (rejected.Count > 0)
            return await Fail("The keyword(s) \"" + string.Join("\", \"", rejected) +
                              "\" may not match their category. Please pick from the suggestions or try different keywords.");

        // 2.6 Store Preferences
        var existing = await _db.Preferences.Include(p => p.Keywords)
            .Where(p => p.UserId == userId).ToListAsync();

        _db.Preferences.RemoveRange(existing.Where(p => !postedCats.Contains(p.CategoryId)));
        _db.Keywords.AddRange(toCreate);

        foreach (var catId in postedCats)
        {
            var pref = existing.FirstOrDefault(p => p.CategoryId == catId);
            if (pref == null)
            {
                pref = new Preference { UserId = userId, CategoryId = catId, CreatedAt = DateTime.Now };
                _db.Preferences.Add(pref);
            }

            var desired = desiredByCat[catId];
            foreach (var old in pref.Keywords.Where(k => !desired.Contains(k)).ToList())
                pref.Keywords.Remove(old);
            foreach (var k in desired)
                if (!pref.Keywords.Contains(k)) pref.Keywords.Add(k);
        }

        await _db.SaveChangesAsync();

        TempData["Success"] = "Preferences saved.";
        if (warnings.Count > 0) TempData["Warning"] = string.Join(" ", warnings);
        return RedirectToAction("Index", "Home");
    }

    private async Task<PreferencesViewModel> BuildModelAsync(
        int userId, HashSet<int>? catSel, Dictionary<int, string>? kwText)
    {
        var categories = await _db.Categories.AsNoTracking()
            .Include(c => c.Keywords.Where(k => k.Status == "Active" &&
                                                (k.CreatedByUserId == null || k.CreatedByUserId == userId)))
            .OrderBy(c => c.Name).ToListAsync();

        var prefs = await _db.Preferences.AsNoTracking().Include(p => p.Keywords)
            .Where(p => p.UserId == userId).ToListAsync();

        return new PreferencesViewModel
        {
            Categories = categories.Select(c =>
            {
                var pref = prefs.FirstOrDefault(p => p.CategoryId == c.CategoryId);
                var saved = pref == null ? "" : string.Join(",", pref.Keywords.Select(k => k.Keyword1));

                return new CategoryOption
                {
                    CategoryId = c.CategoryId,
                    Name = c.Name,
                    Description = c.Description,
                    Selected = catSel != null ? catSel.Contains(c.CategoryId) : pref != null,
                    KeywordsText = kwText != null && kwText.TryGetValue(c.CategoryId, out var t) ? t : saved,
                    Suggestions = c.Keywords.Select(k => k.Keyword1).OrderBy(k => k).ToList()
                };
            }).ToList()
        };
    }
}