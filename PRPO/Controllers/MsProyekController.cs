using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using PRPO.Helpers;
using System.Security.Claims;
using Microsoft.Extensions.Caching.Memory;

namespace PRPO.Controllers
{
    [Authorize]
    public class MsProyekController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IMemoryCache _cache;


        public MsProyekController(AppDbContext context, IConfiguration configuration, DocumentNumberHelper documentNumberHelper, IMemoryCache cache)
        {
            _context = context;
            _configuration = configuration;
            _documentNumberHelper = documentNumberHelper;
            _cache = cache;

        }

        public IActionResult Index(string orderBy, string search)
        {
            var proyekQuery = _context.MsProyeks.AsQueryable();

            // Pencarian
            if (!string.IsNullOrWhiteSpace(search))
            {
                proyekQuery = proyekQuery.Where(p => p.NamaProyek.Contains(search));
            }

            // Pengurutan
            switch (orderBy?.ToLower())
            {
                case "name_asc":
                    proyekQuery = proyekQuery.OrderBy(p => p.NamaProyek);
                    break;
                case "name_desc":
                    proyekQuery = proyekQuery.OrderByDescending(p => p.NamaProyek);
                    break;
                case "latest":
                default:
                    proyekQuery = proyekQuery.OrderByDescending(p => p.WaktuDibuat); // Terbaru dulu
                    break;
            }

            var proyekList = proyekQuery.ToList();

            // Jika request AJAX, kembalikan hanya partial content
            if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
            {
                return PartialView("_ProjectList", proyekList);
            }

            return View(proyekList);
        }

        public async Task<IActionResult> MasukProyek(string kodeProyek)
        {
            var proyek = await _context.MsProyeks.FirstOrDefaultAsync(p => p.KodeProyek == kodeProyek);
            if (proyek == null)
            {
                TempData["Error"] = "Proyek tidak ditemukan.";
                return RedirectToAction("Index");
            }

            var identity = User.Identity as ClaimsIdentity;
            if (identity == null)
            {
                return RedirectToAction("Login", "Account");
            }

            var claims = identity.Claims
                .Where(c => c.Type != "KodeProyek" && c.Type != "NamaProyek")
                .ToList();

            claims.Add(new Claim("KodeProyek", proyek.KodeProyek));
            claims.Add(new Claim("NamaProyek", proyek.NamaProyek));

            var newIdentity = new ClaimsIdentity(claims, identity.AuthenticationType);
            var principal = new ClaimsPrincipal(newIdentity);

            var rememberMe = false;
            var defaultExpiration = TimeSpan.Parse(_configuration["Authentication:LoginExpiration:DefaultExpiration"]);
            var rememberMeExpiration = TimeSpan.Parse(_configuration["Authentication:LoginExpiration:RememberMeExpiration"]);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = rememberMe,
                ExpiresUtc = DateTimeOffset.UtcNow.Add(rememberMe ? rememberMeExpiration : defaultExpiration)
            };

            await HttpContext.SignInAsync("Cookies", principal, authProperties);

        return RedirectToAction("Index", "Home");
            
        }

        [HttpGet] // Menampilkan form create
        public IActionResult Create()
        {
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(MsProyek proyek, IFormFile LogoFile, IFormFile DenahFile)
        {
            ModelState.Remove("Logo");
            ModelState.Remove("Denah");
            ModelState.Remove("KodeProyek");

            if (ModelState.IsValid)
            {
                var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

                if (LogoFile == null || LogoFile.Length <= 0)
                {
                    ModelState.AddModelError("LogoFile", "Logo wajib diunggah.");
                    return View(proyek);
                }

                if (DenahFile == null || DenahFile.Length <= 0)
                {
                    ModelState.AddModelError("DenahFile", "Denah wajib diunggah.");
                    return View(proyek);
                }

                var logoResult = await FileUploadHelper.UploadFileAsync(LogoFile, wwwRootPath, "uploads/proyek/logo");
                if (!logoResult.Success)
                {
                    ModelState.AddModelError("LogoFile", logoResult.ErrorMessage);
                    return View(proyek);
                }
                proyek.Logo = logoResult.FilePath;

                var denahResult = await FileUploadHelper.UploadSvgFileAsync(DenahFile, wwwRootPath, "uploads/proyek/denah");
                if (!denahResult.Success)
                {
                    ModelState.AddModelError("DenahFile", denahResult.ErrorMessage);
                    return View(proyek);
                }
                proyek.Denah = denahResult.FilePath;

                try
                {
                    string documentCode = "PRK";
                    var kodeProyek = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
                    proyek.KodeProyek = kodeProyek;
                }
                catch (Exception ex)
                {
                    ModelState.AddModelError(string.Empty, $"Gagal menghasilkan kode proyek: {ex.Message}");
                    return View(proyek);
                }

                proyek.WaktuDibuat = DateTime.Now;
                proyek.DibuatOleh = User.Identity?.Name ?? "System";

                try
                {
                    _context.MsProyeks.Add(proyek);
                    await _context.SaveChangesAsync();
                    return RedirectToAction(nameof(Index));
                }
                catch (Exception ex)
                {
                    if (!string.IsNullOrEmpty(proyek.Logo))
                    {
                        var fullPathLogo = Path.Combine(wwwRootPath, proyek.Logo.TrimStart('/'));
                        if (System.IO.File.Exists(fullPathLogo)) System.IO.File.Delete(fullPathLogo);
                    }

                    if (!string.IsNullOrEmpty(proyek.Denah))
                    {
                        var fullPathDenah = Path.Combine(wwwRootPath, proyek.Denah.TrimStart('/'));
                        if (System.IO.File.Exists(fullPathDenah)) System.IO.File.Delete(fullPathDenah);
                    }

                    ModelState.AddModelError(string.Empty, "Terjadi kesalahan saat menyimpan data.");
                    return View(proyek);
                }
            }
            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");

            return View(proyek);
        }
        [HttpGet]
        public async Task<IActionResult> Edit(string kodeproyek)
        {
            if (string.IsNullOrEmpty(kodeproyek))
                return NotFound();

            var proyek = await _context.MsProyeks.FirstOrDefaultAsync(p => p.KodeProyek == kodeproyek);
            if (proyek == null)
                return NotFound();

            return View(proyek);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string kodeproyek, MsProyek proyek, IFormFile LogoFile, IFormFile DenahFile)
        {
            ModelState.Remove("Logo");
            ModelState.Remove("Denah");

            if (string.IsNullOrEmpty(kodeproyek) || proyek == null || kodeproyek != proyek.KodeProyek)
            {
                return NotFound();
            }

            var existingProyek = await _context.MsProyeks
                .FirstOrDefaultAsync(p => p.KodeProyek == kodeproyek);

            if (existingProyek == null)
            {
                return NotFound();
            }

            var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            ModelState.Remove("LogoFile");
            ModelState.Remove("DenahFile");

            if (!ModelState.IsValid)
            {
                return View(proyek);
            }

            try
            {
                if (LogoFile != null && LogoFile.Length > 0)
                {
                    var logoResult = await FileUploadHelper.UploadFileAsync(LogoFile, wwwRootPath, "uploads/proyek/logo");
                    if (!logoResult.Success)
                    {
                        ModelState.AddModelError("LogoFile", logoResult.ErrorMessage);
                        return View(proyek);
                    }

                    if (!string.IsNullOrEmpty(existingProyek.Logo))
                    {
                        var oldLogoPath = Path.Combine(wwwRootPath, existingProyek.Logo.TrimStart('/'));
                        if (System.IO.File.Exists(oldLogoPath))
                            System.IO.File.Delete(oldLogoPath);
                    }

                    existingProyek.Logo = logoResult.FilePath;
                }

                if (DenahFile != null && DenahFile.Length > 0)
                {
                    var denahResult = await FileUploadHelper.UploadSvgFileAsync(DenahFile, wwwRootPath, "uploads/proyek/denah");
                    if (!denahResult.Success)
                    {
                        ModelState.AddModelError("DenahFile", denahResult.ErrorMessage);
                        return View(proyek);
                    }

                    if (!string.IsNullOrEmpty(existingProyek.Denah))
                    {
                        var oldDenahPath = Path.Combine(wwwRootPath, existingProyek.Denah.TrimStart('/'));
                        if (System.IO.File.Exists(oldDenahPath))
                            System.IO.File.Delete(oldDenahPath);
                    }

                    existingProyek.Denah = denahResult.FilePath;
                }

                existingProyek.NamaProyek = proyek.NamaProyek;
                existingProyek.NamaPemilik = proyek.NamaPemilik;
                existingProyek.NamaGudang = proyek.NamaGudang;
                existingProyek.Alamat = proyek.Alamat;
                existingProyek.Kecamatan = proyek.Kecamatan;
                existingProyek.Kota = proyek.Kota;
                existingProyek.Provinsi = proyek.Provinsi;
                existingProyek.KodePos = proyek.KodePos;
                existingProyek.Lantitude = proyek.Lantitude;
                existingProyek.Longtitute = proyek.Longtitute;
                existingProyek.LuasTanah = proyek.LuasTanah;
                existingProyek.Status = proyek.Status;

                existingProyek.WaktuDiEdit = DateTime.Now;
                existingProyek.DiubahOleh = User.Identity?.Name ?? "System";

                _context.MsProyeks.Update(existingProyek);
                await _context.SaveChangesAsync();
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", "Gagal memperbarui data.");
                return View(proyek);
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var group = User.FindFirst("Group")?.Value;
            _cache.Remove($"SidebarMenus_{group}");
            await HttpContext.SignOutAsync("Cookies");
             return Redirect("~/");
            //return RedirectToRoute("default");
        }
    }
}
