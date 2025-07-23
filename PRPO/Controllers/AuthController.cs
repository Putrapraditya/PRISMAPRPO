using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;
using System.Text;
using PRPO.Infrastructure.Data;
using PRPO.Middlewares;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;


namespace WISECON_WEB.PAYROLL.Controllers
{
    public class AuthController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IMemoryCache _cache;
        private readonly ErrorHandlerMiddleware _errorHandler;
        private readonly PrismaDbContext _prismaContext;
        private readonly PRPO.Services.MenuCacheTokenService _menuCacheTokenService;

        public AuthController(AppDbContext context, IConfiguration configuration, IMemoryCache cache, ErrorHandlerMiddleware errorHandler, PrismaDbContext prismaContext, PRPO.Services.MenuCacheTokenService menuCacheTokenService)
        {
            _context = context;
            _configuration = configuration;
            _cache = cache;
            _errorHandler = errorHandler;
            _prismaContext = prismaContext;
            _menuCacheTokenService = menuCacheTokenService;
        }

        private async Task<UMEmployee?> GetEmployeeByNIKAsync(string nik)
        {
            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            var sql = @"
            SELECT
                e.NIK,
                e.Name,
                e.Email,
                UM_DB.dbo.GetEncryptDecrypt(e.NIK,'D') AS Password,
                e.Branch,
                e.Divisi,
                e.Position,
                e.Status_Employee,
                u.RoleID
            FROM UM_DB.dbo.UM_Employee e
            JOIN UM_DB.dbo.UM_User u ON e.NIK = u.UserID
            WHERE e.NIK = @nik
            AND u.RoleID LIKE 'PRPO%'
        ";

            using var command = new SqlCommand(sql, connection);
            command.Parameters.AddWithValue("@nik", nik);

            using var reader = await command.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                return new UMEmployee
                {
                    NIK = reader["NIK"]?.ToString() ?? "",
                    Name = reader["Name"]?.ToString() ?? "",
                    Email = reader["Email"]?.ToString() ?? "",
                    Password = reader["Password"]?.ToString() ?? "",
                    Branch = reader["Branch"]?.ToString() ?? "",
                    Divisi = reader["Divisi"]?.ToString() ?? "",
                    Position = reader["Position"]?.ToString() ?? "",
                    Status_Employee = reader["Status_Employee"]?.ToString() ?? "",
                    Role = reader["RoleID"]?.ToString() ?? ""
                };
            }
            return null;
        }

        [HttpPost]
        [AllowAnonymous]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string usernameOrEmailAddress, string password, string returnUrl, bool rememberMe = false)
        {
            try
            {
                // Ambil data employee dari database UM_DB
                var employee = await GetEmployeeByNIKAsync(usernameOrEmailAddress.Trim());

                if (employee == null)
                {
                    TempData["Error"] = "NIK tidak ditemukan.";
                    return RedirectToRoute("default");
                }

                // Cek password (case insensitive)
                if (!string.Equals(employee.Password.Trim(), password.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    TempData["Error"] = "Password salah.";
                    return RedirectToRoute("default");
                }

                // Bisa tambah validasi Status_Employee aktif atau lain-lain sesuai kebutuhan

                // Buat claim berdasarkan data employee yang ada
                var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, employee.Name),
                new Claim(ClaimTypes.NameIdentifier, employee.NIK),
                new Claim(ClaimTypes.Role, employee.Role),
                new Claim("Email", employee.Email ?? ""),
                new Claim("Branch", employee.Branch ?? ""),
                new Claim("Divisi", employee.Divisi ?? ""),
                new Claim("Position", employee.Position ?? ""),
                new Claim("Status_Employee", employee.Status_Employee ?? ""),
                // tambahkan claim lain jika perlu
            };

                var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
                var principal = new ClaimsPrincipal(identity);

                var defaultExpiration = TimeSpan.Parse(_configuration["Authentication:LoginExpiration:DefaultExpiration"]);
                var rememberMeExpiration = TimeSpan.Parse(_configuration["Authentication:LoginExpiration:RememberMeExpiration"]);

                var authProperties = new AuthenticationProperties
                {
                    IsPersistent = rememberMe,
                    ExpiresUtc = DateTimeOffset.UtcNow.Add(rememberMe ? rememberMeExpiration : defaultExpiration)
                };

                // --- Cache Menu ---
                var userRole = employee.Role;
                if (!string.IsNullOrEmpty(userRole))
                {
                    var cacheKey = $"menu_{userRole}";

                    var accessibleMenuCodes = await _context.UtilGroupMenus
                        .Where(g => g.KodeGroup == userRole && g.bView)
                        .Select(g => g.KodeMenu)
                        .ToListAsync();

                    var menuData = await _context.UtilMenus
                        .Include(m => m.MenuControl)
                        .Where(m => m.bTampil && accessibleMenuCodes.Contains(m.KodeMenu))
                        .OrderBy(m => m.UrutanMenu)
                        .ToListAsync();

                    var menuItems = menuData.Select(d => new PRPO.Core.Entities.DTOs.CachedMenuDto
                    {
                        KodeMenu = d.KodeMenu,
                        JudulMenu = d.JudulMenu,
                        ParentMenu = d.ParentMenu,
                        bHeader = d.bHeader,
                        NamaAssembly = d.MenuControl?.NamaAssembly,
                        UrutanMenu = d.UrutanMenu ?? 0
                    }).ToList();

                    var menuDict = menuItems.ToDictionary(m => m.KodeMenu);
                    var hierarchicalMenu = new List<PRPO.Core.Entities.DTOs.CachedMenuDto>();

                    foreach (var item in menuItems.OrderBy(m => m.UrutanMenu))
                    {
                        if (string.IsNullOrEmpty(item.ParentMenu) || !menuDict.ContainsKey(item.ParentMenu))
                        {
                            hierarchicalMenu.Add(item);
                        }
                        else
                        {
                            if (menuDict.TryGetValue(item.ParentMenu, out var parent))
                            {
                                parent.SubMenus.Add(item);
                            }
                        }
                    }

                    var cacheEntryOptions = new MemoryCacheEntryOptions()
                        .SetSlidingExpiration(TimeSpan.FromHours(8))
                        .AddExpirationToken(_menuCacheTokenService.GetChangeToken());

                    _cache.Set(cacheKey, hierarchicalMenu, cacheEntryOptions);
                    HttpContext.Session.SetString("MenuCacheKey", cacheKey);
                }
                // --- End Cache Menu ---

                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, authProperties);

                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                    return LocalRedirect(returnUrl);

                return RedirectToAction("Index", "MsProyek");
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan saat login.", HttpContext, ex);
                TempData["Error"] = "Terjadi kesalahan saat login. Silakan coba lagi. " + ex.Message;
                return RedirectToRoute("default");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var group = User.FindFirst("Group")?.Value;
            _cache.Remove($"SidebarMenus_{group}");
            await HttpContext.SignOutAsync("Cookies");
            // return Redirect("~/");
            return RedirectToRoute("default");
        }


    }
}
