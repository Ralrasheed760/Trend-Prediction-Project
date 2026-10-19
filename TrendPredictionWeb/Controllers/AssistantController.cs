using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Services;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class AssistantController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;

    public AssistantController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    // الصفحة ترسل السؤال هنا، ونرد بـ JSON (من غير ما تتحدث الصفحة كلها)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Ask(int trendId, string? question, CancellationToken ct)
    {
        question = question?.Trim();

        if (string.IsNullOrEmpty(question))
            return Json(new { status = "Error", answer = (string?)null, message = "Please type a question first." });

        if (question.Length > 500)
            return Json(new { status = "Error", answer = (string?)null, message = "Your question is too long (500 characters max)." });

        // نجيب الفئة والاسم من القاعدة (ما نثق بما يرسله المتصفح)
        var trend = await _db.Trends
            .AsNoTracking()
            .Where(t => t.TrendId == trendId)
            .Select(t => new { t.CategoryId, t.Name })
            .FirstOrDefaultAsync(ct);

        if (trend == null)
            return Json(new { status = "Error", answer = (string?)null, message = "Trend not found." });

        var result = await _api.AskAsync(trend.CategoryId, trend.Name, question, ct);

        // الخدمة واقفة
        if (result?.Chat == null)
            return Json(new
            {
                status = "Unavailable",
                answer = (string?)null,
                message = "The assistant is not available right now. Please try again later."
            });

        // Gemini ما رد بنجاح
        if (result.Chat.Status != "Success" || string.IsNullOrWhiteSpace(result.Chat.Answer))
            return Json(new
            {
                status = result.Chat.Status ?? "Unavailable",
                answer = (string?)null,
                message = result.Chat.Message ?? "The assistant could not answer right now. Please try again later."
            });

        return Json(new { status = "Success", answer = result.Chat.Answer, message = (string?)null });
    }
}