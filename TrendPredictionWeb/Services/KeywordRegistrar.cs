using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public enum RegisterStatus
{
    Added,
    AlreadyTracked,
    Rejected,
    Invalid,
    Unavailable
}

public record RegisterResult(RegisterStatus Status, string Message, int? CategoryId = null, bool Analyzed = false);

public class KeywordRegistrar
{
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

        if (term.Length < 2 || term.Length > 150 || !Allowed.IsMatch(term))
        {
            return new RegisterResult(RegisterStatus.Invalid,
                $"Invalid keyword: \"{term}\". Please use English letters, numbers, spaces, - or & only (2 to 150 characters).");
        }

        var allCats = await _db.Categories.AsNoTracking().OrderBy(c => c.CategoryId).ToListAsync(ct);
        if (allCats.Count == 0)
            return new RegisterResult(RegisterStatus.Unavailable, "No categories are available right now.");

        if (categoryId != null && !allCats.Any(c => c.CategoryId == categoryId))
            return new RegisterResult(RegisterStatus.Invalid, "Please choose a valid category.");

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

        int chosenCategoryId;

        if (categoryId != null)
        {
            chosenCategoryId = categoryId.Value;

            var check = await _validator.CheckAsync(term, chosenCategoryId, payload, ct);
            if (check == null)
                return new RegisterResult(RegisterStatus.Unavailable, unavailableMsg);
            if (!check.IsAccepted)
                return new RegisterResult(RegisterStatus.Rejected, check.Message);
        }
        else
        {
            var startId = allCats[0].CategoryId;

            var first = await _validator.CheckAsync(term, startId, payload, ct);
            if (first == null)
                return new RegisterResult(RegisterStatus.Unavailable, unavailableMsg);

            if (first.IsCategoryIndependentRejection)
                return new RegisterResult(RegisterStatus.Rejected, first.Message);

            chosenCategoryId = first.BestCategoryId ?? startId;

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

        using var reservation = _refresher.TryReserve(chosenCategoryId, term);
        if (reservation == null)
        {
            return new RegisterResult(RegisterStatus.Added,
                $"\"{term}\" is already being analyzed. Check back in a minute.",
                chosenCategoryId);
        }

        var created = await _refresher.RunExclusiveAsync(
            () => _api.CreateKeywordAsync(chosenCategoryId, term, userId, CancellationToken.None),
            CancellationToken.None);

        if (created == null)
            return await SaveLocallyAsync(chosenCategoryId, term, catName, userId, ct);

        if (created.IsExisting)
        {
            return new RegisterResult(RegisterStatus.AlreadyTracked,
                $"This keyword is already tracked under \"{catName}\".",
                chosenCategoryId);
        }

        if (created.IsCreated)
        {
            var analyzed = created.PipelineSucceeded == true;

            var message = analyzed
                ? $"\"{term}\" was accepted under \"{catName}\" and analyzed."
                : $"\"{term}\" was accepted under \"{catName}\". The analysis will finish shortly.";

            return new RegisterResult(RegisterStatus.Added, message, chosenCategoryId, analyzed);
        }

        return new RegisterResult(RegisterStatus.Unavailable,
            "Could not add the keyword. Please try again.");
    }

    private async Task<RegisterResult> SaveLocallyAsync(
        int categoryId, string term, string catName, int userId, CancellationToken ct)
    {
        var lower = term.ToLower();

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