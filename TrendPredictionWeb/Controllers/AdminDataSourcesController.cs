using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize(Roles = "Admin")]
public class AdminDataSourcesController : Controller
{
    private static readonly string[] Roles = { "Primary", "Supporting" };

    private readonly TrendPredictionDbContext _db;
    public AdminDataSourcesController(TrendPredictionDbContext db) => _db = db;

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // 7.8 Manage Data Sources: عرض
    public async Task<IActionResult> Index()
    {
        var rows = await _db.DataSources.AsNoTracking()
            .OrderBy(d => d.SourceName)
            .Select(d => new DataSourceRow
            {
                DataSourceId = d.DataSourceId,
                SourceName = d.SourceName,
                SourceType = d.SourceType,
                SourceRole = d.SourceRole,
                Status = d.Status,
                LastCheckedAt = d.LastCheckedAt,
                LastError = d.LastError
            }).ToListAsync();

        return View(rows);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new DataSourceForm());

    // 7.9 Maintain Data Sources: إضافة
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(DataSourceForm form)
    {
        if (!Roles.Contains(form.SourceRole))
            ModelState.AddModelError(nameof(form.SourceRole), "Invalid role.");
        if (!ModelState.IsValid) return View("Form", form);

        var name = form.SourceName.Trim();
        if (await _db.DataSources.AnyAsync(d => d.SourceName == name))
        {
            ModelState.AddModelError(nameof(form.SourceName), "A data source with this name already exists.");
            return View("Form", form);
        }

        var adminId = await _db.Admins.Where(a => a.UserId == CurrentUserId)
                               .Select(a => a.AdminId).FirstOrDefaultAsync();
        if (adminId == 0)
        {
            ModelState.AddModelError("", "Your admin record was not found.");
            return View("Form", form);
        }

        _db.DataSources.Add(new DataSource
        {
            SourceName = name,
            SourceType = form.SourceType.Trim(),
            SourceRole = form.SourceRole,
            Status = "Active",
            AdminId = adminId
        });
        await _db.SaveChangesAsync();

        TempData["Success"] = $"Data source \"{name}\" added.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var d = await _db.DataSources.AsNoTracking().FirstOrDefaultAsync(x => x.DataSourceId == id);
        if (d == null) return NotFound();

        return View("Form", new DataSourceForm
        {
            DataSourceId = d.DataSourceId,
            SourceName = d.SourceName,
            SourceType = d.SourceType,
            SourceRole = d.SourceRole
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(DataSourceForm form)
    {
        if (!Roles.Contains(form.SourceRole))
            ModelState.AddModelError(nameof(form.SourceRole), "Invalid role.");
        if (!ModelState.IsValid) return View("Form", form);

        var d = await _db.DataSources.FindAsync(form.DataSourceId);
        if (d == null) return NotFound();

        var name = form.SourceName.Trim();
        if (await _db.DataSources.AnyAsync(x => x.SourceName == name && x.DataSourceId != d.DataSourceId))
        {
            ModelState.AddModelError(nameof(form.SourceName), "A data source with this name already exists.");
            return View("Form", form);
        }

        d.SourceName = name;
        d.SourceType = form.SourceType.Trim();
        d.SourceRole = form.SourceRole;
        await _db.SaveChangesAsync();

        TempData["Success"] = "Data source updated.";
        return RedirectToAction(nameof(Index));
    }

    // تفعيل أو تعطيل
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(int id)
    {
        var d = await _db.DataSources.FindAsync(id);
        if (d == null) return NotFound();

        d.Status = d.Status == "Active" ? "Inactive" : "Active";
        await _db.SaveChangesAsync();

        TempData["Success"] = $"{d.SourceName} is now {d.Status}.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var d = await _db.DataSources.FindAsync(id);
        if (d == null) return NotFound();

        try
        {
            _db.DataSources.Remove(d);
            await _db.SaveChangesAsync();
            TempData["Success"] = "Data source deleted.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "This source already has collected data linked to it and cannot be deleted. Deactivate it instead.";
        }

        return RedirectToAction(nameof(Index));
    }
}