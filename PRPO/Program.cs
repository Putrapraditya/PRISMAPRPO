using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Repositories;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Middlewares;
using PRPO.Core.Interfaces;
using PRPO.Service;
using PRPO.Services;
using QuestPDF.Infrastructure;
using System.Data;


var builder = WebApplication.CreateBuilder(args);
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<ErrorHandlerMiddleware>();
QuestPDF.Settings.License = LicenseType.Community;

//  Tambahkan services ke container.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        sqlServerOptions => sqlServerOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(10),
            errorNumbersToAdd: null
        )
    )
);
builder.Services.AddDbContext<PrismaDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("PrismaConnection"),
        sqlServerOptions => sqlServerOptions.EnableRetryOnFailure()
    )
);


//  Authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Login";
        options.AccessDeniedPath = "/Error/Forbidden";
    });




builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = "LogViewer.Session";
});


// Authorization
builder.Services.AddAuthorization(AuthorizationPolicies.AddPolicies);
builder.Services.AddScoped<PrismaDbContext>();

// Services lainnya
builder.Services.AddSingleton<PRPO.Services.MenuCacheTokenService>();
builder.Services.AddScoped<DocumentNumberHelper>();
builder.Services.AddScoped<PdfGeneratorService>();
builder.Services.AddScoped<IEmployeeService, EmployeeService>();

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();
// repository
builder.Services.AddScoped<IInfrastrukturRepository, InfrastrukturRepository>();
builder.Services.AddScoped<IPermissionService, PermissionService>();
builder.Services.AddScoped<PRPO.Services.IBopPdfService, PRPO.Services.BopPdfService>();

builder.Services.AddMiniProfiler(options =>
{
    options.RouteBasePath = "/profiler"; // path akses MiniProfiler
    options.ColorScheme = StackExchange.Profiling.ColorScheme.Auto;
    options.TrackConnectionOpenClose = true;
}).AddEntityFramework();

//  Bangun aplikasi
var app = builder.Build();

// Inisialisasi direktori uploads
var uploadsPath = Path.Combine(app.Environment.WebRootPath, "uploads", "proyek", "logo");
if (!Directory.Exists(uploadsPath))
    Directory.CreateDirectory(uploadsPath);

uploadsPath = Path.Combine(app.Environment.WebRootPath, "uploads", "proyek", "denah");
if (!Directory.Exists(uploadsPath))
    Directory.CreateDirectory(uploadsPath);

//  Middleware pipeline

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// Gunakan error handler middleware kustom
app.UseMiddleware<ErrorHandlerMiddleware>();

// Middleware status code pages


app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();


app.UseSession();
app.UseMiniProfiler();

// Middleware pengecekan claim KodeProyek & NamaProyek
app.Use(async (context, next) =>
{
    // 1) Hormati [AllowAnonymous]
    var endpoint = context.GetEndpoint();
    var isAnonymousEndpoint = endpoint?.Metadata?
        .GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() != null;

    // Bypass untuk endpoint anonymous (mis. Preview & PreviewPdf)
    if (isAnonymousEndpoint)
    {
        await next();
        return;
    }

    // (Opsional) Bypass untuk asset/static/health
    var path = context.Request.Path;
    if (path.StartsWithSegments("/css") ||
        path.StartsWithSegments("/js") ||
        path.StartsWithSegments("/lib") ||
        path.StartsWithSegments("/images") ||
        path.StartsWithSegments("/favicon.ico"))
    {
        await next();
        return;
    }

    // 2) Kalau belum login → biarkan pipeline auth yang handle (redirect ke login via cookie scheme)
    var isAuthenticated = context.User?.Identity?.IsAuthenticated == true;
    if (!isAuthenticated)
    {
        await next();
        return;
    }

    // 3) Sudah login → baru enforce klaim proyek
    var hasKodeProyek = context.User.Claims.Any(c => c.Type == "KodeProyek");
    var hasNamaProyek = context.User.Claims.Any(c => c.Type == "NamaProyek");

    // Kecualikan path-path yang memang tidak perlu klaim proyek (mis. halaman pilih proyek, login, dll.)
    bool isAllowedPath =
        path.StartsWithSegments("/Login", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/Auth/Login", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/MsProyek", StringComparison.OrdinalIgnoreCase);

    if (!isAllowedPath && (!hasKodeProyek || !hasNamaProyek))
    {
        var basePath = context.Request.PathBase.HasValue ? context.Request.PathBase.Value : "";
        context.Response.Redirect($"{basePath}/MsProyek");
        return;
    }

    await next();
});

// Map controller routes
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}",
    defaults: new { controller = "Home", action = "Index" });

// Setelah app dibuat, konfigurasi HttpContextHelper
HttpContextHelper.Configure(app.Services.GetRequiredService<IHttpContextAccessor>());
NotificationHelper.Configure(app.Services); 

// Jalankan aplikasi
app.Run();