using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public enum RegisterStatus
{
    Added,          // انقبلت وانحفظت (وتحللت أو بتتحلل)
    AlreadyTracked, // موجودة ونشطة من قبل
    Rejected,       // التحقق رفضها (مع رسالة شدو)
    Invalid,        // حروف أو طول غير مسموح
    Unavailable     // خدمة التحقق واقفة أو فشل الحفظ
}

// CategoryId: الفئة اللي انحفظت تحتها الكلمة (يفيد في Auto-detect)
// Analyzed: true لو رزان خلصت التحليل فعلاً (النتيجة جاهزة الحين)
public record RegisterResult(RegisterStatus Status, string Message, int? CategoryId = null, bool Analyzed = false);

// يضيف كلمة جديدة: فحص، تحقق عند شدو، ثم رزان تحفظها وتحللها عبر POST /keywords
// بدون ما نعدل ملف شدو.
// categoryId = null  ->  اكتشاف الفئة تلقائياً من رد شدو (scores)
public class KeywordRegistrar
{
    // نفس القاعدة اللي عند شدو
    private static readonly Regex Allowed = new(@"^[A-Za-z0-9\s\-&'ğüşöçıİĞÜŞÖÇ]+$");

    private readonly TrendPredictionDbContext _db;
    private readonly KeywordValidationClient _validator;
    private readonly FastApiClient _api;
    private readonly KeywordRefresher _refresher;

    public KeywordRegistrar(
        TrendPredictionDbContext db,
        KeywordValidationClient validator,
        FastApiClient api,
        KeywordRefresher refresher)
    {
        _db = db;
        _validator = validator;
        _api = api;
        _refresher = refresher;
    }

    public async Task<RegisterResult> RegisterAsync(
        string? rawKeyword, int? categoryId, int userId, CancellationToken ct)
    {
        var term = (rawKeyword ?? "").Trim();

        // 1) فحص الحروف والطول (يشمل رفض العربي برسالة واضحة)
        if (term.Length < 2 || term.Length > 150 || !Allowed.IsMatch(term))
        {
            return new RegisterResult(RegisterStatus.Invalid,
                $"Invalid keyword: \"{term}\". Please use English letters, numbers, spaces, - or & only (2 to 150 characters).");
        }

        // 2) نجيب الفئات (نحتاجها للتحقق ولاسم الفئة)
        var allCats = await _db.Categories.AsNoTracking().OrderBy(c => c.CategoryId).ToListAsync(ct);
        if (allCats.Count == 0)
            return new RegisterResult(RegisterStatus.Unavailable, "No categories are available right now.");

        // لو المستخدمة اختارت فئة لازم تكون موجودة
        if (categoryId != null && !allCats.Any(c => c.CategoryId == categoryId))
            return new RegisterResult(RegisterStatus.Invalid, "Please choose a valid category.");

        // 3) هل الكلمة موجودة؟ (بفئة محددة: نفس الفئة، بالتلقائي: أي فئة)
        var lower = term.ToLower();
        var existing = await _db.Keywords
            .AsNoTracking()
            .Where(k => k.Keyword1.ToLower() == lower &&
                        (categoryId == null || k.CategoryId == categoryId))
            .OrderByDescending(k => k.Status == "Active")
            .FirstOrDefaultAsync(ct);

        if (existing != null)
        {
            if (existing.Status == "Active")
            {
                var where = allCats.FirstOrDefault(c => c.CategoryId == existing.CategoryId)?.Name;
                var msg = string.IsNullOrWhiteSpace(where)
                    ? "This keyword is already tracked."
                    : $"This keyword is already tracked under \"{where}\".";
                return new RegisterResult(RegisterStatus.AlreadyTracked, msg, existing.CategoryId);
            }
            return new RegisterResult(RegisterStatus.Rejected, $"\"{term}\" is currently unavailable.");
        }

        // 4) نجهز بيانات الفئات للتحقق (مثل شدو بالضبط)
        var predefined = await _db.Keywords.AsNoTracking()
            .Where(k => k.KeywordType == "Predefined" && k.Status == "Active")
            .ToListAsync(ct);

        var payload = allCats.Select(c => new KeywordCategoryInfo
        {
            Id = c.CategoryId,
            Name = c.Name,
            Description = c.Description,
            Examples = predefined.Where(k => k.CategoryId == c.CategoryId).Select(k => k.Keyword1).ToList()
        }).ToList();

        const string unavailableMsg =
            "The keyword validation service is not available right now. Please try again later.";

        // 5) التحقق عند خدمة شدو
        int chosenCategoryId;

        if (categoryId != null)
        {
            // فئة محددة من المستخدمة: نفس السلوك القديم
            chosenCategoryId = categoryId.Value;

            var check = await _validator.CheckAsync(term, chosenCategoryId, payload, ct);
            if (check == null)
                return new RegisterResult(RegisterStatus.Unavailable, unavailableMsg);
            if (!check.IsAccepted)
                return new RegisterResult(RegisterStatus.Rejected, check.Message);
        }
        else
        {
            // اكتشاف تلقائي: نسأل شدو بفئة مبدئية، وهي ترجع الأنسب في scores
            var startId = allCats[0].CategoryId;

            var first = await _validator.CheckAsync(term, startId, payload, ct);
            if (first == null)
                return new RegisterResult(RegisterStatus.Unavailable, unavailableMsg);

            // إملاء أو خارج المواضيع أو غير صالح: تغيير الفئة ما يفيد
            if (first.IsCategoryIndependentRejection)
                return new RegisterResult(RegisterStatus.Rejected, first.Message);

            chosenCategoryId = first.BestCategoryId ?? startId;

            // لو الأنسب نفس المبدئية وانقبلت: خلاص. غير كذا نتحقق بالفئة الأنسب
            if (!(chosenCategoryId == startId && first.IsAccepted))
            {
                var second = await _validator.CheckAsync(term, chosenCategoryId, payload, ct);
                if (second == null)
                    return new RegisterResult(RegisterStatus.Unavailable, unavailableMsg);
                if (!second.IsAccepted)
                    return new RegisterResult(RegisterStatus.Rejected, second.Message);
            }
        }

        var catName = allCats.First(c => c.CategoryId == chosenCategoryId).Name;

        // 6) نحجز الكلمة أثناء الإنشاء عشان الحارس ما يحللها مرة ثانية
        using var reservation = _refresher.TryReserve(chosenCategoryId, term);
        if (reservation == null)
        {
            return new RegisterResult(RegisterStatus.Added,
                $"\"{term}\" is already being analyzed. Check back in a minute.",
                chosenCategoryId);
        }

        // 7) رزان تحفظ الكلمة وتشغّل التحليل (ياخذ دقيقة تقريباً)
        // نستخدم CancellationToken.None عشان لو المستخدمة سكّرت الصفحة يكمل التحليل
        var created = await _api.CreateKeywordAsync(chosenCategoryId, term, userId, CancellationToken.None);

        // رزان ما ردت: نحفظ الكلمة عندنا والحارس يحللها لاحقاً (خطة بديلة)
        if (created == null)
            return await SaveLocallyAsync(chosenCategoryId, term, catName, userId, ct);

        // رزان تقول الكلمة موجودة من قبل
        if (created.IsExisting)
        {
            return new RegisterResult(RegisterStatus.AlreadyTracked,
                $"This keyword is already tracked under \"{catName}\".",
                chosenCategoryId);
        }

        if (created.IsCreated)
        {
            // PipelineSucceeded = true يعني التحليل خلص والنتيجة جاهزة
            var analyzed = created.PipelineSucceeded == true;

            var message = analyzed
                ? $"\"{term}\" was accepted under \"{catName}\" and analyzed."
                : $"\"{term}\" was accepted under \"{catName}\". The analysis will finish shortly.";

            return new RegisterResult(RegisterStatus.Added, message, chosenCategoryId, analyzed);
        }

        return new RegisterResult(RegisterStatus.Unavailable,
            "Could not add the keyword. Please try again.");
    }

    // الخطة البديلة: نحفظ الكلمة نشطة بدون ترند، والحارس NewKeywordWorker يلقطها ويحللها
    private async Task<RegisterResult> SaveLocallyAsync(
        int categoryId, string term, string catName, int userId, CancellationToken ct)
    {
        var lower = term.ToLower();

        // يمكن رزان حفظتها قبل ما ينقطع الاتصال
        var exists = await _db.Keywords.AsNoTracking()
            .AnyAsync(k => k.CategoryId == categoryId && k.Keyword1.ToLower() == lower, ct);

        if (!exists)
        {
            _db.Keywords.Add(new Keyword
            {
                CategoryId = categoryId,
                Keyword1 = term,
                KeywordType = "UserDefined",
                CreatedByUserId = userId,
                Status = "Active",
                CreatedAt = DateTime.Now
            });

            try
            {
                await _db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                return new RegisterResult(RegisterStatus.Unavailable,
                    "Could not save the keyword. Please try again.");
            }
        }

        return new RegisterResult(RegisterStatus.Added,
            $"\"{term}\" was accepted under \"{catName}\" and is being analyzed. Check back in a few minutes.",
            categoryId);
    }
}