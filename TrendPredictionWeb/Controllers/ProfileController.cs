using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net;
using System.Security.Claims;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;
using AppUser = TrendPredictionWeb.Models.User;

[Authorize]
public class ProfileController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly IPasswordHasher<AppUser> _hasher;
    private readonly EmailConfirmationTokenService _tokens;
    private readonly IAppEmailSender _email;
    private readonly IConfiguration _config;
    private readonly ILogger<ProfileController> _logger;

    public ProfileController(
        TrendPredictionDbContext db,
        IPasswordHasher<AppUser> hasher,
        EmailConfirmationTokenService tokens,
        IAppEmailSender email,
        IConfiguration config,
        ILogger<ProfileController> logger)
    {
        _db = db;
        _hasher = hasher;
        _tokens = tokens;
        _email = email;
        _config = config;
        _logger = logger;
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

        var emailChanged = !string.Equals(email, user.Email, StringComparison.OrdinalIgnoreCase);
        var needsConfirmation = emailChanged && _config.GetValue("EmailConfirmation:Enabled", false);

        if (needsConfirmation && !await TrySendEmailChangeAsync(user, email))
        {
            ModelState.AddModelError("Profile.Email", "We could not send a confirmation link to the new email. Please try again later.");
            return View("Index", new ProfilePageViewModel { Profile = model });
        }

        user.FullName = FullNameRules.Normalize(model.FullName);
        if (emailChanged && !needsConfirmation)
            user.Email = email;
        await _db.SaveChangesAsync();

        await RefreshSignInAsync(user);

        TempData["Success"] = needsConfirmation
            ? "Profile updated. A confirmation link was sent to your new email; the change applies once you confirm it."
            : "Profile updated.";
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

    private async Task<bool> TrySendEmailChangeAsync(AppUser user, string newEmail)
    {
        try
        {
            var token = _tokens.CreateEmailChange(user.UserId, user.Email, newEmail);
            var path = Url.Action("ConfirmEmailChange", "Account", new { token })!;
            var baseUrl = _config["App:PublicBaseUrl"];
            var link = string.IsNullOrWhiteSpace(baseUrl)
                ? $"{Request.Scheme}://{Request.Host}{path}"
                : baseUrl.TrimEnd('/') + path;

            var body =
                $"<p>Hello {WebUtility.HtmlEncode(user.FullName)},</p>" +
                "<p>Please confirm your new email address to complete the change:</p>" +
                $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Confirm new email</a></p>" +
                $"<p>This link expires in {_tokens.EmailChangeLifetimeHours:0.#} hours. If you did not request this, ignore this email.</p>";

            await _email.SendAsync(newEmail, "Confirm your new email - Marketing Trend Prediction", body);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to send email-change confirmation for user {UserId}", user.UserId);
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
            current.Properties);
    }
}