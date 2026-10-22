using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using AppUser = TrendPredictionWeb.Models.User;
using TrendPredictionWeb.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Localization; // جديد: لضبط ثقافة الموقع
using System.Globalization;              // جديد: لضبط ثقافة الموقع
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
builder.Services.AddHttpClient<FastApiClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["FastApi:BaseUrl"]!);
    client.Timeout = TimeSpan.FromSeconds(
        builder.Configuration.GetValue("FastApi:TimeoutSeconds", 120));
});

// جديد: عميل Discovery، نفس عنوان رزان لكن مهلة أطول (الطلب يأخذ دقايق)
builder.Services.AddHttpClient<DiscoveryClient>(client =>
{
    client.BaseAddress = new Uri(builder.Configuration["FastApi:BaseUrl"]!);
    client.Timeout = TimeSpan.FromMinutes(
        builder.Configuration.GetValue("Discovery:TimeoutMinutes", 15));
});

builder.Services.AddScoped<TrendChangeNotifier>(); // جديد: خدمة إشعارات تغيّر التوقع

// جديد: خدمة إضافة كلمة جديدة من صفحة البحث (فحص + تحقق شدو + حفظ)
builder.Services.AddScoped<KeywordRegistrar>();

// جديد: موظف الاستقبال الوحيد لتحديث الكلمات (نسخة وحدة تمنع تكرار تحليل نفس الكلمة)
builder.Services.AddSingleton<KeywordRefresher>();

builder.Services.AddHostedService<TrendRefreshService>();  // الدورة اليومية (تحديث + Discovery)
builder.Services.AddHostedService<NewKeywordWorker>();     // جديد: تحليل الكلمات الجديدة فوراً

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

// جديد: ثقافة ثابتة en-US عشان التواريخ تطلع ميلادية (مو هجرية) والأرقام ثابتة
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