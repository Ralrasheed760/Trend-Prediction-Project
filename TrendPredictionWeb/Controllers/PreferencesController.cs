using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;

[Authorize]
public class PreferencesController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly KeywordValidationClient _validator;

    public PreferencesController(TrendPredictionDbContext db, KeywordValidationClient validator)
    {
        _db = db;
        _validator = validator;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // 2.1 عرض الفئات + التفضيلات المحفوظة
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

        async Task<IActionResult> Fail(params string[] messages)
        {
            foreach (var m in messages) ModelState.AddModelError("", m);
            return View(await BuildModelAsync(userId, postedCats, postedText));
        }

        // 2.3 Validate Input Rules
        if (postedCats.Count == 0)
            return await Fail("Please select at least one category.");

        var cats = await _db.Categories
            .Where(c => postedCats.Contains(c.CategoryId))
            .ToDictionaryAsync(c => c.CategoryId);
        if (cats.Count != postedCats.Count)
            return await Fail("One of the selected categories is invalid.");

        var termsByCat = new Dictionary<int, List<string>>();
        foreach (var catId in postedCats)
        {
            var terms = postedText[catId]
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var bad = terms.FirstOrDefault(t => t.Length < 2 || t.Length > 150 ||
                                                !Regex.IsMatch(t, @"^[A-Za-z0-9\s\-&'ğüşöçıİĞÜŞÖÇ]+$"));
            if (bad != null)
                return await Fail($"Invalid keyword: \"{bad}\". Please use English letters, numbers, spaces, - or & only (2 to 150 characters).");

            termsByCat[catId] = terms;
        }

        var allKeywords = await _db.Keywords
            .Where(k => postedCats.Contains(k.CategoryId))
            .ToListAsync();

        // جلب معلومات جميع الفئات لكي يقارن الذكاء الاصطناعي الكلمة مع كل الفئات السبع
        var allCats = await _db.Categories.AsNoTracking().OrderBy(c => c.CategoryId).ToListAsync();
        var predefined = await _db.Keywords.AsNoTracking()
            .Where(k => k.KeywordType == "Predefined" && k.Status == "Active").ToListAsync();

        var payload = allCats.Select(c => new KeywordCategoryInfo
        {
            Id = c.CategoryId,
            Name = c.Name,
            Description = c.Description,
            Examples = predefined.Where(k => k.CategoryId == c.CategoryId).Select(k => k.Keyword1).ToList()
        }).ToList();

        var desiredByCat = new Dictionary<int, List<Keyword>>();
        var toCreate = new List<Keyword>();
        var rejected = new List<string>();
        var accepted = new List<string>();

        foreach (var (catId, terms) in termsByCat)
        {
            var catKeywords = allKeywords.Where(k => k.CategoryId == catId).ToList();
            var desired = new List<Keyword>();

            foreach (var term in terms)
            {
                var existingKw = catKeywords.FirstOrDefault(k =>
                    k.Keyword1.Equals(term, StringComparison.OrdinalIgnoreCase));
                if (existingKw != null)
                {
                    if (existingKw.Status == "Active") desired.Add(existingKw);
                    else rejected.Add($"\"{term}\" is currently unavailable.");
                    continue;
                }

                // إرسال الكلمة للخدمة لفحصها بالـ AI عبر جميع الفئات
                var check = await _validator.CheckAsync(term, catId, payload);
                if (check == null)
                    return await Fail("The keyword validation service is not available right now. Please try again later.");

                // إذا لم يتم قبول الكلمة (حالة review أو reject)، يتم رفض حفظها وإظهار رسالة التوجيه للمستخدمة
                if (!check.IsAccepted)
                {
                    rejected.Add(check.Message);
                    continue;
                }

                accepted.Add($"\"{term}\" ({check.Similarity:0}%)");
                var nk = new Keyword
                {
                    CategoryId = catId,
                    Keyword1 = term,
                    KeywordType = "UserDefined",
                    CreatedByUserId = userId,
                    Status = "Active",
                    CreatedAt = DateTime.Now
                };
                toCreate.Add(nk);
                desired.Add(nk);
            }
            desiredByCat[catId] = desired;
        }

        // لو وجد أي رفض أو مراجعة مطلوبة لأي كلمة، يتوقف الحفظ وتعرض الأسباب
        if (rejected.Count > 0)
            return await Fail(rejected.ToArray());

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

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return await Fail("Could not save your preferences. Please try again.");
        }

        var note = "Preferences saved.";
        if (accepted.Count > 0)
            note += " New keywords verified: " + string.Join(", ", accepted) + ".";
        TempData["Success"] = note;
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