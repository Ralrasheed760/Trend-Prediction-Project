using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class TrendsController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;

    public TrendsController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        int? categoryId, string? keyword, string? prediction, CancellationToken ct)
    {
        var categories = await _db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        var model = new TrendsIndexViewModel
        {
            Categories = categories,
            SelectedCategoryId = categoryId ?? categories.FirstOrDefault()?.CategoryId,
            Keyword = keyword,
            PredictionFilter = prediction
        };

        if (model.SelectedCategoryId is int catId)
        {
            var result = await _api.GetTrendsAsync(catId, keyword, ct);

            if (result == null)
            {
                model.ServiceUnavailable = true;
            }
            else
            {
                model.Trends = result.Trends;

                if (!string.IsNullOrWhiteSpace(prediction))
                {
                    model.Trends = model.Trends
                        .Where(t => string.Equals(t.Prediction, prediction,
                                    StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }
            }
        }

        return View(model);
    }
}