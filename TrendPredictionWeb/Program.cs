using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using AppUser = TrendPredictionWeb.Models.User;
using TrendPredictionWeb.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization;
using System.Globalization;

// [Amshaa] Added: QuestPDF community license, required for PDF reports
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

builder.Services.AddDbContext<TrendPredictionDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
        options.SlidingExpiration = true;

        // تثبيت إعدادات أمان الكوكي صراحة (نفس القيم الافتراضية الحالية)
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    });

builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();
builder.Services.AddSingleton<EmailConfirmationTokenService>();
builder.Services.AddScoped<IAppEmailSender, SmtpEmailSender>();

builder.Services.AddHttpClient<KeywordValidationClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["KeywordValidation:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(
        builder.Configuration.GetValue("KeywordValidation:TimeoutSeconds", 30));
});

// [Amshaa] Added: HTTP client for the FastAPI AI service
builder.Services.AddHttpClient<FastApiClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["FastApi:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(
        builder.Configuration.GetValue("FastApi:TimeoutSeconds", 120));
});

// [Amshaa] Added: Discovery client, same FastAPI address but a longer timeout
builder.Services.AddHttpClient<DiscoveryClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["FastApi:BaseUrl"]!);
    client.Timeout = TimeSpan.FromMinutes(
        builder.Configuration.GetValue("Discovery:TimeoutMinutes", 15));
});

// [Amshaa] Added: creates notifications when a trend prediction changes
builder.Services.AddScoped<TrendChangeNotifier>();

// [Amshaa] Added: adds a new keyword from the Trends search (validation + save)
builder.Services.AddScoped<KeywordRegistrar>();

// [Amshaa] Added: single shared instance that refreshes keywords one at a time
builder.Services.AddSingleton<KeywordRefresher>();

// [Amshaa] Added: daily refresh cycle (update + Discovery)
builder.Services.AddHostedService<TrendRefreshService>();

// [Amshaa] Added: analyzes new keywords right away
builder.Services.AddHostedService<NewKeywordWorker>();

var app = builder.Build();

// Configure the HTTP request pipeline.

// **هنا تم إضافة إعدادات التقاط الرأس البروكسي الخاص بـ ngrok في البداية**
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

// [Amshaa] Added: fixed en-US culture so dates use the Gregorian calendar and numbers stay consistent
var supportedCultures = new[] { new CultureInfo("en-US") };
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture("en-US"),
    SupportedCultures = supportedCultures,
    SupportedUICultures = supportedCultures
});

app.UseAuthentication();
app.UseAuthorization();
app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();