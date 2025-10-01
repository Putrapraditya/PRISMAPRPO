using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;

namespace YourApp.Controllers
{
    [Route("maps")]
    public class SvgMapController : Controller
    {
        private readonly AppDbContext _db;
        private readonly IWebHostEnvironment _env;

        public SvgMapController(AppDbContext db, IWebHostEnvironment env)
        {
            _db = db;
            _env = env;
        }

        [HttpGet("")]
        public async Task<IActionResult> Index()
        {
            var list = await _db.SvgMaps
                .AsNoTracking()
                .OrderByDescending(x => x.UploadedAt)
                .ToListAsync();
            return View(list);
        }

        [HttpGet("create")]
        public IActionResult Create() => View();

        [ValidateAntiForgeryToken]
        [HttpPost("create")]
        public async Task<IActionResult> Create(string name, IFormFile svgFile, string? notes, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(name))
                ModelState.AddModelError(nameof(name), "Nama wajib diisi.");
            if (svgFile == null || svgFile.Length == 0)
                ModelState.AddModelError(nameof(svgFile), "File SVG wajib diunggah.");

            var ext = Path.GetExtension(svgFile?.FileName ?? "").ToLowerInvariant();
            if (ext != ".svg")
                ModelState.AddModelError(nameof(svgFile), "Hanya menerima file .svg");

            if (!ModelState.IsValid) return View();

            // Simpan file
            var now = DateTime.UtcNow;
            var relDir = $"/uploads/svg/{now:yyyy/MM}/";
            var absDir = Path.Combine(_env.WebRootPath, relDir.TrimStart('/'));
            Directory.CreateDirectory(absDir);

            var storedName = $"{Guid.NewGuid():N}.svg";
            var absPath = Path.Combine(absDir, storedName);
            using (var fs = System.IO.File.Create(absPath))
                await svgFile.CopyToAsync(fs, ct);

            // Baca & sanitasi, lalu tulis balik (replace)
            var raw = await System.IO.File.ReadAllTextAsync(absPath, ct);
            var safe = SanitizeSvg(raw);
            await System.IO.File.WriteAllTextAsync(absPath, safe, ct);

            var map = new SvgMapHdr
            {
                Id = Guid.NewGuid(),
                Name = name.Trim(),
                StoredFileName = storedName,
                OriginalFileName = svgFile.FileName,
                UploadPath = relDir,
                UploadedAt = now,
                UploadedBy = User?.Identity?.Name,
                Notes = notes
            };
            _db.SvgMaps.Add(map);
            await _db.SaveChangesAsync(ct);

            return RedirectToAction(nameof(Preview), new { id = map.Id });
        }

        [HttpGet("{id:guid}/preview")]
        public async Task<IActionResult> Preview(Guid id)
        {
            var map = await _db.SvgMaps.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (map == null) return NotFound();
            return View(map);
        }

        // Mengirimkan konten SVG untuk di-embed inline di halaman Preview
        [HttpGet("{id:guid}/inline")]
        public async Task<IActionResult> Inline(Guid id, CancellationToken ct)
        {
            var map = await _db.SvgMaps.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
            if (map == null) return NotFound();

            var absPath = Path.Combine(_env.WebRootPath, map.UploadPath.TrimStart('/'), map.StoredFileName);
            if (!System.IO.File.Exists(absPath)) return NotFound();

            var svgText = await System.IO.File.ReadAllTextAsync(absPath, ct);
            return Content(svgText, "image/svg+xml; charset=utf-8");
        }

        // ——— Sanitizer minimal untuk keamanan dasar ———
        private static string SanitizeSvg(string raw)
        {
            // Drop elemen berbahaya & event handler on*
            var doc = XDocument.Parse(raw, LoadOptions.PreserveWhitespace);

            // Hapus <script> dan <foreignObject>
            doc.Descendants().Where(e =>
                e.Name.LocalName.Equals("script", StringComparison.OrdinalIgnoreCase) ||
                e.Name.LocalName.Equals("foreignObject", StringComparison.OrdinalIgnoreCase)
            ).Remove();

            foreach (var el in doc.Descendants())
            {
                // hapus semua atribut yang diawali "on" (onclick, onload, dll)
                foreach (var a in el.Attributes().Where(a => a.Name.LocalName.StartsWith("on", StringComparison.OrdinalIgnoreCase)).ToList())
                    a.Remove();

                // blokir href javascript:
                var href = el.Attributes().FirstOrDefault(a => a.Name.LocalName is "href" or "xlink:href");
                if (href != null && href.Value.TrimStart().StartsWith("javascript:", StringComparison.OrdinalIgnoreCase))
                    href.Remove();
            }

            return doc.ToString(SaveOptions.DisableFormatting);
        }
    }
}
