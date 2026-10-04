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

namespace TrendPredictionWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly TrendPredictionDbContext _db;
        private readonly IPasswordHasher<AppUser> _hasher;

        public AccountController(TrendPredictionDbContext db, IPasswordHasher<AppUser> hasher)
        {
            _db = db;
            _hasher = hasher;
        }

        // ---------- Register (1.1 - 1.4) ----------
        [HttpGet]
        public IActionResult Register() =>
            User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid) return View(model);                       // 1.2 Validate fields

            var email = model.Email.Trim().ToLowerInvariant();
            if (await _db.Users.AnyAsync(u => u.Email == email))               // 1.3 Check email
            {
                ModelState.AddModelError(nameof(model.Email), "This email is already registered.");
                return View(model);                                            // "email exists"
            }

            var user = new AppUser                                             // 1.4 Create user record
            {
                FullName = model.FullName.Trim(),
                Email = email,
                AccountStatus = "Active",
                CreatedAt = DateTime.Now
            };
            user.PasswordHash = _hasher.HashPassword(user, model.Password);

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            TempData["Success"] = "Account created. Please log in.";
            return RedirectToAction(nameof(Login));
        }

        // ---------- Login (1.5 - 1.8) ----------
        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true) return RedirectToAction("Index", "Home");
            ViewData["ReturnUrl"] = returnUrl;
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
        {
            ViewData["ReturnUrl"] = returnUrl;
            if (!ModelState.IsValid) return View(model);                       // 1.5 Capture login input

            var email = model.Email.Trim().ToLowerInvariant();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

            if (user == null || user.AccountStatus != "Active" || !VerifyPassword(user, model.Password))  // 1.6
            {
                ModelState.AddModelError("", "Invalid credentials or inactive account.");
                return View(model);
            }

            var isAdmin = await _db.Admins.AnyAsync(a => a.UserId == user.UserId);

            var claims = new List<Claim>                                       // 1.7 Generate session
            {
                new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new(ClaimTypes.Name, user.FullName),
                new(ClaimTypes.Email, user.Email),
                new(ClaimTypes.Role, isAdmin ? "Admin" : "User")
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = model.RememberMe });

            // ** توجيه الأدمن للوحته مباشرة **
            if (isAdmin)
                return RedirectToAction("Index", "Admin");

            // 1.8 Determine first login: لو ما عندها Preferences تروح لصفحة التفضيلات
            var hasPreferences = await _db.Preferences.AnyAsync(p => p.UserId == user.UserId);
            if (!hasPreferences && !isAdmin)
                return RedirectToAction("Index", "Preferences");

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        // ---------- Logout (1.9) ----------
        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        public IActionResult AccessDenied() => View();

        private bool VerifyPassword(AppUser user, string password)
        {
            try
            {
                var result = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
                return result != PasswordVerificationResult.Failed;
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}