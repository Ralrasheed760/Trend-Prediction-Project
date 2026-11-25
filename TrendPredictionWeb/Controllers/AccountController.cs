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

namespace TrendPredictionWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly TrendPredictionDbContext _db;
        private readonly IPasswordHasher<AppUser> _hasher;
        private readonly EmailConfirmationTokenService _tokens;
        private readonly IAppEmailSender _email;
        private readonly IConfiguration _config;
        private readonly ILogger<AccountController> _logger;
        private readonly IHostEnvironment _env;

        public AccountController(
            TrendPredictionDbContext db,
            IPasswordHasher<AppUser> hasher,
            EmailConfirmationTokenService tokens,
            IAppEmailSender email,
            IConfiguration config,
            ILogger<AccountController> logger,
            IHostEnvironment env)
        {
            _db = db;
            _hasher = hasher;
            _tokens = tokens;
            _email = email;
            _config = config;
            _logger = logger;
            _env = env;
        }

        private bool EmailConfirmationEnabled => _config.GetValue("EmailConfirmation:Enabled", false);

        private string BuildLink(string action, object values)
        {
            var path = Url.Action(action, "Account", values)!;
            var baseUrl = _config["App:PublicBaseUrl"];
            return string.IsNullOrWhiteSpace(baseUrl)
                ? $"{Request.Scheme}://{Request.Host}{path}"
                : baseUrl.TrimEnd('/') + path;
        }

        [HttpGet]
        public IActionResult Register() =>
            User.Identity?.IsAuthenticated == true ? RedirectToAction("Index", "Home") : View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Register(RegisterViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var email = model.Email.Trim().ToLowerInvariant();
            if (await _db.Users.AnyAsync(u => u.Email == email))
            {
                ModelState.AddModelError(nameof(model.Email), "This email is already registered.");
                return View(model);
            }

            var user = new AppUser
            {
                FullName = FullNameRules.Normalize(model.FullName),
                Email = email,
                AccountStatus = EmailConfirmationEnabled ? "Pending" : "Active",
                CreatedAt = DateTime.Now
            };
            user.PasswordHash = _hasher.HashPassword(user, model.Password);

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            if (!EmailConfirmationEnabled)
            {
                TempData["Success"] = "Account created. Please log in.";
                return RedirectToAction(nameof(Login));
            }

            var sent = await TrySendConfirmationAsync(user);
            TempData["ConfirmEmail"] = user.Email;
            TempData["EmailSent"] = sent;
            return RedirectToAction(nameof(RegisterConfirmation));
        }

        [HttpGet]
        public IActionResult RegisterConfirmation()
        {
            var email = TempData["ConfirmEmail"] as string;
            if (email == null) return RedirectToAction(nameof(Login));

            ViewData["Email"] = email;
            ViewData["EmailSent"] = TempData["EmailSent"] is bool b && b;
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> ConfirmEmail(string? token)
        {
            if (string.IsNullOrEmpty(token) || !_tokens.TryRead(token, out var userId, out var email))
                return View("ConfirmEmailResult", "invalid");

            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null || !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
                return View("ConfirmEmailResult", "invalid");

            if (user.AccountStatus == "Active")
                return View("ConfirmEmailResult", "already");

            if (user.AccountStatus != "Pending")
                return View("ConfirmEmailResult", "invalid");

            user.AccountStatus = "Active";
            await _db.SaveChangesAsync();
            return View("ConfirmEmailResult", "success");
        }

        [HttpGet]
        public IActionResult ResendConfirmation() => View(new ResendConfirmationViewModel());

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResendConfirmation(ResendConfirmationViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var email = model.Email.Trim().ToLowerInvariant();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email && u.AccountStatus == "Pending");
            if (user != null && EmailConfirmationEnabled)
                await TrySendConfirmationAsync(user);

            TempData["Success"] = "If this email is waiting for confirmation, a new link has been sent.";
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public async Task<IActionResult> ConfirmEmailChange(string? token)
        {
            if (string.IsNullOrEmpty(token) || !_tokens.TryReadEmailChange(token, out var userId, out var oldEmail, out var newEmail))
                return View("ConfirmEmailResult", "invalid");

            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null || !string.Equals(user.Email, oldEmail, StringComparison.OrdinalIgnoreCase))
                return View("ConfirmEmailResult", "invalid");

            if (await _db.Users.AnyAsync(u => u.Email == newEmail && u.UserId != user.UserId))
                return View("ConfirmEmailResult", "invalid");

            user.Email = newEmail;
            try
            {
                await _db.SaveChangesAsync();
            }
            catch (DbUpdateException)
            {
                return View("ConfirmEmailResult", "invalid");
            }

            var signedInAsSameUser = User.Identity?.IsAuthenticated == true
                && User.FindFirstValue(ClaimTypes.NameIdentifier) == user.UserId.ToString();

            if (signedInAsSameUser)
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

            TempData["Success"] = "Your email address has been updated.";
            return signedInAsSameUser ? RedirectToAction("Index", "Profile") : RedirectToAction(nameof(Login));
        }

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
            if (!ModelState.IsValid) return View(model);

            var email = model.Email.Trim().ToLowerInvariant();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);
            var passwordOk = user != null && VerifyPassword(user, model.Password);

            if (user != null && passwordOk && user.AccountStatus == "Pending")
            {
                ModelState.AddModelError("", "Please confirm your email address first. Check your inbox for the confirmation link.");
                ViewData["ShowResend"] = true;
                return View(model);
            }

            if (user == null || !passwordOk || user.AccountStatus != "Active")
            {
                ModelState.AddModelError("", "Invalid credentials or inactive account.");
                return View(model);
            }

            var isAdmin = await _db.Admins.AnyAsync(a => a.UserId == user.UserId);

            var claims = new List<Claim>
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

            if (isAdmin)
                return RedirectToAction("Index", "Admin");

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

        // ---------- Forgot Password ----------
        [HttpGet]
        public IActionResult ForgotPassword() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            var email = model.Email.Trim().ToLowerInvariant();
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

            if (user != null)
            {
                var token = _tokens.CreateReset(user.UserId, user.Email, user.PasswordHash);
                var resetLink = BuildLink(nameof(ResetPassword), new { token });

                if (_env.IsDevelopment())
                {
                    _logger.LogInformation("\n--------------------------------------------------\n" +
                                           "🔑 [DEV PASSWORD RESET] To: {Email}\n" +
                                           "Reset Link:\n{Link}\n" +
                                           "--------------------------------------------------",
                                           user.Email, resetLink);
                }

                var body =
                    $"<p>Hello {WebUtility.HtmlEncode(user.FullName)},</p>" +
                    "<p>Please click the link below to reset your password:</p>" +
                    $"<p><a href=\"{WebUtility.HtmlEncode(resetLink)}\">Reset Password</a></p>" +
                    $"<p>This link expires in {_tokens.ResetLifetimeHours:0.#} hours. If you did not request this, ignore this email.</p>";

                try
                {
                    await _email.SendAsync(user.Email, "Reset Password - Marketing Trend Prediction", body);
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Failed to send reset email to user {UserId}", user.UserId);
                }
            }

            TempData["Success"] = "If your email is registered, you will receive a password reset link.";
            return RedirectToAction(nameof(Login));
        }

        // ---------- Reset Password ----------
        [HttpGet]
        public async Task<IActionResult> ResetPassword(string? token)
        {
            if (string.IsNullOrEmpty(token) || !_tokens.TryReadReset(token, out var userId, out var email, out var stamp))
                return View("ResetPasswordResult", "invalid");

            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null
                || !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)
                || !_tokens.MatchesStamp(user.PasswordHash, stamp))
                return View("ResetPasswordResult", "invalid");

            return View(new ResetPasswordViewModel { Token = token, Email = email });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
        {
            if (!ModelState.IsValid) return View(model);

            if (string.IsNullOrEmpty(model.Token) || !_tokens.TryReadReset(model.Token, out var userId, out var email, out var stamp))
                return View("ResetPasswordResult", "invalid");

            var user = await _db.Users.FirstOrDefaultAsync(u => u.UserId == userId);
            if (user == null
                || !string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase)
                || !_tokens.MatchesStamp(user.PasswordHash, stamp))
                return View("ResetPasswordResult", "invalid");

            user.PasswordHash = _hasher.HashPassword(user, model.Password);
            await _db.SaveChangesAsync();

            TempData["Success"] = "Your password has been successfully reset. You can now login.";
            return RedirectToAction(nameof(Login));
        }

        // ---------- Helpers ----------
        private async Task<bool> TrySendConfirmationAsync(AppUser user)
        {
            try
            {
                var token = _tokens.Create(user.UserId, user.Email);
                var link = BuildLink(nameof(ConfirmEmail), new { token });

                var body =
                    $"<p>Hello {WebUtility.HtmlEncode(user.FullName)},</p>" +
                    "<p>Please confirm your email address to activate your account:</p>" +
                    $"<p><a href=\"{WebUtility.HtmlEncode(link)}\">Confirm my email</a></p>" +
                    $"<p>This link expires in {_tokens.LifetimeHours:0.#} hours. If you did not create this account, ignore this email.</p>";

                await _email.SendAsync(user.Email, "Confirm your email - Marketing Trend Prediction", body);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send confirmation email to user {UserId}", user.UserId);
                return false;
            }
        }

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