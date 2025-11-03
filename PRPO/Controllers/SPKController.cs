using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities; // MsJadwalHdr, MsJadwalDtl, SpkHdr, Rab, RabDetail
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using System.Text.Json;
using PRPO.Services;
using Microsoft.Data.SqlClient;
using PRPO.Core.Entities.ViewModel;
using static PRPO.Controllers.SPKController;
using System.Data;
using System.Globalization;

namespace PRPO.Controllers
{
    public class SPKController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IEmployeeService _employeeService;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _configuration;
        private readonly IConfiguration _config;
        private readonly IPermissionService _permissionService;



        public SPKController(AppDbContext context, IWebHostEnvironment env, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper, IConfiguration configuration, IConfiguration config, IPermissionService permissionService  )
        {
            _context = context;
            _env = env;
            _documentNumberHelper = documentNumberHelper;
            _employeeService = employeeService; // <— injeksi service
            _configuration = configuration;
            _config = config;
            _permissionService = permissionService;
        }

        private string GetNamaProyek() => User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value ?? "";
        private string GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value ?? "";
        private string GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";

        private static string? NormalizeRelativeWebPath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return null;

            var trimmed = path.Trim();

            if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
                (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            {
                return trimmed;
            }

            if (trimmed.StartsWith("~/", StringComparison.Ordinal))
                trimmed = trimmed.Substring(1);
            else if (trimmed.StartsWith("~", StringComparison.Ordinal))
                trimmed = trimmed.Substring(1);

            trimmed = trimmed.Replace('\\', '/');
            trimmed = "/" + trimmed.TrimStart('/');

            return trimmed;
        }

        #region Index SPK
        // ==== INDEX VIEW ====
        [HttpGet]
        public IActionResult Index() => View();

        // ==== INDEX DATA (AJAX) ====
        public class SpkIndexRow
        {
            public Guid Id { get; set; }
            public string? Status { get; set; }
            public string? Nomor { get; set; }
            public string? RabNomor { get; set; }
            public string? PengajuanSpk { get; set; }
            public string? JenisPekerjaan { get; set; }
            public int? Tahap { get; set; }
            public string? TglMulai { get; set; }
            public string? TglSelesai { get; set; }
            public string? SiteManagerName { get; set; }
            public string? Kontraktor { get; set; }
            public string? StatusBayar { get; set; }
            public string? DibuatOleh { get; set; }
            public string? WaktuDibuat { get; set; }
            public string? DieditOleh { get; set; }
            public string? WaktuDiedit { get; set; }

            public bool CanEdit { get; set; }
            public bool CanDelete { get; set; }
            public bool CanView { get; set; }
            public bool CanSubmit { get; set; }
            public bool Canlaporan { get; set; }
        }


        [HttpGet]
        [Produces("application/json")]
        public async Task<IActionResult> GetIndexData(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            var q = _context.SpkHdrs.AsNoTracking()
                .Where(x => x.Status != "DEL" && x.KodeProyek == GetKodeProyek());

            if (start.HasValue)
                q = q.Where(x => x.WaktuDibuat >= start.Value);
            if (end.HasValue)
                q = q.Where(x => x.WaktuDibuat < end.Value);

            if (!string.IsNullOrWhiteSpace(kategori))
            {
                var p = kategori.Trim().ToLower();
                q = q.Where(x => (x.PengajuanSpk ?? "").ToLower() == p);
            }

            // Ambil header + jadwal (StartDate/EndDate) dari MsJadwalDtl
            var listWithDates = await q
                .OrderByDescending(x => x.WaktuDibuat)
                .Select(x => new
                {
                    Hdr = x,
                    Jadwal = _context.Set<MsJadwalDtl>()
                        .AsNoTracking()
                        .Where(d => d.JadwalHdrId == x.JadwalHdrId && d.RabDetailId == x.RabDetailId)
                        .Select(d => new
                        {
                            d.StartDate,
                            d.EndDate
                        })
                        .FirstOrDefault()
                })
                .ToListAsync();

            // --- ambil semua kode DibuatOleh ---
            var employeeCodes = listWithDates
                .Select(x => x.Hdr)
                .Where(x => !string.IsNullOrWhiteSpace(x.DibuatOleh))
                .Select(x => x.DibuatOleh!)
                .Distinct()
                .ToList();

            // --- dapatkan nama karyawan ---
            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
            // misal hasilnya Dictionary<string,string> { kode => nama }

            // Map ke DTO, TglMulai/TglSelesai pakai MsJadwalDtl
            var rows = listWithDates.Select(x => new SpkIndexRow
            {
                Id = x.Hdr.Id,
                Status = x.Hdr.Status,
                Nomor = x.Hdr.Nomor,
                RabNomor = x.Hdr.RabNomor,
                PengajuanSpk = (x.Hdr.PengajuanSpk ?? "").Trim().ToLower() switch
                {
                    "unit" => "UNIT",
                    "persiapan" => "PERSIAPAN",
                    "fasilitasumum" => "FASILITAS UMUM",
                    "fasilitassosial" => "FASILITAS SOSIAL",
                    "operasional" => "OPERASIONAL",
                    _ => x.Hdr.PengajuanSpk ?? "-"
                },
                JenisPekerjaan = x.Hdr.JenisPekerjaan,
                Tahap = x.Hdr.Tahap,

                // <- perubahan di sini: ambil dari MsJadwalDtl (Jadwal.StartDate/EndDate)
                TglMulai = x.Jadwal?.StartDate.HasValue == true
                    ? x.Jadwal!.StartDate!.Value.ToString("dd-MMM-yyyy HH:mm")
                    : null,
                TglSelesai = x.Jadwal?.EndDate.HasValue == true
                    ? x.Jadwal!.EndDate!.Value.ToString("dd-MMM-yyyy HH:mm")
                    : null,

                SiteManagerName = x.Hdr.SiteManagerName,
                Kontraktor = x.Hdr.Kontraktor,
                StatusBayar = x.Hdr.StatusBayar,
                DibuatOleh = employeeNames.TryGetValue(x.Hdr.DibuatOleh ?? "", out var empName)
                    ? empName
                    : (x.Hdr.DibuatOleh ?? "-"),
                WaktuDibuat = x.Hdr.WaktuDibuat.ToString("dd-MMM-yyyy HH:mm"),
                DieditOleh = "",
                WaktuDiedit = "",
                CanEdit = string.Equals(x.Hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase),
                CanDelete = string.Equals(x.Hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase),
                CanSubmit = string.Equals(x.Hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase),
                Canlaporan = string.Equals(x.Hdr.Status, "APPR", StringComparison.OrdinalIgnoreCase),
                CanView = !string.Equals(x.Hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase)
            }).ToList();

            // Filter Status (bila user memilih)
            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                rows = rows.Where(r => (r.Status ?? "").ToLower() == s).ToList();
            }

            return Ok(new { data = rows });
        }


        [HttpPut]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendSummitData(Guid id)
        {
            try
            {
                var bop = await _context.SpkHdrs.FindAsync(id);

                if (bop == null)
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Data tidak ditemukan.",
                        type = "error"
                    });
                }

               
                if (bop.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari NEW.",
                        type = "warning"
                    });
                }

                // ----- Update status -----
                bop.Status = "SMBT";
                bop.Approval = 0;
                await _context.SaveChangesAsync();


              


                return Ok(new
                {
                    success = true,
                    message = "Status berhasil diperbarui dan data telah dikirim.",
                    type = "success"
                });
            }
            catch (Exception ex)
            {
                throw;
                
            }
        }


        [HttpPut]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(Guid id)
        {
            var bop = await _context.SpkHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (bop == null) return NotFound(new { ok = false, message = "bop tidak ditemukan." });

            var current = (bop.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "bop sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya bop berstatus NEW yang dapat dihapus." });

            bop.Status = "DEL";
            bop.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            bop.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();
            return Ok(new
            {
                success = true,
                message = "bop berhasil dihapus.",
                type = "success"
            });
        }

        // ===================== ViewModel (Create) =====================
        public class SPKCreateViewModel
        {
            // Informasi Umum
            public string? NoSpk { get; set; }

            [Required] public string PengajuanSpk { get; set; } = "unit"; // unit/persiapan/fasilitasumum/fasilitassosial/operasional
            [Required, DataType(DataType.Date)] public DateTime? TanggalSpk { get; set; }

            public Guid? JadwalId { get; set; }
            public string? KodeJadwal { get; set; }

            public string? SiteManager { get; set; }
            [Required] public string? Kontraktor { get; set; }

            [DataType(DataType.Date)] public DateTime? TanggalMulai { get; set; }
            [DataType(DataType.Date)] public DateTime? TanggalSelesai { get; set; }

            // Rincian Pekerjaan (single)
            [Required] public string? RAB { get; set; }     // nomor RAB (view)
            public Guid? RabId { get; set; }
            [Required] public string? JenisPekerjaan { get; set; } // prefer GUID RabDetailId; fallback nama
            [Required] public decimal? Kuantitas { get; set; }
            [Required] public string? Satuan { get; set; }
            public int? Tahap { get; set; }
            [Required] public decimal? HargaSatuan { get; set; }  // raw
            public decimal? TotalHarga { get; set; }

            // Upload
            public IFormFile? MappingSvg { get; set; }      // .svg only
            public IFormFile? BuktiSelesai { get; set; }    // image
            public string? BuktiKeterangan { get; set; }      
            public DateTime? BuktiUploadTime { get; set; } 
            public string? TargetUnitsJson { get; set; }

            public bool IsEditTargets { get; set; } = false;
            public List<TargetUnitSeed> ExistingTargets { get; set; } = new();

            public string? ExistingMappingUrl { get; set; }
            public List<string> ExistingBuktiUrls { get; set; } = new();

        }

        // ===================== GET: Create =====================
        [HttpGet]
        public IActionResult Create()
        {
            var vm = new SPKCreateViewModel
            {
                PengajuanSpk = "unit",
                TanggalSpk = DateTime.Today
            };
            return View(vm);
        }

        // ===================== POST: Create =====================

        private class TargetUnitRow
        {
            public string? BlockId { get; set; }
            public string? BlockText { get; set; }
            public string? UnitId { get; set; }
            public string? UnitText { get; set; }
            public decimal? Qty { get; set; }
            public string? Satuan { get; set; }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(SPKCreateViewModel model)
        {
            // ---------- Normalisasi ----------
            var isUnit = string.Equals(model.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            // Jangan bikin ModelState invalid gara-gara format tampilan
            ModelState.Remove(nameof(SPKCreateViewModel.TotalHarga));

            // Site Manager hanya wajib untuk UNIT
            if (!isUnit)
            {
                ModelState.Remove(nameof(model.SiteManager));
                model.SiteManager = null;
            }

            // ---------- Hitung ulang total harga di server ----------
            var qty = model.Kuantitas ?? 0m;
            var harga = model.HargaSatuan ?? 0m;
            model.TotalHarga = qty * harga;

            // ---------- Validasi Target Unit: WAJIB hanya untuk UNIT ----------
            List<TargetUnitRow> targetRows = new();
            if (!string.IsNullOrWhiteSpace(model.TargetUnitsJson))
            {
                try
                {
                    targetRows = System.Text.Json.JsonSerializer.Deserialize<List<TargetUnitRow>>(
                        model.TargetUnitsJson,
                        new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }
                    ) ?? new List<TargetUnitRow>();
                }
                catch
                {
                    targetRows = new List<TargetUnitRow>();
                }
            }
            if (isUnit && (targetRows == null || targetRows.Count == 0))
            {
                ModelState.AddModelError(nameof(model.TargetUnitsJson), "Target Unit wajib untuk Pengajuan SPK tipe Unit.");
            }

            if (!ModelState.IsValid)
                return View(model);

            // ---------- Upload Mapping (image/SVG) ----------
            string? mappingPath = null;
            if (model.MappingSvg != null && model.MappingSvg.Length > 0)
            {
                var allowedExts = new[] { ".svg", ".jpg", ".jpeg", ".png" };
                var allowedMimes = new[] { "image/svg+xml", "image/jpeg", "image/png" };

                var fileNameExt = Path.GetExtension(model.MappingSvg.FileName)?.ToLowerInvariant() ?? string.Empty;
                var mime = (model.MappingSvg.ContentType ?? string.Empty).ToLowerInvariant();

                var isValidType = allowedMimes.Contains(mime) || allowedExts.Contains(fileNameExt);

                if (isValidType)
                {
                    string ext = fileNameExt;
                    if (allowedMimes.Contains(mime))
                    {
                        ext = mime switch
                        {
                            "image/svg+xml" => ".svg",
                            "image/jpeg" => ".jpg",
                            "image/png" => ".png",
                            _ => fileNameExt
                        };
                    }

                    if (!allowedExts.Contains(ext))
                        ext = string.IsNullOrEmpty(fileNameExt) ? ".dat" : fileNameExt;

                    var rel = $"/uploads/spk/{Guid.NewGuid():N}{ext}";
                    var phy = Path.Combine(_env.WebRootPath, rel.TrimStart('/'));
                    Directory.CreateDirectory(Path.GetDirectoryName(phy)!);

                    using (var fs = System.IO.File.Create(phy))
                    {
                        await model.MappingSvg.CopyToAsync(fs);
                    }

                    // (Opsional) keamanan tambahan untuk SVG: tolak jika ada <script>
                    // if (ext == ".svg")
                    // {
                    //     var text = await System.IO.File.ReadAllTextAsync(phy);
                    //     if (text.Contains("<script", StringComparison.OrdinalIgnoreCase))
                    //     {
                    //         System.IO.File.Delete(phy);
                    //         ModelState.AddModelError(nameof(model.MappingSvg), "SVG mengandung <script> dan ditolak.");
                    //         return View(model);
                    //     }
                    // }

                    mappingPath = rel; // simpan RELATIVE PATH
                }
                else
                {
                    ModelState.AddModelError(nameof(model.MappingSvg), "Tipe file tidak didukung. Gunakan SVG/JPG/PNG.");
                    return View(model);
                }
            }

            // ---------- Upload Bukti (image) + waktu upload ----------
            string? buktiPath = null;
            if (model.BuktiSelesai != null && model.BuktiSelesai.Length > 0)
            {
                var okImg = (model.BuktiSelesai.ContentType?.StartsWith("image/") ?? false)
                            || new[] { ".jpg", ".jpeg", ".png", ".webp" }
                                .Contains(Path.GetExtension(model.BuktiSelesai.FileName).ToLowerInvariant());
                if (okImg)
                {
                    var ext = Path.GetExtension(model.BuktiSelesai.FileName);
                    var rel = $"/uploads/spk/{Guid.NewGuid():N}{ext}";
                    var phy = Path.Combine(_env.WebRootPath, rel.TrimStart('/'));
                    Directory.CreateDirectory(Path.GetDirectoryName(phy)!);
                    using var fs2 = System.IO.File.Create(phy);
                    await model.BuktiSelesai.CopyToAsync(fs2);
                    buktiPath = rel; // simpan RELATIVE PATH

                    // Kalau user belum klik "Simpan Bukti" (modal), fallback set sekarang (UTC)
                    if (!model.BuktiUploadTime.HasValue)
                        model.BuktiUploadTime = DateTime.UtcNow;
                }
            }

            // ---------- Ambil teks Jenis Pekerjaan (jika memungkinkan) ----------
            string? jenisPekerjaanNama = null;
            Guid? rabDetailId = null;
            if (!string.IsNullOrWhiteSpace(model.JenisPekerjaan) &&
                Guid.TryParse(model.JenisPekerjaan, out var tmpDetailId))
            {
                rabDetailId = tmpDetailId;

                // Coba ambil nama dari MsJadwalDtl (opsional; jika tidak ada, biarkan null)
                jenisPekerjaanNama = await _context.Set<MsJadwalDtl>()
                    .AsNoTracking()
                    .Where(d => d.RabDetailId == rabDetailId)
                    .Select(d => d.NamaPekerjaan)
                    .FirstOrDefaultAsync();
            }

            // ---------- Generate Nomor SPK ----------
            string documentCode = "SPK";
            string kodeDivisi = GetKodeProyek();
            var nomorSpk = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now, kodeDivisi: kodeDivisi);

            // ---------- Simpan Header ----------
            var hdr = new SpkHdr
            {
                Id = Guid.NewGuid(),
                Nomor = nomorSpk,

                PengajuanSpk = model.PengajuanSpk ?? "unit",
                TanggalSpk = model.TanggalSpk,

                JadwalHdrId = model.JadwalId,
                KodeJadwal = model.KodeJadwal,

                SiteManagerName = model.SiteManager,    // null jika non-unit
                Kontraktor = model.Kontraktor,

                TglMulai = model.TanggalMulai,
                TglSelesai = model.TanggalSelesai,
                KodeProyek = GetKodeProyek(),
                // Status awal
                Status = "NEW",
                StatusBayar = null,

                // Rincian pekerjaan (cache single-row)
                RabHdrId = model.RabId,
                RabDetailId = rabDetailId,
                RabNomor = model.RAB,
                JenisPekerjaan = jenisPekerjaanNama,   // bisa null jika tidak ditemukan
                Kuantitas = model.Kuantitas,
                Satuan = model.Satuan,
                Tahap = model.Tahap,
                HargaSatuan = model.HargaSatuan,
                TotalHarga = model.TotalHarga,

                // Files & meta
                MappingFilePath = mappingPath,
                BuktiFilePath = buktiPath,
                BuktiKeterangan = string.IsNullOrWhiteSpace(model.BuktiKeterangan) ? null : model.BuktiKeterangan.Trim(),
                BuktiUploadTime = model.BuktiUploadTime,   // UTC

                // Audit
                DibuatOleh = GetUserId(),             // method milikmu: UserId
                WaktuDibuat = DateTime.UtcNow
            };

            _context.SpkHdrs.Add(hdr);
            await _context.SaveChangesAsync();

            // ---------- Simpan Target Unit (hanya untuk UNIT) ----------
            if (isUnit && targetRows != null && targetRows.Count > 0)
            {
                var dets = new List<TrSpkDtl>(targetRows.Count);
                foreach (var r in targetRows)
                {
                    Guid? blkId = Guid.TryParse(r.BlockId, out var _b) ? _b : (Guid?)null;
                    Guid? untId = Guid.TryParse(r.UnitId, out var _u) ? _u : (Guid?)null;

                    dets.Add(new TrSpkDtl
                    {
                        Id = Guid.NewGuid(),
                        SpkHdrId = hdr.Id,

                        BlockLookupId = blkId,
                        UnitLookupId = untId,

                        BlockText = r.BlockText,
                        UnitText = r.UnitText,

                        Kuantitas = r.Qty ?? model.Kuantitas,   // fallback pakai qty header
                        Satuan = r.Satuan ?? model.Satuan,

                        DibuatOleh = GetUserId(),
                        WaktuDibuat = DateTime.UtcNow
                    });
                }

                if (dets.Count > 0)
                {
                    _context.TrSpkDtls.AddRange(dets);
                    await _context.SaveChangesAsync();
                }
            }

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data SPK berhasil disimpan.");
            return RedirectToAction(nameof(Index));
        }


        // ===================== Helpers =====================
        private async Task<string> GenerateNoSpkAsync()
        {
            var today = DateTime.UtcNow.ToString("yyyyMMdd");
            var prefix = $"SPK-{today}-";
            var last = await _context.SpkHdrs
                .AsNoTracking()
                .Where(x => x.Nomor.StartsWith(prefix))
                .OrderByDescending(x => x.Nomor)
                .Select(x => x.Nomor)
                .FirstOrDefaultAsync();

            var nextSeq = 1;
            if (!string.IsNullOrEmpty(last))
            {
                var m = Regex.Match(last, @"-(\d{4})$");
                if (m.Success && int.TryParse(m.Groups[1].Value, out var seq))
                    nextSeq = seq + 1;
            }
            return $"{prefix}{nextSeq:0004}";
        }

        private static readonly string[] SvgExt = new[] { ".svg" };
        private static readonly string[] SvgTypes = new[] { "image/svg+xml" };
        private static readonly string[] ImgExt = new[] { ".jpg", ".jpeg", ".png", ".webp" };
        private static readonly string[] ImgTypes = new[] { "image/jpeg", "image/png", "image/webp" };

        private async Task<string?> SaveMappingSvgAsync(Guid spkId, IFormFile file, string baseDir)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!SvgExt.Contains(ext) || !SvgTypes.Contains(file.ContentType))
            {
                ModelState.AddModelError(nameof(SPKCreateViewModel.MappingSvg), "File mapping harus SVG.");
                return null;
            }
            if (file.Length > 5 * 1024 * 1024)
            {
                ModelState.AddModelError(nameof(SPKCreateViewModel.MappingSvg), "Ukuran SVG maks. 5 MB.");
                return null;
            }

            var safeName = "mapping.svg";
            var full = Path.Combine(baseDir, safeName);
            using (var fs = System.IO.File.Create(full))
                await file.CopyToAsync(fs);

            return $"/uploads/spk/{spkId}/{safeName}";
        }

        private async Task<string?> SaveBuktiImageAsync(Guid spkId, IFormFile file, string baseDir)
        {
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (!ImgExt.Contains(ext) || !ImgTypes.Contains(file.ContentType))
            {
                ModelState.AddModelError(nameof(SPKCreateViewModel.BuktiSelesai), "Bukti harus gambar (jpg/png/webp).");
                return null;
            }
            if (file.Length > 10 * 1024 * 1024)
            {
                ModelState.AddModelError(nameof(SPKCreateViewModel.BuktiSelesai), "Ukuran gambar maks. 10 MB.");
                return null;
            }

            var safeName = "bukti" + ext;
            var full = Path.Combine(baseDir, safeName);
            using (var fs = System.IO.File.Create(full))
                await file.CopyToAsync(fs);

            return $"/uploads/spk/{spkId}/{safeName}";
        }

        // ===================== APIs: Lookup =====================
        public class JadwalLookupDto
        {
            public Guid Id { get; set; }
            public string Kode { get; set; } = "";
            public string? Deskripsi { get; set; }
            public string? SiteManager { get; set; }
            public DateTime? TanggalMulai { get; set; }
            public DateTime? TanggalSelesai { get; set; }
            public int? Tahap { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> GetJadwalLookup(string? q = null, int take = 200)
        {
            var namaProyek = GetNamaProyek();

            var query = _context.MsJadwalHdrs.AsNoTracking();
            if (!string.IsNullOrEmpty(namaProyek))
                query = query.Where(x => x.NamaProyek == namaProyek);

            if (!string.IsNullOrEmpty(q))
            {
                query = query.Where(x =>
                    x.NomorJadwal.Contains(q) ||
                    (x.SiteManagerName ?? "").Contains(q) ||
                    (x.UraianGlobal ?? "").Contains(q)
                );
            }

            var data = await query
                .OrderByDescending(x => x.TglMulai)
                .Select(x => new JadwalLookupDto
                {
                    Id = x.Id,
                    Kode = x.NomorJadwal,
                    Deskripsi = x.UraianGlobal,
                    SiteManager = x.SiteManagerName,
                    TanggalMulai = x.TglMulai,
                    TanggalSelesai = x.TglSelesai,
                    Tahap = x.Tahap
                })
                .Take(take)
                .ToListAsync();

            return Ok(new { data });
        }

        public class RabPickDto
        {
            public Guid RabId { get; set; }
            public string? Nomor { get; set; }
            public int? Tahap { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> GetRabsByJadwal(Guid jadwalHdrId)
        {
            if (jadwalHdrId == Guid.Empty) return BadRequest(new { message = "jadwalHdrId invalid" });

            var rabIds = await _context.Set<MsJadwalDtl>()
                .AsNoTracking()
                .Where(d => d.JadwalHdrId == jadwalHdrId && d.NoRabId != null)
                .Select(d => d.NoRabId!.Value)
                .Distinct()
                .ToListAsync();

            if (rabIds.Count == 0)
                return Ok(new { data = Array.Empty<RabPickDto>() });

            // Join ke tabel Rab → ambil Nomor (NoRAB) & Tahap
            Dictionary<Guid, (string? Nomor, int? Tahap)> headerDict;
            try
            {
                headerDict = await _context.Rabs
                    .AsNoTracking()
                    .Where(r => rabIds.Contains(r.Id))
                    .Select(r => new { r.Id, Nomor = (string?)r.NoRAB, Tahap = (int?)r.Tahap })
                    .ToDictionaryAsync(x => x.Id, x => (x.Nomor, x.Tahap));
            }
            catch { headerDict = new(); }

            var list = rabIds
                .Select(id =>
                {
                    if (headerDict.TryGetValue(id, out var hdr))
                        return new RabPickDto { RabId = id, Nomor = hdr.Nomor, Tahap = hdr.Tahap };
                    return new RabPickDto { RabId = id, Nomor = id.ToString(), Tahap = null };
                })
                .OrderBy(x => x.Nomor)
                .ToList();

            return Ok(new { data = list });
        }

        public class RabDetailDto
        {
            public Guid DetailId { get; set; }
            public string? NamaPekerjaan { get; set; }
            public decimal? Volume { get; set; }
            public string? Satuan { get; set; }
            public decimal? HargaSatuan { get; set; }
        }

        [HttpGet]
        public async Task<IActionResult> GetRabDetails(Guid rabId, string? jenisSpk = null)
        {
            if (rabId == Guid.Empty) return BadRequest(new { message = "rabId invalid" });

            try
            {
                var rows = await _context.RabDetails
                    .Include(d => d.UraianPekerjaan)
                    .Where(d => d.Rabhdrid == rabId
                                && (string.IsNullOrEmpty(jenisSpk) || d.Jenis == "SPK"))
                    .Select(d => new RabDetailDto
                    {
                        DetailId = d.Id,
                        NamaPekerjaan = d.UraianPekerjaan.NamaPekerjaan,
                        Volume = d.Volume,
                        Satuan = d.Satuan,
                        HargaSatuan = d.Harga_Satuan
                    })
                    .ToListAsync();

                return Ok(new { data = rows });
            }
            catch
            {
                // fallback minimal dari MsJadwalDtl (tanpa harga)
                var approx = await _context.MsJadwalDtls
                    .Where(x => x.NoRabId == rabId)
                    .Select(x => new RabDetailDto
                    {
                        DetailId = x.RabDetailId ?? x.Id,
                        NamaPekerjaan = x.NamaPekerjaan,
                        Volume = null,
                        Satuan = null,
                        HargaSatuan = null
                    })
                    .ToListAsync();

                return Ok(new { data = approx });
            }
        }

        public class LookupOptionDto
        {
            public Guid Id { get; set; }
            public string Text { get; set; } = "";
            public string KodeLookup { get; set; } = "";
        }

        // GET /SPK/GetLookupOptions?tipe=block|unit
        [HttpGet]
        public async Task<IActionResult> GetLookupOptions(string tipe)
        {
            if (string.IsNullOrWhiteSpace(tipe)) return BadRequest(new { message = "tipe wajib." });

            string kode = tipe.ToLower() == "block" ? "SPKBK"
                        : tipe.ToLower() == "unit" ? "SPKUT"
                        : null!;
            if (kode == null) return BadRequest(new { message = "tipe tidak dikenal." });

            var kodeProyek = GetKodeProyek();

            var data = await _context.LookupDetails
                .AsNoTracking()
                .Where(x => x.Kode == kode
                            && x.IsActive == true
                            && (x.NilaiLookup == kodeProyek)) // filter per proyek
                .OrderBy(x => x.NoUrut)
                .ThenBy(x => x.DisplayLookup)
                .Select(x => new LookupOptionDto
                {
                    Id = x.Id,
                    Text = x.DisplayLookup,
                    KodeLookup = x.KodeLookup
                })
                .ToListAsync();

            return Ok(new { data });
        }

        public class AddLookupRequest
        {
            public string? Tipe { get; set; } // "block" | "unit"
            public string? Nama { get; set; } // display text
        }

        // POST /SPK/AddLookupDetail
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddLookupDetail([FromBody] AddLookupRequest req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.Tipe) || string.IsNullOrWhiteSpace(req.Nama))
                return BadRequest(new { message = "Input tidak lengkap." });

            string kode = req.Tipe!.ToLower() == "block" ? "SPKBK"
                        : req.Tipe!.ToLower() == "unit" ? "SPKUT"
                        : null!;
            if (kode == null) return BadRequest(new { message = "Tipe tidak dikenal." });

            var kodeProyek = GetKodeProyek();

            // ambil max KodeLookup (numeric) per Kode & Proyek
            var lastKodeLookup = await _context.LookupDetails
                .AsNoTracking()
                .Where(x => x.Kode == kode && x.NilaiLookup == kodeProyek)
                .Select(x => x.KodeLookup)
                .ToListAsync();

            int maxNum = 0;
            foreach (var s in lastKodeLookup)
                if (int.TryParse(s, out var n) && n > maxNum) maxNum = n;

            var nextKodeLookup = (maxNum + 1).ToString();

            short? noUrut = (short?)((maxNum + 1) <= short.MaxValue ? (maxNum + 1) : (short)short.MaxValue);

            var entity = new LookupDetail
            {
                Id = Guid.NewGuid(),
                Kode = kode,
                KodeLookup = nextKodeLookup,
                NoUrut = noUrut,
                NilaiLookup = kodeProyek,
                NilaiLookup2 = null,
                NilaiLookup3 = null,
                NilaiLookup4 = null,
                DisplayLookup = req.Nama!,
                IsActive = true
            };

            _context.Add(entity);
            await _context.SaveChangesAsync();

            return Ok(new
            {
                message = "Berhasil ditambahkan.",
                data = new LookupOptionDto
                {
                    Id = entity.Id,
                    Text = entity.DisplayLookup,
                    KodeLookup = entity.KodeLookup
                }
            });
        }




        #endregion

        #region Edit
        // Seed ke JS agar tabel Target terisi awal
        public class TargetUnitSeed
        {
            public string? BlockId { get; set; }
            public string? BlockText { get; set; }
            public string? UnitId { get; set; }
            public string? UnitText { get; set; }
            public decimal? Qty { get; set; }
            public string? Satuan { get; set; }
        }

        // GET: EditTargets (id)
        [HttpGet]
        public async Task<IActionResult> Edit(Guid id)
        {
            var hdr = await _context.SpkHdrs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id && x.KodeProyek == GetKodeProyek());
            if (hdr == null) return NotFound();

            var isPengajuanUnit = string.Equals(hdr.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            var dets = isPengajuanUnit
                ? await _context.TrSpkDtls
                    .AsNoTracking()
                    .Where(d => d.SpkHdrId == id)
                    .OrderBy(d => d.BlockText)
                    .ThenBy(d => d.UnitText)
                    .Select(d => new TargetUnitSeed {
                        BlockId = d.BlockLookupId != null ? d.BlockLookupId.ToString() : null,
                        BlockText = d.BlockText,
                        UnitId = d.UnitLookupId != null ? d.UnitLookupId.ToString() : null,
                        UnitText = d.UnitText,
                        Qty = d.Kuantitas,
                        Satuan = d.Satuan
                    }).ToListAsync()
                : new List<TargetUnitSeed>();

            var vm = new SPKCreateViewModel
            {
                NoSpk = hdr.Nomor,
                PengajuanSpk = hdr.PengajuanSpk ?? "unit",
                TanggalSpk = hdr.TanggalSpk,
                JadwalId = hdr.JadwalHdrId,
                KodeJadwal = hdr.KodeJadwal,
                SiteManager = hdr.SiteManagerName,
                Kontraktor = hdr.Kontraktor,
                TanggalMulai = hdr.TglMulai,
                TanggalSelesai = hdr.TglSelesai,
                RAB = hdr.RabNomor,
                RabId = hdr.RabHdrId,
                JenisPekerjaan = hdr.JenisPekerjaan,
                Kuantitas = hdr.Kuantitas.HasValue ? (int)Math.Truncate(hdr.Kuantitas.Value) : 0,
                Satuan = hdr.Satuan,
                Tahap = hdr.Tahap,
                HargaSatuan = hdr.HargaSatuan,
                TotalHarga = hdr.TotalHarga,

                // flag edit + seed target
                IsEditTargets = true,
                ExistingTargets = dets
            };

            vm.ExistingMappingUrl = NormalizeRelativeWebPath(hdr.MappingFilePath);

            void AppendExistingBukti(string? rawPath)
            {
                var normalized = NormalizeRelativeWebPath(rawPath);
                if (string.IsNullOrWhiteSpace(normalized))
                    return;

                if (vm.ExistingBuktiUrls.Any(x => string.Equals(x, normalized, StringComparison.OrdinalIgnoreCase)))
                    return;

                vm.ExistingBuktiUrls.Add(normalized);
            }

            if (!string.IsNullOrWhiteSpace(hdr.BuktiFilePath))
            {
                var parts = hdr.BuktiFilePath
                    .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length <= 1)
                {
                    AppendExistingBukti(hdr.BuktiFilePath);
                }
                else
                {
                    foreach (var part in parts)
                        AppendExistingBukti(part.Trim());
                }
            }

            // ------- Ambil file existing untuk preview (opsional) -------
            var projectRoot = Directory.GetCurrentDirectory();
            var wwwRoot = Path.Combine(projectRoot, "wwwroot");
            var basePath = Path.Combine(wwwRoot, "uploads", "spk", id.ToString());
            if (Directory.Exists(basePath))
            {
                // mapping.* (ambil 1 file pertama yg cocok)
                var mapping = Directory.EnumerateFiles(basePath, "mapping.*", SearchOption.TopDirectoryOnly)
                                       .FirstOrDefault();
                if (!string.IsNullOrEmpty(mapping))
                {
                    var rel = Path.GetRelativePath(wwwRoot, mapping).Replace('\\', '/');
                    var normalized = NormalizeRelativeWebPath(rel);
                    if (!string.IsNullOrEmpty(normalized))
                        vm.ExistingMappingUrl = normalized;
                }

                // bukti-*.* 
                var buktis = Directory.EnumerateFiles(basePath, "bukti-*.*", SearchOption.TopDirectoryOnly)
                                      .OrderBy(f => f)
                                      .ToList();
                foreach (var f in buktis)
                {
                    var rel = Path.GetRelativePath(wwwRoot, f).Replace('\\', '/');
                    AppendExistingBukti(rel);
                }
            }
            // ------------------------------------------------------------

            ViewBag.SpkHdrId = hdr.Id;
            return View(vm);
        }

        // POST: EditTargets (hanya ubah Target Unit)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(
     Guid id,
     string? targetUnitsJson,
     string? Kontraktor,
     IFormFile? MappingFile,
     List<IFormFile>? BuktiSelesaiFiles)
        {
            bool HasTargetPayload(string? json)
            {
                if (string.IsNullOrWhiteSpace(json))
                    return false;

                try
                {
                    using var doc = JsonDocument.Parse(json);
                    return doc.RootElement.ValueKind switch
                    {
                        JsonValueKind.Array => doc.RootElement.GetArrayLength() > 0,
                        JsonValueKind.Null => false,
                        JsonValueKind.Undefined => false,
                        _ => true
                    };
                }
                catch
                {
                    return true;
                }
            }

            var hdr = await _context.SpkHdrs
                .FirstOrDefaultAsync(x => x.Id == id && x.KodeProyek == GetKodeProyek());
            if (hdr == null)
                return NotFound(new { ok = false, message = "SPK tidak ditemukan." });

            var isPengajuanUnit = string.Equals(hdr.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            // Deserialize targetUnitsJson (sama seperti kodenya)
            List<TargetUnitRow> rows = new();
            if (isPengajuanUnit)
            {
                try
                {
                    if (!string.IsNullOrWhiteSpace(targetUnitsJson))
                    {
                        rows = System.Text.Json.JsonSerializer.Deserialize<List<TargetUnitRow>>(
                            targetUnitsJson,
                            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }
                        ) ?? new List<TargetUnitRow>();
                    }
                }
                catch
                {
                    return Ok(new { success = false, type = "error", message = "Format Target Unit tidak valid." });
                }
            }
            else if (HasTargetPayload(targetUnitsJson))
            {
                return Ok(new { success = false, type = "warning", message = "Pengajuan SPK ini bukan Unit sehingga tidak memiliki Target Unit." });
            }

            var strategy = _context.Database.CreateExecutionStrategy();

            try
            {
                await strategy.ExecuteAsync(async () =>
                {
                    await using var trx = await _context.Database.BeginTransactionAsync();

                    // ====== 1) Update Kontraktor ======
                    hdr.Kontraktor = Kontraktor; // boleh null/empty sesuai kebutuhan validasi
                    hdr.DieditOleh = GetUserId();
                    hdr.DieditTanggal = DateTime.UtcNow;

                    // ====== 2) Replace detail target (kode kamu yang sudah ada) ======
                    if (isPengajuanUnit)
                    {
                        var old = await _context.TrSpkDtls.Where(d => d.SpkHdrId == id).ToListAsync();
                        if (old.Count > 0) _context.TrSpkDtls.RemoveRange(old);

                        if (rows.Count > 0)
                        {
                            var dets = new List<TrSpkDtl>(rows.Count);
                            foreach (var r in rows)
                            {
                                Guid? blkId = Guid.TryParse(r.BlockId, out var _b) ? _b : (Guid?)null;
                                Guid? untId = Guid.TryParse(r.UnitId, out var _u) ? _u : (Guid?)null;

                                dets.Add(new TrSpkDtl
                                {
                                    Id = Guid.NewGuid(),
                                    SpkHdrId = id,
                                    BlockLookupId = blkId,
                                    UnitLookupId = untId,
                                    BlockText = r.BlockText,
                                    UnitText = r.UnitText,
                                    Kuantitas = r.Qty ?? hdr.Kuantitas,
                                    Satuan = r.Satuan ?? hdr.Satuan,
                                    DibuatOleh = GetUserId(),
                                    WaktuDibuat = DateTime.UtcNow
                                });
                            }
                            await _context.TrSpkDtls.AddRangeAsync(dets);
                        }
                    }

                    await _context.SaveChangesAsync();

                    // ====== 3) Simpan FILES ke folder ======
                    // (kalau sudah ada storage service sendiri / FileAttachment table, pindahkan logika ini ke sana)
                    var webroot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                    var baseDir = Path.Combine(webroot, "uploads", "spk", id.ToString());
                    Directory.CreateDirectory(baseDir);

                    // ---- MappingFile (single). Simpan dengan nama "mapping.ext"
                    if (MappingFile != null && MappingFile.Length > 0)
                    {
                        var ext = Path.GetExtension(MappingFile.FileName); // .svg/.png/.jpg
                        var saveName = "mapping" + ext.ToLowerInvariant();
                        var savePath = Path.Combine(baseDir, saveName);

                        // Hapus mapping lama biar 1 file saja
                        foreach (var f in Directory.EnumerateFiles(baseDir, "mapping.*"))
                            System.IO.File.Delete(f);

                        await using (var fs = new FileStream(savePath, FileMode.Create, FileAccess.Write))
                        {
                            await MappingFile.CopyToAsync(fs);
                        }

                        // OPTIONAL: Jika kamu ingin auto-convert SVG ke PNG di server agar loading cepat di halaman2 lain:
                        // if (ext.Equals(".svg", StringComparison.OrdinalIgnoreCase)) { RasterizeSvgToPng(savePath, Path.Combine(baseDir, "mapping.png")); }
                        // Kamu bisa pakai library seperti Svg.Skia / ImageSharp.Svg (jika tersedia di proyek).
                    }

                    // ---- BuktiSelesaiFiles (multiple). Simpan dengan prefix "bukti-yyyymmddhhmmss-idx.ext"
                    if (BuktiSelesaiFiles != null && BuktiSelesaiFiles.Count > 0)
                    {
                        var ts = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                        int idx = 0;
                        foreach (var f in BuktiSelesaiFiles.Where(x => x?.Length > 0))
                        {
                            var ext = Path.GetExtension(f.FileName);
                            var name = $"bukti-{ts}-{idx++}{ext.ToLowerInvariant()}";
                            var path = Path.Combine(baseDir, name);
                            await using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
                            await f.CopyToAsync(fs);
                        }
                    }

                    await trx.CommitAsync();
                });

                var successMessage = isPengajuanUnit
                    ? "Target Unit dan dokumen berhasil diperbarui."
                    : "Dokumen berhasil diperbarui.";
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", successMessage);
                return RedirectToAction(nameof(Index));
            }
            catch
            {
                return Ok(new { success = false, type = "error", message = "Gagal menyimpan perubahan." });
            }
        }
        #endregion

        #region detail
        // ====== VIEWMODEL DETAIL ======
        public class SpkDetailViewModel
        {
            public Guid Id { get; set; }
            public string? Nomor { get; set; }
            public string? PengajuanSpk { get; set; }      // unit/persiapan/...
            public string? PengajuanSpkLabel { get; set; } // "Unit", "Persiapan", ...
            public string? TanggalSpkStr { get; set; }

            // Jadwal
            public string? NomorJadwal { get; set; }

            // Informasi Umum
            public string? SiteManagerName { get; set; }
            public string? Kontraktor { get; set; }
            public string? Skema { get; set; }             // dari MsJadwalHdr.SkemaPembayaran (opsional)
            public string? UraianPekerjaan { get; set; }   // dari MsJadwalHdr.UraianGlobal (opsional)
            public string? ItemPekerjaan { get; set; }     // dari SpkHdr.JenisPekerjaan (cache)

            public string? TglMulaiStr { get; set; }
            public string? TglSelesaiStr { get; set; }

            // RAB & Rincian Pekerjaan (cache dari SpkHdr)
            public string? NoRab { get; set; }
            public string? TipeRab { get; set; }           // pakai kategori jadwal atau pengajuan
            public int? Tahap { get; set; }
            public string? JenisPekerjaan { get; set; }
            public decimal? Kuantitas { get; set; }
            public string? Satuan { get; set; }
            public decimal? HargaSatuan { get; set; }
            public decimal? TotalHarga { get; set; }

            // File
            public string? MappingPath { get; set; }       // svg (view)
            public string? BuktiPath { get; set; }         // image (download)
            public string? TerminName { get; set; }        // Nama termin header untuk mode unit
            // Audit
            public string? DibuatOleh { get; set; }
            public string? DibuatOlehName { get; set; } 
            public string? WaktuDibuatStr { get; set; } 
            public string? AlasanDitolak { get; set; }
            public string? waktuapprove { get; set; }
            public string? waktudecline { get; set; }


            public List<TerminColVm> TerminColumns { get; set; } = new();

            // Target Unit (untuk Pengajuan = unit)
            public int TerminCount { get; set; } = 0;
            public List<TrSpkDtl> TargetUnits { get; set; } = new();
            public List<SpkDailyListVM> DailyReports { get; set; } = new();
            public HashSet<Guid> ReportedTerminIds { get; set; } = new(); // <- NEW


        }

        // ====== HELPERS WIB & FORMAT (tanpa CultureInfo) ======
        private static TimeZoneInfo? _tzJakarta;
        private static TimeZoneInfo GetJakartaTz()
        {
            if (_tzJakarta != null) return _tzJakarta;
            try { _tzJakarta = TimeZoneInfo.FindSystemTimeZoneById("Asia/Jakarta"); }
            catch { _tzJakarta = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time"); }
            return _tzJakarta!;
        }
        private static DateTime ConvertUtcToWib(DateTime utc)
        {
            var tz = GetJakartaTz();
            var u = utc.Kind == DateTimeKind.Utc ? utc : DateTime.SpecifyKind(utc, DateTimeKind.Utc);
            return TimeZoneInfo.ConvertTimeFromUtc(u, tz);
        }
        private static readonly string[] AbbrMonths = { "Jan", "Feb", "Mar", "Apr", "Mei", "Jun", "Jul", "Agu", "Sept", "Okt", "Nov", "Des" };
        private static string? FormatDisplay(DateTime? dt, bool inputIsUtc)
        {
            if (!dt.HasValue) return null;
            var d = inputIsUtc ? ConvertUtcToWib(dt.Value) : dt.Value;
            var mon = AbbrMonths[d.Month - 1];
            return $"{d:dd}-{mon}-{d:yyyy} {d:HH}:{d:mm}"; // dd-MMM-yyyy HH:mm, Sept khusus
        }
        private static string LabelPengajuan(string? key) => (key ?? "").ToLower() switch
        {
            "unit" => "Unit",
            "persiapan" => "Persiapan",
            "fasilitasumum" => "Fasilitas Umum",
            "fasilitassosial" => "Fasilitas Sosial",
            "operasional" => "Operasional",
            _ => key ?? ""
        };
        public class TerminColVm
        {
            public Guid Id { get; set; }
            public string NoTermin { get; set; } = "";
            public int PersenTermin { get; set; }
        }
        private static int NumKey(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return int.MaxValue;
            var digits = new string(s.Where(char.IsDigit).ToArray());
            return int.TryParse(digits, out var n) ? n : int.MaxValue;
        }
        public class SpkDailyListVM
        {
            public Guid Id { get; set; }
            public DateTime ReportDate { get; set; }
            public string? Weather { get; set; }
            public string? Kontraktor { get; set; }
        }

        public class SpkDailyDetailRowVM
        {
            public int No { get; set; }
            public string ItemPekerjaan { get; set; } = "-";
            public string Kategori { get; set; } = "-";
            public int? UnitTotal { get; set; }
            public int? UnitDone { get; set; }
            public int? UnitSisa => (UnitTotal ?? 0) - (UnitDone ?? 0);
            public string InputProgress { get; set; } = "-"; // e.g. "5/10 (50%)" atau "2/8 (25%)"
            public decimal? BobotPekerjaan { get; set; } // dari WeightPct
        }

        // ====== DETAILS ======
        [HttpGet]
        public async Task<IActionResult> Details(Guid id)
        {
            var hdr = await _context.SpkHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();

            MsJadwalHdr? jadwal = null;
            string? tipeRab = null;
            string? skema = null;
            string? uraian = null;

            if (hdr.JadwalHdrId.HasValue)
            {
                jadwal = await _context.Set<MsJadwalHdr>()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == hdr.JadwalHdrId.Value);

                if (jadwal != null)
                {
                    skema = jadwal.SkemaPembayaran;
                    uraian = jadwal.UraianGlobal;
                    tipeRab = jadwal.Kategori ?? LabelPengajuan(hdr.PengajuanSpk);
                }
            }

            // === Ambil kolom termin dinamis dari MsTerminDtl ===
            var terminCols = new List<TerminColVm>();
            string? terminHeaderName = null;
            if (hdr.JadwalHdrId.HasValue)
            {
                
                var chosenTerminHdrId = await _context.Set<MsJadwalDtl>()
                    .AsNoTracking()
                    .Where(d => d.JadwalHdrId == hdr.JadwalHdrId.Value && d.TerminId != null)
                    .OrderBy(d => d.TermIndex)
                    .Select(d => d.TerminId!.Value)
                    .FirstOrDefaultAsync();

                if (chosenTerminHdrId != Guid.Empty)
                {
                    terminHeaderName = await _context.Set<MsTerminHdr>()
                        .AsNoTracking()
                        .Where(t => t.Id == chosenTerminHdrId)
                        .Select(t => t.NamaTermin)
                        .FirstOrDefaultAsync();

                    var dtls = await _context.Set<MsTerminDtl>()
                        .AsNoTracking()
                        .Where(t => t.IdTerminHdr == chosenTerminHdrId)
                        .ToListAsync();

                    

                    terminCols = dtls
                        .OrderBy(t => NumKey(t.NoTermin))
                        .ThenBy(t => t.NoTermin)
                        .Select(t => new TerminColVm
                        {
                            Id = t.Id,
                            NoTermin = t.NoTermin,
                            PersenTermin = t.PersenTermin
                        })
                        .ToList();
                }
            }

            // fallback jika tidak ada data termin
            int terminCount = terminCols.Count > 0 ? terminCols.Count : 3;

            // Target Unit
            var targetUnits = await _context.Set<TrSpkDtl>()
                .AsNoTracking()
                .Where(d => d.SpkHdrId == hdr.Id)
                .OrderBy(d => d.BlockText).ThenBy(d => d.UnitText)
                .ToListAsync();

            var strdtemdt = await _context.Set<MsJadwalDtl>()
      .AsNoTracking()
      .Where(d => d.JadwalHdrId == hdr.JadwalHdrId && d.RabDetailId == hdr.RabDetailId)
      .Select(d => new
      {
          d.StartDate,
          d.EndDate
      })
      .FirstOrDefaultAsync();



            var vm = new SpkDetailViewModel
            {
                Id = hdr.Id,
                Nomor = hdr.Nomor,
                PengajuanSpk = hdr.PengajuanSpk,
                PengajuanSpkLabel = LabelPengajuan(hdr.PengajuanSpk),

                TanggalSpkStr = hdr.TanggalSpk?.ToString("dd MMM yyyy"),
                NomorJadwal = hdr.KodeJadwal ?? jadwal?.NomorJadwal,
                SiteManagerName = hdr.SiteManagerName,
                Kontraktor = hdr.Kontraktor,
                Skema = skema,
                UraianPekerjaan = uraian,
                ItemPekerjaan = hdr.JenisPekerjaan,             

                TglMulaiStr = strdtemdt.StartDate?.ToString("dd MMM yyyy"),
                TglSelesaiStr = strdtemdt.EndDate?.ToString("dd MMM yyyy"),

                NoRab = hdr.RabNomor,
                TipeRab = tipeRab,
                Tahap = hdr.Tahap,
                JenisPekerjaan = hdr.JenisPekerjaan,              
                Kuantitas = hdr.Kuantitas,
                Satuan = hdr.Satuan,
                HargaSatuan = hdr.HargaSatuan,
                TotalHarga = hdr.TotalHarga,

                MappingPath = hdr.MappingFilePath,
                BuktiPath = hdr.BuktiFilePath,
                TerminName = terminHeaderName,
                AlasanDitolak = string.IsNullOrWhiteSpace(hdr.KeteranganReject) ? "-" : hdr.KeteranganReject,
                waktuapprove = FormatDisplay(hdr.WaktuApproval, true) ?? "-",
                waktudecline = FormatDisplay(hdr.WaktuReject, true) ?? "-",
                DibuatOleh = hdr.DibuatOleh,
                DibuatOlehName = hdr.DibuatOleh,  
                
                WaktuDibuatStr = FormatDisplay(hdr.WaktuDibuat, true), 

                TerminColumns = terminCols,
                TerminCount = terminCount,
                TargetUnits = targetUnits
            };

            vm.DailyReports = await _context.Set<SpkDailyReport>()
    .AsNoTracking()
    .Where(r => r.SpkHdrId == hdr.Id)
    .OrderByDescending(r => r.ReportDate)
    .Select(r => new SpkDailyListVM
    {
        Id = r.Id,
        ReportDate = r.ReportDate,
        Weather = r.Weather,
        Kontraktor = hdr.Kontraktor
    })
    .ToListAsync();

            var reportedTerminIds = await _context.Set<SpkDailyReport>()
          .AsNoTracking()
          .Where(r => r.SpkHdrId == hdr.Id && r.TerminDtlId != null)
          .Select(r => r.TerminDtlId!.Value)
          .Distinct()
          .ToListAsync();

            vm.ReportedTerminIds = reportedTerminIds.ToHashSet();

            return View(vm);
        }


        [HttpGet]
        public async Task<IActionResult> DailyReportDetail(Guid spkHdrId, DateTime date)
        {
            var hdr = await _context.SpkHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == spkHdrId);
            if (hdr == null) return PartialView("_SpkDailyReportDetail", new List<SpkDailyDetailRowVM>());

            // Ambil semua SpkDailyReport di tanggal tsb (kalau 1, ya satu)
            var rows = await _context.Set<SpkDailyReport>()
                .AsNoTracking()
                .Where(r => r.SpkHdrId == spkHdrId && r.ReportDate == date.Date)
                .OrderBy(r => r.CreatedAtUtc)
                .ToListAsync();

            var result = new List<SpkDailyDetailRowVM>();
            int i = 0;
            foreach (var r in rows)
            {
                // tentukan progress berdasarkan mode unit / qty
                string inputProgress;
                if (r.IsUnit)
                {
                    var tot = r.UnitTotal ?? 0;
                    var done = r.UnitDone ?? 0;
                    var pct = tot > 0 ? (done * 100.0m / tot) : 0m;
                    inputProgress = $"{done}/{tot} ({pct:0.#}%)";
                }
                else
                {
                    var tot = r.QtyTotal ?? 0m;
                    var done = r.QtyDone ?? 0m;
                    var pct = tot > 0 ? (done * 100.0m / tot) : 0m;
                    inputProgress = $"{done:0.##}/{tot:0.##} ({pct:0.#}%)";
                }

                result.Add(new SpkDailyDetailRowVM
                {
                    No = ++i,
                    ItemPekerjaan = hdr.JenisPekerjaan ?? "-",
                    Kategori = (hdr.PengajuanSpk ?? hdr.JenisPekerjaan ?? "-"),
                    UnitTotal = r.IsUnit ? r.UnitTotal : null,
                    UnitDone = r.IsUnit ? r.UnitDone : null,
                    InputProgress = inputProgress,
                    BobotPekerjaan = r.WeightPct
                });
            }

            return PartialView("_SpkDailyReportDetail", result);
        }


        #endregion

        #region Approval

        public IActionResult Approval() => View();

        [HttpGet]
        [Produces("application/json")]
        public async Task<IActionResult> GetapprovalIndexData(
     DateTime? start, DateTime? end,
     string? kategori, string? status,
     string? kodeproyek)
        {
            var q = _context.SpkHdrs.AsNoTracking();

            if (start.HasValue)
                q = q.Where(x => x.WaktuDibuat >= start.Value);

            if (end.HasValue)
                q = q.Where(x => x.WaktuDibuat < end.Value);

            if (!string.IsNullOrWhiteSpace(kategori))
            {
                var p = kategori.Trim().ToLower();
                q = q.Where(x => (x.PengajuanSpk ?? "").ToLower() == p);
            }

            // ===== Filter KodeProyek Default =====
            var kodeProyekAktif = User.FindFirst("KodeProyek")?.Value;
            if (!string.IsNullOrWhiteSpace(kodeproyek))
            {
                var kp = kodeproyek.Trim().ToLower();
                q = q.Where(x => (x.KodeProyek ?? "").ToLower() == kp);
            }
            else if (!string.IsNullOrWhiteSpace(kodeProyekAktif))
            {
                var kp = kodeProyekAktif.Trim().ToLower();
                q = q.Where(x => (x.KodeProyek ?? "").ToLower() == kp);
            }

            // ===== Default Status = SMBT kalau tidak dikirim =====
            if (string.IsNullOrWhiteSpace(status))
            {
                q = q.Where(x => x.Status != null && x.Status.ToLower() == "smbt");
            }

            var listEntity = await q
                .OrderByDescending(x => x.WaktuDibuat)
                .ToListAsync();

            var employeeCodes = listEntity
                .Where(x => !string.IsNullOrWhiteSpace(x.DibuatOleh))
                .Select(x => x.DibuatOleh!)
                .Distinct()
                .ToList();

            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            var rows = listEntity.Select(x => new SpkIndexRow
            {
                Id = x.Id,
                Status = x.Status,
                Nomor = x.Nomor,
                RabNomor = x.RabNomor,
                PengajuanSpk = x.PengajuanSpk,
                JenisPekerjaan = x.JenisPekerjaan,
                Tahap = x.Tahap,
                TglMulai = x.TglMulai.HasValue ? x.TglMulai.Value.ToString("dd-MMM-yyyy HH:mm") : null,
                TglSelesai = x.TglSelesai.HasValue ? x.TglSelesai.Value.ToString("dd-MMM-yyyy HH:mm") : null,
                SiteManagerName = x.SiteManagerName,
                Kontraktor = x.Kontraktor,
                StatusBayar = x.StatusBayar,
                DibuatOleh = employeeNames.TryGetValue(x.DibuatOleh ?? "", out var empName) ? empName : (x.DibuatOleh ?? "-"),
                WaktuDibuat = x.WaktuDibuat.ToString("dd-MMM-yyyy HH:mm"),
                DieditOleh = "",
                WaktuDiedit = ""
            }).ToList();

            if (!string.IsNullOrWhiteSpace(status))
            {
                var s = status.Trim().ToLower();
                rows = rows.Where(r => (r.Status ?? "").ToLower() == s).ToList();
            }

            return Ok(new { data = rows });
        }


        [HttpGet]
        public async Task<IActionResult> DetailApproval(Guid id)
        {
            var hdr = await _context.SpkHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();

            MsJadwalHdr? jadwal = null;
            string? terminHeaderName = null;
            var terminCols = new List<TerminColVm>();
            string? tipeRab = null;
            string? skema = null;
            string? uraian = null;

            if (hdr.JadwalHdrId.HasValue)
            {
                jadwal = await _context.Set<MsJadwalHdr>()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == hdr.JadwalHdrId.Value);

                if (jadwal != null)
                {
                    skema = jadwal.SkemaPembayaran;
                    uraian = jadwal.UraianGlobal;
                    tipeRab = jadwal.Kategori ?? LabelPengajuan(hdr.PengajuanSpk);
                    var chosenTerminHdrId = await _context.Set<MsJadwalDtl>()
                        .AsNoTracking()
                        .Where(d => d.JadwalHdrId == jadwal.Id && d.TerminId != null)
                        .OrderBy(d => d.TermIndex)
                        .Select(d => d.TerminId!.Value)
                        .FirstOrDefaultAsync();

                    if (chosenTerminHdrId != Guid.Empty)
                    {
                        terminHeaderName = await _context.Set<MsTerminHdr>()
                            .AsNoTracking()
                            .Where(t => t.Id == chosenTerminHdrId)
                            .Select(t => t.NamaTermin)
                            .FirstOrDefaultAsync();

                        var dtls = await _context.Set<MsTerminDtl>()
                            .AsNoTracking()
                            .Where(t => t.IdTerminHdr == chosenTerminHdrId)
                            .ToListAsync();

                        terminCols = dtls
                            .OrderBy(t => NumKey(t.NoTermin))
                            .ThenBy(t => t.NoTermin)
                            .Select(t => new TerminColVm
                            {
                                Id = t.Id,
                                NoTermin = t.NoTermin,
                                PersenTermin = t.PersenTermin
                            })
                            .ToList();
                    }
                }
            }
            var terminCount = terminCols.Count > 0 ? terminCols.Count : 3;

            var targetUnits = await _context.Set<TrSpkDtl>()
                .AsNoTracking()
                .Where(d => d.SpkHdrId == hdr.Id)
                .OrderBy(d => d.BlockText).ThenBy(d => d.UnitText)
                .ToListAsync();

            var strdtemdt = await _context.Set<MsJadwalDtl>()
    .AsNoTracking()
    .Where(d => d.JadwalHdrId == hdr.JadwalHdrId && d.RabDetailId == hdr.RabDetailId)
    .Select(d => new
    {
        d.StartDate,
        d.EndDate
    })
    .FirstOrDefaultAsync();

            var vm = new SpkDetailViewModel
            {
                Id = hdr.Id,
                Nomor = hdr.Nomor,
                PengajuanSpk = hdr.PengajuanSpk,
                PengajuanSpkLabel = LabelPengajuan(hdr.PengajuanSpk),
                TanggalSpkStr = FormatDisplay(hdr.TanggalSpk.HasValue ? new DateTime(hdr.TanggalSpk.Value.Year, hdr.TanggalSpk.Value.Month, hdr.TanggalSpk.Value.Day, 0, 0, 0) : (DateTime?)null, false),

                NomorJadwal = hdr.KodeJadwal ?? jadwal?.NomorJadwal,
                SiteManagerName = hdr.SiteManagerName,
                Kontraktor = hdr.Kontraktor,
                Skema = skema,
                UraianPekerjaan = uraian,
                ItemPekerjaan = hdr.JenisPekerjaan,

                TglMulaiStr = strdtemdt.StartDate?.ToString("dd MMM yyyy"),
                TglSelesaiStr = strdtemdt.EndDate?.ToString("dd MMM yyyy"),

                NoRab = hdr.RabNomor,
                TipeRab = tipeRab,
                Tahap = hdr.Tahap,
                JenisPekerjaan = hdr.JenisPekerjaan,
                Kuantitas = hdr.Kuantitas,
                Satuan = hdr.Satuan,
                HargaSatuan = hdr.HargaSatuan,
                TotalHarga = hdr.TotalHarga,

                MappingPath = hdr.MappingFilePath,
                BuktiPath = hdr.BuktiFilePath,
                TerminName = terminHeaderName,

                DibuatOleh = hdr.DibuatOleh,
                DibuatOlehName = hdr.DibuatOleh,
                AlasanDitolak = string.IsNullOrWhiteSpace(hdr.KeteranganReject) ? "-" : hdr.KeteranganReject,
                waktuapprove = FormatDisplay(hdr.WaktuApproval, true) ?? "-",
                waktudecline = FormatDisplay(hdr.WaktuReject, true) ?? "-",
                WaktuDibuatStr = FormatDisplay(hdr.WaktuDibuat, true),

                TerminColumns = terminCols,
                TerminCount = terminCount,
                TargetUnits = targetUnits
            };

            return View(vm);
        }


        [HttpGet]
        public IActionResult GetPinModal(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(nameof(ValidatePin)),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
            {
                NotificationHelper.SetNotification(TempData, "error", "error!", "PIN salah");
                return RedirectToAction("Approval", "SPK");
            }

            // NEW/DECL perlu alasan
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
                return PartialView("_ApprovalReasonModal", req);

            // Ambil SPK
            if (!Guid.TryParse(req.ItemId, out var spkId))
                return Json(new { success = false, message = "ItemId tidak valid." });

            var pr = await _context.SpkHdrs.FindAsync(spkId);
            if (pr == null)
                return Json(new { success = false, message = "Data tidak ditemukan." });

            // Hanya bisa ubah dari SMBT
            if ((pr.Status ?? "") != "SMBT")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            // Update status lokal
            switch (req.NewStatus)
            {
                case "APPR":
                    pr.Approval = 1;
                    pr.NamaApproval = userId;
                    pr.WaktuApproval = DateTime.Now;
                    pr.Status = "APPR";
                    break;
                case "NEW":
                    pr.Approval = 2;
                    pr.NamaRevision = userId;
                    pr.WaktuRevision = DateTime.Now;
                    pr.KeteranganRevision = req.Keterangan;
                    pr.Status = "NEW";
                    break;
                case "DECL":
                    pr.Approval = 3;
                    pr.NamaReject = userId;
                    pr.WaktuReject = DateTime.Now;
                    pr.KeteranganReject = req.Keterangan;
                    pr.Status = "DECL";
                    break;
                default:
                    return Json(new { success = false, message = "Status tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return Json(new { success = true, redirectUrl = Url.Action("Approval") });
        }


        // ===== Helpers =====
        private static string SanitizeFileName(string name)
        {
            foreach (var c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');
            return name.Trim();
        }

        private static string Fit(string? s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max);
        }
        #endregion


        #region SPK Laporan Harian
        // ====== ViewModel untuk Laporan Harian ======
        public class SpkDailyReportVM
        {
            public Guid Id { get; set; }
            public string Nomor { get; set; } = "";
            public string PengajuanSpk { get; set; } = "";
            public string PengajuanSpkLabel { get; set; } = "";

            public bool IsUnit => string.Equals(PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            public string? TanggalSpkStr { get; set; }
            public string? NomorJadwal { get; set; }
            public string? SiteManagerName { get; set; }
            public string? Kontraktor { get; set; }
            public string? TglMulaiStr { get; set; }
            public string? TglSelesaiStr { get; set; }
            public string? Skema { get; set; }
            public string? UraianPekerjaan { get; set; }

            public string? ItemPekerjaan { get; set; }
            public string? NoRab { get; set; }
            public int? Tahap { get; set; }
            public string? JenisPekerjaan { get; set; }
            public decimal? Kuantitas { get; set; }
            public string? Satuan { get; set; }
            public decimal? HargaSatuan { get; set; }
            public decimal? TotalHarga { get; set; }

            public string? MappingPath { get; set; }
            public string? BuktiPath { get; set; }

            public List<SelectListItem> TerminOptions { get; set; } = new();
            public List<Guid> EnabledTerminIds { get; set; } = new();
            public List<Guid> CompletedTerminIds { get; set; } = new();
            public Guid? NextTerminId { get; set; }
            public string? NextTerminLabel { get; set; }

            public int UnitTotal { get; set; }
            public int? Total_Unit { get; set; }
            public decimal? QtyTotal { get; set; }

            public int UnitDoneSoFar { get; set; }
            public int UnitRemaining { get; set; }
        }

        private sealed class TerminSequenceItem
        {
            public Guid Id { get; init; }
            public string Label { get; init; } = "";
            public int Index { get; init; }
        }

        private sealed class TerminSelectionState
        {
            public List<SelectListItem> Options { get; } = new();
            public List<TerminSequenceItem> OrderedItems { get; } = new();
            public HashSet<Guid> EnabledIds { get; } = new();
            public HashSet<Guid> CompletedIds { get; } = new();
            public Guid? NextRequiredId { get; set; }
            public string? NextRequiredLabel { get; set; }
        }

        private async Task<TerminSelectionState> BuildTerminSelectionStateAsync(SpkHdr hdr)
        {
            var state = new TerminSelectionState();

            if (!string.Equals(hdr.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase))
                return state;

            if (!hdr.JadwalHdrId.HasValue)
                return state;

            var jadwalHdrId = hdr.JadwalHdrId.Value;
            var jadwalTerminIds = await _context.Set<MsJadwalDtl>()
                .AsNoTracking()
                .Where(d => d.JadwalHdrId == jadwalHdrId && d.TerminId != null)
                .Select(d => d.TerminId!.Value)
                .Distinct()
                .ToListAsync();

            if (jadwalTerminIds.Count == 0)
                return state;

            var dtls = await _context.Set<MsTerminDtl>()
                .AsNoTracking()
                .Include(t => t.TerminHdr)
                .Where(t => jadwalTerminIds.Contains(t.IdTerminHdr))
                .ToListAsync();

            if (dtls.Count == 0)
            {
                dtls = await _context.Set<MsTerminDtl>()
                    .AsNoTracking()
                    .Include(t => t.TerminHdr)
                    .Where(t => jadwalTerminIds.Contains(t.Id))
                    .ToListAsync();
            }

            if (dtls.Count == 0)
                return state;

            static int NumKey(string? s)
            {
                if (string.IsNullOrWhiteSpace(s)) return int.MaxValue;
                var digits = new string(s.Where(char.IsDigit).ToArray());
                return int.TryParse(digits, out var n) ? n : int.MaxValue;
            }

            var grouped = dtls
                .GroupBy(t => t.IdTerminHdr)
                .OrderBy(g => g.First().TerminHdr?.NamaTermin)
                .ToList();

            bool useGrouping = grouped.Count > 1;
            var groupMap = new Dictionary<Guid, SelectListGroup>();
            if (useGrouping)
            {
                foreach (var g in grouped)
                {
                    var name = g.First().TerminHdr?.NamaTermin ?? "(Termin)";
                    groupMap[g.Key] = new SelectListGroup { Name = name };
                }
            }

            var index = 0;
            foreach (var g in grouped)
            {
                var ordered = g
                    .OrderBy(t => NumKey(t.NoTermin))
                    .ThenBy(t => t.NoTermin)
                    .ToList();

                foreach (var t in ordered)
                {
                    var text = string.IsNullOrWhiteSpace(t.NoTermin) ? "-" : t.NoTermin;
                    var item = new SelectListItem
                    {
                        Value = t.Id.ToString(),
                        Text = text,
                        Group = useGrouping ? groupMap[g.Key] : null
                    };

                    state.Options.Add(item);
                    state.OrderedItems.Add(new TerminSequenceItem
                    {
                        Id = t.Id,
                        Label = text,
                        Index = index++
                    });
                }
            }

            if (state.OrderedItems.Count == 0)
                return state;

            var completedIds = await _context.Set<SpkDailyReport>()
                .AsNoTracking()
                .Where(d => d.SpkHdrId == hdr.Id && d.TerminDtlId != null)
                .Select(d => d.TerminDtlId!.Value)
                .Distinct()
                .ToListAsync();

            var indexMap = state.OrderedItems.ToDictionary(o => o.Id, o => o.Index);
            var completedIndices = new HashSet<int>();
            foreach (var id in completedIds)
            {
                if (indexMap.TryGetValue(id, out var idx))
                {
                    completedIndices.Add(idx);
                    state.CompletedIds.Add(id);
                }
            }

            var highestSequentialIndex = -1;
            for (var i = 0; i < state.OrderedItems.Count; i++)
            {
                if (completedIndices.Contains(i))
                    highestSequentialIndex = i;
                else
                    break;
            }

            var nextSequentialIndex = highestSequentialIndex + 1;
            var enabledIndices = new HashSet<int>(completedIndices);
            for (var i = 0; i <= highestSequentialIndex; i++)
                enabledIndices.Add(i);

            if (nextSequentialIndex < state.OrderedItems.Count)
                enabledIndices.Add(nextSequentialIndex);

            foreach (var idx in enabledIndices)
            {
                if (idx >= 0 && idx < state.OrderedItems.Count)
                    state.EnabledIds.Add(state.OrderedItems[idx].Id);
            }

            if (nextSequentialIndex < state.OrderedItems.Count)
            {
                state.NextRequiredId = state.OrderedItems[nextSequentialIndex].Id;
                state.NextRequiredLabel = state.OrderedItems[nextSequentialIndex].Label;
            }

            foreach (var option in state.Options)
            {
                if (Guid.TryParse(option.Value, out var optionId))
                    option.Disabled = !state.EnabledIds.Contains(optionId);
            }

            return state;
        }

        [HttpGet]
        public async Task<IActionResult> LaporanHarian(Guid id)
        {
            var hasPermission = _permissionService.HasButtonAccess("781de482-b150-414c-8121-46bee2b42346");
            if (!hasPermission)
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "anda tidak memiliki akses untuk halaman ini");
                return RedirectToAction("Index");
            }
            var hdr = await _context.SpkHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();

            if (hdr.Status != "APPR")
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "hanya untuk SPK yang sudah disetujui");
                return RedirectToAction("Index");
            }

            bool isUnit = string.Equals(hdr.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            MsJadwalHdr? jadwal = null;
            string? skema = null;
            string? uraian = null;
            string? nomorJadwal = hdr.KodeJadwal;

            if (hdr.JadwalHdrId.HasValue)
            {
                jadwal = await _context.Set<MsJadwalHdr>()
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Id == hdr.JadwalHdrId.Value);

                if (jadwal != null)
                {
                    skema = jadwal.SkemaPembayaran;
                    uraian = jadwal.UraianGlobal;
                    nomorJadwal ??= jadwal.NomorJadwal;
                }
            }

            var terminOptions = new List<SelectListItem>();
            var enabledTerminIds = new List<Guid>();
            var completedTerminIds = new List<Guid>();
            Guid? nextTerminId = null;
            string? nextTerminLabel = null;

            if (isUnit)
            {
                var terminState = await BuildTerminSelectionStateAsync(hdr);
                terminOptions = terminState.Options;
                enabledTerminIds = terminState.EnabledIds.ToList();
                completedTerminIds = terminState.CompletedIds.ToList();
                nextTerminId = terminState.NextRequiredId;
                nextTerminLabel = terminState.NextRequiredLabel;
            }

            var ttlunit = await _context.Set<Rab>()
                .AsNoTracking()
                .Where(d => d.Id == hdr.RabHdrId)
                .Select(d => d.Total_Unit)
                .FirstOrDefaultAsync();

            var qtyValue = hdr.Kuantitas ?? 0m;
            int qtyAsInt = (int)Math.Max(0, qtyValue);
            bool skemaIsUnit = string.Equals(skema, "termin", StringComparison.OrdinalIgnoreCase);

            int unitTotal = skemaIsUnit
                ? (ttlunit.HasValue ? Math.Max(0, ttlunit.Value) : qtyAsInt)
                : qtyAsInt;
            decimal? qtyTotal = skemaIsUnit ? null : qtyValue;

            int unitDoneSoFar = 0;
            int unitRemaining = 0;
            if (isUnit)
            {
                unitDoneSoFar = await _context.Set<SpkDailyReport>()
                    .AsNoTracking()
                    .Where(d => d.SpkHdrId == hdr.Id && d.IsUnit)
                    .SumAsync(d => (int?)d.UnitDone ?? 0);

                unitDoneSoFar = Math.Clamp(unitDoneSoFar, 0, unitTotal);
                unitRemaining = Math.Max(0, unitTotal - unitDoneSoFar);
            }

            var strdtemdt = await _context.Set<MsJadwalDtl>()
.AsNoTracking()
.Where(d => d.JadwalHdrId == hdr.JadwalHdrId && d.RabDetailId == hdr.RabDetailId)
.Select(d => new
{
d.StartDate,
d.EndDate
})
.FirstOrDefaultAsync();

            var vm = new SpkDailyReportVM
            {
                Id = hdr.Id,
                Nomor = hdr.Nomor,
                PengajuanSpk = hdr.PengajuanSpk,
                PengajuanSpkLabel = LabelPengajuan(hdr.PengajuanSpk),

                TanggalSpkStr = hdr.TanggalSpk?.ToString("dd-MMM-yyyy"),
                NomorJadwal = nomorJadwal,
                SiteManagerName = hdr.SiteManagerName,
                Kontraktor = hdr.Kontraktor,
                TglMulaiStr = strdtemdt.StartDate?.ToString("dd MMM yyyy"),
                TglSelesaiStr = strdtemdt.EndDate?.ToString("dd MMM yyyy"),
                Skema = skema,
                UraianPekerjaan = uraian,

                ItemPekerjaan = hdr.JenisPekerjaan,
                NoRab = hdr.RabNomor,
                Tahap = hdr.Tahap,
                JenisPekerjaan = hdr.JenisPekerjaan,
                Kuantitas = hdr.Kuantitas,
                Satuan = hdr.Satuan,
                HargaSatuan = hdr.HargaSatuan,
                TotalHarga = hdr.TotalHarga,

                MappingPath = hdr.MappingFilePath,
                BuktiPath = hdr.BuktiFilePath,

                TerminOptions = terminOptions,
                EnabledTerminIds = enabledTerminIds,
                CompletedTerminIds = completedTerminIds,
                NextTerminId = nextTerminId,
                NextTerminLabel = nextTerminLabel,
                Total_Unit = ttlunit,
                UnitTotal = unitTotal,
                QtyTotal = qtyTotal,
                UnitDoneSoFar = unitDoneSoFar,
                UnitRemaining = unitRemaining
            };

            // lock tanggal (UI) = hari ini (WIB) dengan toleransi mundur 3 hari
            var todayWib = ConvertUtcToWib(DateTime.UtcNow).Date;
            var unlockDays = 3;
            ViewBag.TodayIso = todayWib.ToString("yyyy-MM-dd");
            ViewBag.MinReportDateIso = todayWib.AddDays(-unlockDays).ToString("yyyy-MM-dd");
            ViewBag.ReportUnlockDays = unlockDays;

            return View(vm);
        }

        // ====== POST: Laporan Harian ======
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> LaporanHarian(
            Guid id,
            IFormFile[]? DokumentasiFiles,
            string? SelectedInfraIds,
            string? AlatJson,
            string? DokKeterangan,
            Guid? TerminDtlId,
            string? TanggalLaporan,
            decimal? Bobot,
            decimal? ProgressValue,
            string? Cuaca,
            string? Catatan,
            // Kontraktor
            int? ContractorTotal,
            int? KepalaTukangTotal,
            int? TukangTotal,
            int? KenekTotal,
            // Sub Kontraktor
            int? SubPlafonTotal,
            int? SubListrikTotal,
            int? SubAtapTotal,
            int? SubKusenKayuTotal,
            int? SubKusenAluminiumTotal)
        {
            var hdr = await _context.SpkHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();
            if (hdr.Status != "APPR")
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "hanya untuk SPK yang sudah disetujui");
                return RedirectToAction("Index");
            }
            bool isUnit = string.Equals(hdr.PengajuanSpk, "unit", StringComparison.OrdinalIgnoreCase);

            // Batas tanggal laporan: maksimal hari ini (WIB) dan mundur 3 hari
            var todayWib = ConvertUtcToWib(DateTime.UtcNow).Date;
            var earliestAllowed = todayWib.AddDays(-3);

            // Parse tanggal
            DateTime reportDate;
            if (!string.IsNullOrWhiteSpace(TanggalLaporan) && DateTime.TryParse(TanggalLaporan, out var parsed))
                reportDate = parsed.Date;
            else
                reportDate = todayWib;

            if (reportDate < earliestAllowed || reportDate > todayWib)
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "Tanggal laporan hanya boleh dalam rentang 3 hari terakhir.");
                return RedirectToAction("LaporanHarian", new { id });
            }

            // Tidak boleh duplikat
            bool already = await _context.Set<SpkDailyReport>()
                .AsNoTracking()
                .AnyAsync(d => d.SpkHdrId == hdr.Id && d.ReportDate == reportDate);
            if (already)
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "Laporan harian untuk tanggal ini sudah ada.");
                return RedirectToAction("LaporanHarian", new { id });
            }

            if (isUnit)
            {
                if (!TerminDtlId.HasValue)
                {
                    NotificationHelper.SetNotification(TempData, "info", "gagal!", "Termin wajib dipilih.");
                    return RedirectToAction("LaporanHarian", new { id });
                }

                var terminState = await BuildTerminSelectionStateAsync(hdr);
                if (terminState.Options.Count == 0)
                {
                    NotificationHelper.SetNotification(TempData, "info", "gagal!", "Termin untuk SPK ini belum tersedia.");
                    return RedirectToAction("LaporanHarian", new { id });
                }

                var selectedTerminId = TerminDtlId.Value;
                var knownTermin = terminState.OrderedItems.Any(o => o.Id == selectedTerminId);
                if (!knownTermin)
                {
                    NotificationHelper.SetNotification(TempData, "info", "gagal!", "Termin yang dipilih tidak valid untuk SPK ini.");
                    return RedirectToAction("LaporanHarian", new { id });
                }

                if (!terminState.EnabledIds.Contains(selectedTerminId))
                {
                    var message = terminState.NextRequiredLabel != null
                        ? $"Input termin harus berurutan. Mohon selesaikan {terminState.NextRequiredLabel} terlebih dahulu."
                        : "Input termin harus berurutan. Termin ini belum dapat dipilih.";
                    NotificationHelper.SetNotification(TempData, "info", "gagal!", message);
                    return RedirectToAction("LaporanHarian", new { id });
                }
            }
            else
            {
                TerminDtlId = null;
            }

            // Bobot 0..100
            decimal? weight = null;
            if (Bobot.HasValue)
            {
                var v = Math.Max(0m, Math.Min(100m, Bobot.Value));
                weight = Math.Round(v, 2);
            }

         int? ttlunit = await _context.Set<Rab>()
    .AsNoTracking()
    .Where(d => d.Id == hdr.RabHdrId)
    .Select(d => (int?)d.Total_Unit)   // pastikan cast ke int? agar hasilnya int?
    .FirstOrDefaultAsync();

// Hitung progress
int? unitTotal = null, unitDone = null;
decimal? qtyTotal = null, qtyDone = null;

if (isUnit)
{
    // clamp minimal 0
    int total = Math.Max(0, ttlunit ?? 0);
    unitTotal = total;

    // ProgressValue (decimal?) → int lalu clamp 0..unitTotal
    int pv = (int)(ProgressValue ?? 0m);
    if (pv < 0) pv = 0;
    if (unitTotal.HasValue && pv > unitTotal.Value) pv = unitTotal.Value;

    unitDone = pv;
}
            else
            {
                qtyTotal = hdr.Kuantitas ?? 0m;
                var pv = ProgressValue ?? 0m;
                if (pv < 0) pv = 0;
                if (qtyTotal.HasValue && pv > qtyTotal.Value) pv = qtyTotal.Value;
                qtyDone = pv;
            }

            // Upload lampiran
            var savedAttachmentIds = new List<Guid>();
            if (DokumentasiFiles != null && DokumentasiFiles.Length > 0)
            {
                var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "image/jpeg", "image/png", "image/webp" };

                var y = DateTime.UtcNow.Year;
                var m = DateTime.UtcNow.Month;
                var relDir = $"/uploads/laphar/{y}/{m:00}";
                var absDir = Path.Combine(_env.WebRootPath, relDir.TrimStart('/'));
                Directory.CreateDirectory(absDir);

                foreach (var file in DokumentasiFiles)
                {
                    if (file == null || file.Length == 0) continue;
                    if (!allowed.Contains(file.ContentType ?? "")) continue;

                    var ext = Path.GetExtension(file.FileName);
                    var stored = $"{Guid.NewGuid():N}{ext}";
                    var absPath = Path.Combine(absDir, stored);
                    using (var fs = System.IO.File.Create(absPath))
                        await file.CopyToAsync(fs);

                    var fa = new FileAttachment
                    {
                        Id = Guid.NewGuid(),
                        OriginalName = file.FileName,
                        StoredName = stored,
                        Size = file.Length,
                        MimeType = file.ContentType,
                        SessionId = $"DR-{hdr.Id:N}",
                        UploadPath = $"{relDir}/{stored}".Replace("\\", "/"),
                        UploadedAt = DateTime.UtcNow
                    };
                    _context.Set<FileAttachment>().Add(fa);
                    savedAttachmentIds.Add(fa.Id);
                }
                await _context.SaveChangesAsync();
            }

            string? attachmentsJson = savedAttachmentIds.Count > 0
                ? System.Text.Json.JsonSerializer.Serialize(savedAttachmentIds)
                : null;

            // Infra (CSV -> GUID JSON)
            string? infraJson = null;
            if (!string.IsNullOrWhiteSpace(SelectedInfraIds))
            {
                var idsList = new List<Guid>();
                foreach (var s in SelectedInfraIds.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    if (Guid.TryParse(s, out var g)) idsList.Add(g);
                if (idsList.Count > 0)
                    infraJson = System.Text.Json.JsonSerializer.Serialize(idsList.Distinct());
            }

            string? toolsJson = string.IsNullOrWhiteSpace(AlatJson) ? null : AlatJson;

            if (string.IsNullOrWhiteSpace(Cuaca))
            {
                NotificationHelper.SetNotification(TempData, "info", "gagal!", "Cuaca wajib dipilih");
                return RedirectToAction("LaporanHarian", new { id });
            }

            var dr = new SpkDailyReport
            {
                Id = Guid.NewGuid(),
                SpkHdrId = hdr.Id,
                ReportDate = reportDate,
                TerminDtlId = isUnit ? TerminDtlId : null,
                IsUnit = isUnit,

                UnitTotal = unitTotal,
                UnitDone = unitDone,
                QtyTotal = qtyTotal,
                QtyDone = qtyDone,
                WeightPct = weight,

                SelectedInfraIdsJson = infraJson,
                ToolsJson = toolsJson,
                Note = string.IsNullOrWhiteSpace(Catatan) ? null : Catatan.Trim(),
                Weather = Cuaca,

                ContractorTotal = ContractorTotal,
                KepalaTukangTotal = KepalaTukangTotal,
                TukangTotal = TukangTotal,
                KenekTotal = KenekTotal,

                SubPlafonTotal = SubPlafonTotal,
                SubListrikTotal = SubListrikTotal,
                SubAtapTotal = SubAtapTotal,
                SubKusenKayuTotal = SubKusenKayuTotal,
                SubKusenAluminiumTotal = SubKusenAluminiumTotal,

                AttachmentIdsJson = attachmentsJson,
                DokKeterangan = string.IsNullOrWhiteSpace(DokKeterangan) ? null : DokKeterangan.Trim(),

                CreatedBy = GetUserId(),
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.Set<SpkDailyReport>().Add(dr);
            await _context.SaveChangesAsync();
            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
            return RedirectToAction("Details", new { id });
        }

        [HttpGet]
        public async Task<IActionResult> GetInfraWorks(string? q)
        {
            var baseQry =
                from l in _context.LookupDetails.AsNoTracking()
                where l.Kode == "IPRDGR"
                select new
                {
                    Id = l.KodeLookup,        // <-- value untuk Select2
                    GroupDisplay = l.DisplayLookup ?? "(Tanpa Grup)" // <-- text Select2
                };

            if (!string.IsNullOrWhiteSpace(q))
            {
                var term = q.Trim();
                baseQry = baseQry.Where(r => EF.Functions.Like(r.GroupDisplay, $"%{term}%"));
            }

            var rows = await baseQry
                .OrderBy(r => r.GroupDisplay)
                .ToListAsync();

            // Select2 expects: [{ id, text }, ...]
            var results = rows.Select(r => new { id = r.Id, text = r.GroupDisplay });

            return Json(new { results });
        }


        [HttpGet]
        public async Task<IActionResult> GetOpenReportDates(Guid spkHdrId)
        {
            // Ambil tanggal yang "match = false" (belum terpakai) untuk SPK header terkait
            var reviewRows = await _context.SpkDailyReviews
                .AsNoTracking()
                .Where(rv => rv.SpkHdrId == spkHdrId)
                .ToListAsync();

            var dates = reviewRows
                .GroupBy(rv => rv.ReportDate.Date)
                .Select(g => g
                    .OrderByDescending(x => x.CreatedAtUtc)
                    .ThenByDescending(x => x.Id)
                    .First())
                .Where(r => !r.IsMatch)
                .Select(r => r.ReportDate.Date)
                .Distinct()
                .OrderBy(d => d)
                .ToList();

            // Kembalikan dalam ISO (yyyy-MM-dd) supaya enak dipakai di flatpickr "enable"
            var iso = dates.Select(d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            return Json(iso);
        }
        #endregion
    }
}



