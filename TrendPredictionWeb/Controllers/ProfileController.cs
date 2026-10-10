using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;
using AppUser = TrendPredictionWeb.Models.User;

[Authorize]
public class ProfileController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;

    public ProfileController(TrendPredictionDbContext db, IPasswordHasher<AppUser> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    private static ProfilePageViewModel PageFor(AppUser user) => new()
    {
        Profile = new ProfileViewModel { FullName = user.FullName, Email = user.Email }
    };

    // 6.6 Capture Account Update
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == CurrentUserId);
        if (user == null) return NotFound();
        return View(PageFor(user));
    }

    // 6.11 Validate Account Data + 6.10 Update User Record
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile([Bind(Prefix = "Profile")] ProfileViewModel model)
    {
        var user = await _db.Users.FindAsync(CurrentUserId);
        if (user == null) return NotFound();

        if (!ModelState.IsValid)
            return View("Index", new ProfilePageViewModel { Profile = model });

        var email = model.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == email && u.UserId != user.UserId))
        {
            ModelState.AddModelError("Profile.Email", "This email is already registered.");
            return View("Index", new ProfilePageViewModel { Profile = model });
        }

        user.FullName = model.FullName.Trim();
        user.Email = email;
        await _db.SaveChangesAsync();

        await RefreshSignInAsync(user);   // يحدّث الاسم والإيميل داخل الـ Cookie

        TempData["Success"] = "Profile updated.";   // update confirmation
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "Password")] ChangePasswordViewModel model)
    {
        var user = await _db.Users.FindAsync(CurrentUserId);
        if (user == null) return NotFound();

        if (!ModelState.IsValid)
            return View("Index", PageFor(user));

        if (!IsCurrentPasswordCorrect(user, model.CurrentPassword))
        {
            ModelState.AddModelError("Password.CurrentPassword", "Current password is incorrect.");
            return View("Index", PageFor(user));
        }

        if (model.NewPassword == model.CurrentPassword)
        {
            ModelState.AddModelError("Password.NewPassword", "The new password must be different from the current one.");
            return View("Index", PageFor(user));
        }

        user.PasswordHash = _hasher.HashPassword(user, model.NewPassword);
        await _db.SaveChangesAsync();

        TempData["Success"] = "Password changed.";
        return RedirectToAction(nameof(Index));
    }

    private bool IsCurrentPasswordCorrect(AppUser user, string password)
    {
        try
        {
            return _hasher.VerifyHashedPassword(user, user.PasswordHash, password)
                   != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private async Task RefreshSignInAsync(AppUser user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, User.IsInRole("Admin") ? "Admin" : "User")
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        var current = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            current.Properties);   // نحافظ على إعداد Remember me
    }
}