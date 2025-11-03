using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Core.Entities;
using System.Security.Claims;
using System.Globalization;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using PRPO.Core.ViewModel;
using Microsoft.Data.SqlClient;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Security.Cryptography.Pkcs;
using Microsoft.AspNetCore.Authorization;
using System.IO;
using System.Linq;
using QuestPDF.Fluent;
using PRPO.Documents.StokOpname;
using Microsoft.Extensions.Configuration;
using System.Security.Cryptography;
using System.Text;

namespace PRPO.Controllers
{
    [Authorize]

    [Route("StokOpname")]
    public class StokOpnameController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IEmployeeService _employeeService;
        private readonly IWebHostEnvironment _env;
        private readonly IConfiguration _configuration;

        public StokOpnameController(
            AppDbContext context,
            DocumentNumberHelper documentNumberHelper,
            IWebHostEnvironment env,
            IEmployeeService employeeService,
            IConfiguration configuration)
        {
            _context = context;
            _env = env;
            _documentNumberHelper = documentNumberHelper;
            _employeeService = employeeService;
            _configuration = configuration;
        }

        private string GetKodeProyek()
            => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

        private string GetNamaProyek()
            => User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

        private string GetNamaGudang()
        {
            var kodeProyek = GetKodeProyek();
            if (string.IsNullOrEmpty(kodeProyek))
                return string.Empty;

            // Ambil nama gudang dari context MsProyek
            var namaGudang = _context.MsProyeks
                .Where(p => p.KodeProyek == kodeProyek)
                .Select(p => p.NamaGudang) // pastikan kolomnya memang "NamaGudang"
                .FirstOrDefault();

            return namaGudang ?? string.Empty;
        }

        public IActionResult Index()
        {
            return View();
        }


        [HttpGet("getStokOpnameList")]
        public async Task<JsonResult> GetStokOpnameList([FromQuery] string? startDate, [FromQuery] string? endDate)
        {
            // Parsing aman dengan format dd-MM-yyyy
            DateTime? start = null, end = null;
            var parseFmt = "dd-MM-yyyy";
            var parseCulture = System.Globalization.CultureInfo.InvariantCulture;

            if (!string.IsNullOrWhiteSpace(startDate) &&
                DateTime.TryParseExact(startDate, parseFmt, parseCulture, System.Globalization.DateTimeStyles.None, out var s))
            {
                start = s.Date;
            }
            if (!string.IsNullOrWhiteSpace(endDate) &&
                DateTime.TryParseExact(endDate, parseFmt, parseCulture, System.Globalization.DateTimeStyles.None, out var e))
            {
                // inklusif sampai akhir hari
                end = e.Date.AddDays(1);
            }

            var query = _context.TrStockOpnameHdrs
                .Where(x => x.KodeProyek == GetKodeProyek() && x.Status !="DEl");

            // Terapkan filter tanggal
            if (start.HasValue && end.HasValue)
            {
                query = query.Where(x => x.TglSO >= start.Value && x.TglSO < end.Value);
            }
            else if (start.HasValue)
            {
                query = query.Where(x => x.TglSO >= start.Value);
            }
            else if (end.HasValue)
            {
                query = query.Where(x => x.TglSO < end.Value);
            }

            // 1) Ambil data mentah dulu (kode user & datetime mentah)
            var raw = await query
                .AsNoTracking()
                .OrderByDescending(x => x.DibuatTanggal)
                .Select(x => new
                {
                    x.Id,
                    x.Status,
                    x.NoSO,
                    x.TglSO,

                    x.DibuatOleh,
                    x.DibuatTanggal,

                    x.DieditOleh,
                    x.DieditTanggal,

                    x.NamaApproval,
                    x.WaktuApproval,

                    x.NamaRevision,
                    x.WaktuRevision,
                    x.KeteranganRevision,

                    x.NamaReject,
                    x.WaktuReject,
                    x.KeteranganReject
                })
                .ToListAsync();

            // 2) Kumpulkan semua kode karyawan unik yang muncul di field user*
            var employeeCodes = raw
                .SelectMany(r => new[] { r.DibuatOleh, r.DieditOleh, r.NamaApproval, r.NamaRevision, r.NamaReject })
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // 3) Ambil peta kode->nama dari service (sekali panggil)
            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
            // diasumsikan 'employees' adalah IDictionary<string, string>
            // jika bertipe lain (List<(Code,Name)>), map dulu ke Dictionary.

            // 4) Helper untuk resolve nama dari kode
            static string ResolveName(string? code, IDictionary<string, string> map)
                => string.IsNullOrWhiteSpace(code)
                   ? string.Empty
                   : (map.TryGetValue(code, out var name) && !string.IsNullOrWhiteSpace(name) ? name : code);

            // 5) Format tanggal & jam: 10-Sep-2025 18:56 (dd-MMM-yyyy HH:mm) dan tglSO: dd-MMM-yyyy
            var culture = new System.Globalization.CultureInfo("id-ID");
            const string DateTimeFmt = "dd-MMM-yyyy HH:mm";
            const string DateFmt = "dd-MMM-yyyy";

            var data = raw.Select(x => new
            {
                id = x.Id,
                status = x.Status,
                noSO = x.NoSO,
                tglSO = x.TglSO.ToString(DateFmt, culture),

                userInput = ResolveName(x.DibuatOleh, employees),
                timeInput = x.DibuatTanggal.HasValue ? x.DibuatTanggal.Value.ToString(DateTimeFmt, culture) : string.Empty,

                userSubmit = ResolveName(x.DieditOleh, employees),
                timeSubmit = x.DieditTanggal.HasValue ? x.DieditTanggal.Value.ToString(DateTimeFmt, culture) : string.Empty,

                userApprove = ResolveName(x.NamaApproval, employees),
                timeApprove = x.WaktuApproval.HasValue ? x.WaktuApproval.Value.ToString(DateTimeFmt, culture) : string.Empty,

                userRevise = ResolveName(x.NamaRevision, employees),
                timeRevise = x.WaktuRevision.HasValue ? x.WaktuRevision.Value.ToString(DateTimeFmt, culture) : string.Empty,
                keteranganRevise = x.KeteranganRevision,

                userDecline = ResolveName(x.NamaReject, employees),
                timeDecline = x.WaktuReject.HasValue ? x.WaktuReject.Value.ToString(DateTimeFmt, culture) : string.Empty,
                keteranganDecline = x.KeteranganReject,

                // pakai lower-case agar match JS
                canEdit = x.Status == "NEW",
                canDelete = x.Status == "NEW",
                canDetail = x.Status != "NEW"
            })
            .ToList();

            return Json(new { data });
        }



        [HttpPut("Send/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(Guid id)
        {
            var ttb = await _context.TrStockOpnameHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (ttb == null) return NotFound(new { ok = false, message = "TTB tidak ditemukan." });

            var current = (ttb.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah SMBT, anggap sukses
            if (current == "SMBT")
                return Ok(new { ok = true, already = true, message = "TTB sudah dikirim sebelumnya." });

            // hanya NEW yang bisa di-send
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya TTB berstatus NEW yang dapat dikirim." });

            ttb.Status = "SMBT";
            ttb.Approval = 0;
            ttb.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            ttb.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Status berhasil diperbarui dan data telah dikirim.",
                type = "success"
            });
        }

        [HttpPut("Delete/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(Guid id)
        {
            var so = await _context.TrStockOpnameHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (so == null)
                return NotFound(new { ok = false, message = "SO tidak ditemukan." });

            var current = (so.Status ?? string.Empty).ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "SO sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya SO berstatus NEW yang dapat dihapus." });

            so.Status = "DEL";
            so.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            so.DieditTanggal = DateTime.Now;
            so.Approval = null;

            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "SO berhasil dihapus.",
                type = "success"
            });
        }

        [HttpGet("Create")]
        public IActionResult Create()
        {
            ViewBag.NamaGudang = GetNamaGudang();
            ViewBag.NamaProyek = GetNamaProyek();
            return View();
        }

        [HttpGet("GetdatamsinfraList")]
        public async Task<IActionResult> GetdatamsinfraList([FromQuery] string? tanggalSo)
        {
            const string tanggalFormat = "dd-MM-yyyy";

            if (string.IsNullOrWhiteSpace(tanggalSo) ||
                !DateTime.TryParseExact(tanggalSo, tanggalFormat, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var tanggalSoParsed))
            {
                return Json(new { data = Array.Empty<object>() });
            }

            var kodeProyek = GetKodeProyek() ?? string.Empty;
            var tanggalSoDate = tanggalSoParsed.Date;
            var endDateExclusive = tanggalSoDate.AddDays(1);

            var lastSoDate = await _context.TrStockOpnameHdrs
                .Where(h => h.KodeProyek == kodeProyek
                            && h.Status != "DEL"
                            && h.TglSO < tanggalSoDate)
                .OrderByDescending(h => h.TglSO)
                .Select(h => (DateTime?)h.TglSO)
                .FirstOrDefaultAsync();

            var data = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true && x.Jenis == "STK")
                .AsNoTracking()
                .Select(x => new
                {
                    kode = x.KodeBarang,
                    namaBarang = x.NamaBarang,

                    groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.GroupId && l.Kode == "IPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),

                    tipeDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.TipeId && l.Kode == "TPRDTI")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),

                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.SatuanId && l.Kode == "ISTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),

                    stok =
                        (
                            _context.MSInfrastruktursaldos
                                .Where(s => s.MsInfraId == x.Id
                                            && s.WaktuPerubahan.HasValue
                                            && s.WaktuPerubahan.Value < endDateExclusive
                                            && (!lastSoDate.HasValue || s.WaktuPerubahan.Value >= lastSoDate.Value))
                                .OrderByDescending(s => s.WaktuPerubahan)
                                .ThenByDescending(s => s.Id)
                                .Select(s => (int?)s.SaldoAkhir)
                                .FirstOrDefault()
                            ??
                            _context.MSInfrastruktursaldos
                                .Where(s => s.MsInfraId == x.Id
                                            && s.WaktuPerubahan.HasValue
                                            && s.WaktuPerubahan.Value < endDateExclusive)
                                .OrderByDescending(s => s.WaktuPerubahan)
                                .ThenByDescending(s => s.Id)
                                .Select(s => (int?)s.SaldoAkhir)
                                .FirstOrDefault()
                        ) ?? 0,

                    so = false
                })
                .ToListAsync();

            var rangeStart = lastSoDate?.ToString("dd-MM-yyyy");
            var rangeEnd = tanggalSoDate.ToString("dd-MM-yyyy");

            return Json(new { data, rangeStart, rangeEnd });
        }

        [HttpPost("Save")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Save()
        {
            try
            {
                var kodeProyek = User.FindFirst("KodeProyek")?.Value ?? "DEFAULT";
                var dibuatOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);

                var itemsJson = Request.Form["items"].ToString();
                if (string.IsNullOrWhiteSpace(itemsJson))
                    return Json(new { success = false, message = "Data item kosong." });

                List<SoItemDto>? items;
                try
                {
                    items = JsonSerializer.Deserialize<List<SoItemDto>>(itemsJson, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });
                }
                catch (JsonException)
                {
                    return Json(new { success = false, message = "Format data item tidak valid." });
                }

                if (items == null || !items.Any())
                    return Json(new { success = false, message = "Data item kosong." });

                const string tglFormat = "dd-MM-yyyy";
                var tanggalSoRaw = Request.Form["tanggalSO"].ToString();
                DateTime tanggalSo;
                if (string.IsNullOrWhiteSpace(tanggalSoRaw))
                {
                    tanggalSo = DateTime.Today;
                }
                else if (!DateTime.TryParseExact(tanggalSoRaw, tglFormat, CultureInfo.InvariantCulture,
                             DateTimeStyles.None, out var parsedTanggal))
                {
                    return Json(new { success = false, message = "Format Tanggal SO tidak valid (dd-MM-yyyy)." });
                }
                else
                {
                    tanggalSo = parsedTanggal.Date;
                }

                var existingTanggal = await _context.TrStockOpnameHdrs
                    .AsNoTracking()
                    .AnyAsync(x => x.KodeProyek == kodeProyek
                                   && x.Status != "DEL"
                                   && x.TglSO == tanggalSo);

                if (existingTanggal)
                {
                    var msg = $"Tanggal SO {tanggalSo:dd-MM-yyyy} sudah memiliki data. Hanya diperbolehkan satu SO per hari.";
                    return Json(new { success = false, message = msg });
                }

                // ==== VALIDASI HEADER BA & PER-ROW ====
                var adaSelisihSo = items.Any(i => i.So && i.Selisih != 0);

                // Ambil BA file dari form (opsional jika tidak ada selisih)
                var baFile = Request.Form.Files["baFile"];

                if (adaSelisihSo && (baFile == null || baFile.Length == 0))
                {
                    return Json(new { success = false, message = "Upload BA wajib karena ada item SO yang berselisih." });
                }

                var missingProofCount = 0;
                var missingKetCount = 0;

                foreach (var item in items)
                {
                    var requiresValidation = item.So && item.Selisih != 0;
                    if (!requiresValidation)
                        continue;

                    if (string.IsNullOrWhiteSpace(item.Keterangan))
                    {
                        missingKetCount++;
                    }

                    var fileKey = $"files_{item.Kode}";
                    var buktiFile = Request.Form.Files[fileKey];
                    var hasFile = buktiFile != null && buktiFile.Length > 0;
                    if (!hasFile)
                    {
                        missingProofCount++;
                    }
                }

                if (adaSelisihSo && (missingProofCount > 0 || missingKetCount > 0))
                {
                    var message = $"Lengkapi bukti & keterangan pada baris yang berselisih. (Bukti kurang: {missingProofCount}, Keterangan kurang: {missingKetCount})";
                    return Json(new { success = false, message });
                }

                var strategy = _context.Database.CreateExecutionStrategy();

                await strategy.ExecuteAsync(async () =>
                {
                    await using var trx = await _context.Database.BeginTransactionAsync();

                    var noSO = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(
                        "SO",
                        tanggal: tanggalSo,
                        kodeDivisi: kodeProyek
                    );

                    string? pathBA = null;
                    if (baFile != null && baFile.Length > 0)
                    {
                        pathBA = await SaveFileAsync(baFile, "HDR");
                    }

                    var hdr = new TrStockOpnameHdr
                    {
                        Id = Guid.NewGuid(),
                        NoSO = noSO,
                        TglSO = tanggalSo,
                        KodeProyek = kodeProyek,
                        SOBA = pathBA ?? string.Empty, // kosong jika tidak ada selisih
                        Status = "NEW",
                        DibuatOleh = dibuatOleh,
                        DibuatTanggal = DateTime.Now
                    };
                    _context.TrStockOpnameHdrs.Add(hdr);
                    await _context.SaveChangesAsync();

                    var kodeList = items.Select(i => i.Kode).Distinct().ToList();

                    var materialMap = await _context.MSInfrastrukturs
                        .Where(m => kodeList.Contains(m.KodeBarang))
                        .Select(m => new { m.KodeBarang, m.Id })
                        .ToDictionaryAsync(x => x.KodeBarang, x => x.Id);

                    var missing = kodeList.Where(k => !materialMap.ContainsKey(k)).ToList();
                    if (missing.Count > 0)
                        throw new InvalidOperationException("Material berikut tidak ditemukan: " + string.Join(", ", missing));

                    var dtlList = new List<TrStockOpnameDtl>();
                    foreach (var it in items)
                    {
                        var buktiFile = Request.Form.Files[$"files_{it.Kode}"];
                        string? buktiPath = null;

                        var sel = (int)it.Selisih;
                        var requiresEvidence = sel != 0 && it.So;

                        if (requiresEvidence)
                        {
                            // Bukti fisik WAJIB untuk baris SO dengan selisih
                            if (buktiFile == null || buktiFile.Length == 0)
                                throw new InvalidOperationException($"Bukti fisik wajib untuk material {it.Kode} yang memiliki selisih dan SO = Ya.");

                            // Keterangan sudah divalidasi di atas, biarkan guard kedua tetap ada
                            if (string.IsNullOrWhiteSpace(it.Keterangan))
                                throw new InvalidOperationException($"Keterangan selisih wajib untuk material {it.Kode} yang memiliki selisih dan SO = Ya.");

                            buktiPath = await SaveFileAsync(buktiFile, "DTL");
                        }
                        else if (buktiFile != null && buktiFile.Length > 0)
                        {
                            // Bukti opsional untuk baris tanpa kewajiban
                            buktiPath = await SaveFileAsync(buktiFile, "DTL");
                        }

                        var materialId = materialMap[it.Kode];

                        dtlList.Add(new TrStockOpnameDtl
                        {
                            Id = Guid.NewGuid(),
                            SohdrId = hdr.Id,
                            MaterialId = materialId,
                            StockSystem = (int)it.StockSistem,
                            StockActual = (int)it.StockActual,
                            Selisih = sel,
                            So = it.So,
                            Keterangan = it.Keterangan, // boleh kosong kalau selisih = 0
                            BuktiFisik = buktiPath
                        });
                    }

                    _context.TrStockOpnameDtls.AddRange(dtlList);
                    await _context.SaveChangesAsync();

                    await trx.CommitAsync();
                });

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil Disimpan.");
                return RedirectToAction(nameof(Index));
            }
            catch (InvalidOperationException ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                return Json(new { success = false, message = "Error saat menyimpan data." });
            }
        }

        /// <summary>
        /// Simpan file ke storage dan balikan relative path (contoh implementasi).
        /// </summary>
        private async Task<string> SaveFileAsync(IFormFile file, string folder)
        {
            // IMPLEMENTASI CONTOH  sesuaikan dengan helper Anda
            var basePath = Path.Combine("wwwroot", "uploads", "stockopname", folder);
            Directory.CreateDirectory(basePath);

            var storedName = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName)}";
            var fullPath = Path.Combine(basePath, storedName);
            await using (var stream = System.IO.File.Create(fullPath))
            {
                await file.CopyToAsync(stream);
            }

            var relPath = $"/uploads/stockopname/{folder}/{storedName}";
            return relPath.Replace("\\", "/");
        }
        public class SoItemDto
        {
            public string Kode { get; set; } = string.Empty;
            public decimal StockSistem { get; set; }
            public decimal StockActual { get; set; }
            public decimal Selisih { get; set; }
            public string? Keterangan { get; set; }
            public bool So { get; set; }
        }


        [HttpGet("Edit/{id}")]
        public IActionResult Edit(Guid id)
        {
            var hdr = _context.TrStockOpnameHdrs.FirstOrDefault(x => x.Id == id);
            if (hdr == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Data Tidak Ditemukan");
                return RedirectToAction("Index");
            }

            ViewBag.Id = id;               // <-- penting buat dipakai di JS
            ViewBag.NomorSO = hdr.NoSO;
            ViewBag.TanggalSO = hdr.TglSO;
            ViewBag.SOBA = hdr.SOBA;         // path/URL BA yang tersimpan
            ViewBag.NamaGudang = GetNamaGudang();
            ViewBag.NamaProyek = GetNamaProyek();
            return View();
        }
        [HttpGet("GetdatamsinfraListedit")]
        public async Task<IActionResult> GetdatamsinfraListedit([FromQuery] Guid sohdrId)
        {
            // Hitung bulan sebelumnya (berdasarkan tanggal hari ini)
            var today = DateTime.Today;
            var bulanLalu = today.AddMonths(-1);
            var tahun = bulanLalu.Year;
            var bulan = bulanLalu.Month;

            // Step 1: query ke DB  ambil master infra + stok sistem + detail (subquery)
            var raw = await
                (from infra in _context.MSInfrastrukturs.AsNoTracking()
                 where (infra.IsActive ?? false) && infra.Jenis == "STK"
                 select new
                 {
                     // master
                     infra.KodeBarang,
                     infra.NamaBarang,
                     infra.GroupId,
                     infra.TipeId,
                     infra.SatuanId,
                     infra.Id, // MaterialId

                     // lookup display (subquery)
                     GroupDisplay = _context.LookupDetails
                         .Where(l => l.KodeLookup == infra.GroupId && l.Kode == "IPRDGR")
                         .Select(l => l.DisplayLookup)
                         .FirstOrDefault(),

                     TipeDisplay = _context.LookupDetails
                         .Where(l => l.KodeLookup == infra.TipeId && l.Kode == "TPRDTI")
                         .Select(l => l.DisplayLookup)
                         .FirstOrDefault(),

                     SatuanDisplay = _context.LookupDetails
                         .Where(l => l.KodeLookup == infra.SatuanId && l.Kode == "ISTUAN")
                         .Select(l => l.DisplayLookup)
                         .FirstOrDefault(),

                     // stok sistem = saldo bulan lalu (subquery)
                     StokSistem = _context.MSInfrastruktursaldos
                         .Where(s => s.MsInfraId == infra.Id
                                     && s.WaktuPerubahan.HasValue
                                     && s.WaktuPerubahan.Value.Year == tahun
                                     && s.WaktuPerubahan.Value.Month == bulan)
                         .OrderByDescending(s => s.WaktuPerubahan)
                         .Select(s => (int?)s.SaldoAkhir)
                         .FirstOrDefault(),

                     // detail utk header yang sedang diedit (subquery)
                     Detail = _context.TrStockOpnameDtls
                         .Where(d => d.SohdrId == sohdrId && d.MaterialId == infra.Id)
                         .Select(d => new
                         {
                             d.StockActual,
                             d.Keterangan,
                             d.BuktiFisik,
                             d.So
                         })
                         .FirstOrDefault()
                 })
                .ToListAsync();

            // Step 2: mapping ke bentuk final + hitung selisih di memory (aman & simpel)
            var data = raw.Select(x => new
            {
                kode = x.KodeBarang,
                namaBarang = x.NamaBarang,
                groupDisplay = x.GroupDisplay,
                tipeDisplay = x.TipeDisplay,
                satuanDisplay = x.SatuanDisplay,

                // stok sistem bulan lalu
                stok = x.StokSistem ?? 0,

                // nilai existing dari detail
                stokActual = (int?)x.Detail?.StockActual,
                keterangan = x.Detail?.Keterangan,
                buktiFisik = x.Detail?.BuktiFisik,
                so = x.Detail?.So ?? false,

                // nilai bantu: selisih (server-side)
                selisih = (int?)((x.Detail?.StockActual ?? 0) - (x.StokSistem ?? 0))
            })
            .OrderBy(a => a.namaBarang) // optional: urutkan
            .ToList();

            return Json(new { data });
        }

        public class SaveEditRequestItem
        {
            public string kode { get; set; } = "";
            public int stockSistem { get; set; }
            public int stockActual { get; set; }
            public int selisih { get; set; }
            public string? keterangan { get; set; }
            public bool so { get; set; }
        }

        [HttpPost("SaveEdit/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveEdit(Guid id)
        {
            try
            {
                var hdr = await _context.TrStockOpnameHdrs.FirstOrDefaultAsync(h => h.Id == id);
                if (hdr == null) return Json(new { success = false, message = "Header tidak ditemukan." });

                const string tglFormat = "dd-MM-yyyy";
                var tanggalSoRaw = Request.Form["tanggalSO"].ToString();
                DateTime tanggalSo;
                if (string.IsNullOrWhiteSpace(tanggalSoRaw))
                {
                    tanggalSo = hdr.TglSO;
                }
                else if (!DateTime.TryParseExact(tanggalSoRaw, tglFormat, CultureInfo.InvariantCulture,
                             DateTimeStyles.None, out var parsedTanggal))
                {
                    return Json(new { success = false, message = "Format Tanggal SO tidak valid (dd-MM-yyyy)." });
                }
                else
                {
                    tanggalSo = parsedTanggal.Date;
                }

                var duplicateTanggal = await _context.TrStockOpnameHdrs
                    .AsNoTracking()
                    .AnyAsync(x => x.KodeProyek == hdr.KodeProyek
                                   && x.Id != id
                                   && x.Status != "DEL"
                                   && x.TglSO == tanggalSo);

                if (duplicateTanggal)
                {
                    var msg = $"Tanggal SO {tanggalSo:dd-MM-yyyy} sudah terdaftar. Hanya diperbolehkan satu SO per hari.";
                    return Json(new { success = false, message = msg });
                }

                var baFile = Request.Form.Files["baFile"];

                var itemsJson = Request.Form["items"].ToString();
                var items = System.Text.Json.JsonSerializer.Deserialize<List<SaveEditRequestItem>>(itemsJson)
                            ?? new List<SaveEditRequestItem>();

                var mapKodeToId = await _context.MSInfrastrukturs
                    .Select(x => new { x.Id, x.KodeBarang })
                    .ToDictionaryAsync(x => x.KodeBarang, x => x.Id);

                var existingDetails = await _context.TrStockOpnameDtls
                    .Where(d => d.SohdrId == id)
                    .ToDictionaryAsync(d => d.MaterialId);

                var adaSelisihSo = false;
                var missingProofCount = 0;
                var missingKetCount = 0;

                foreach (var it in items)
                {
                    if (!mapKodeToId.TryGetValue(it.kode, out var materialId))
                        continue;

                    if (it.so && it.selisih != 0)
                    {
                        adaSelisihSo = true;

                        if (string.IsNullOrWhiteSpace(it.keterangan))
                        {
                            missingKetCount++;
                        }

                        var fileKey = $"files_{it.kode}";
                        var buktiFile = Request.Form.Files[fileKey];
                        var hasNewFile = buktiFile != null && buktiFile.Length > 0;
                        var existingBukti = existingDetails.TryGetValue(materialId, out var existingDtl)
                            ? existingDtl.BuktiFisik
                            : null;

                        if (!hasNewFile && string.IsNullOrWhiteSpace(existingBukti))
                        {
                            missingProofCount++;
                        }
                    }
                }

                if (adaSelisihSo && (missingProofCount > 0 || missingKetCount > 0))
                {
                    var message = $"Lengkapi bukti & keterangan pada baris yang berselisih. (Bukti kurang: {missingProofCount}, Keterangan kurang: {missingKetCount})";
                    return Json(new { success = false, message });
                }

                if (adaSelisihSo && (baFile == null || baFile.Length == 0) && string.IsNullOrWhiteSpace(hdr.SOBA))
                {
                    return Json(new { success = false, message = "Upload BA wajib karena ada item SO yang berselisih." });
                }

                if (baFile != null && baFile.Length > 0)
                {
                    var baPath = await SaveFileAsync(baFile, "uploads/so_ba");
                    hdr.SOBA = "/" + baPath.Replace("\\", "/");
                }

                foreach (var it in items)
                {
                    if (!mapKodeToId.TryGetValue(it.kode, out var materialId))
                        continue;

                    if (!existingDetails.TryGetValue(materialId, out var dtl))
                    {
                        dtl = new TrStockOpnameDtl
                        {
                            Id = Guid.NewGuid(),
                            SohdrId = id,
                            MaterialId = materialId
                        };
                        _context.TrStockOpnameDtls.Add(dtl);
                        existingDetails[materialId] = dtl;
                    }

                    dtl.StockSystem = it.stockSistem;
                    dtl.StockActual = it.stockActual;
                    dtl.Selisih = it.selisih;
                    dtl.So = it.so;
                    dtl.Keterangan = it.keterangan;

                    var fileKey = $"files_{it.kode}";
                    if (Request.Form.Files[fileKey] is IFormFile buktiFile && buktiFile.Length > 0)
                    {
                        var path = await SaveFileAsync(buktiFile, "uploads/opname_bukti");
                        dtl.BuktiFisik = "/" + path.Replace("\\", "/");
                    }
                }

                hdr.TglSO = tanggalSo;
                await _context.SaveChangesAsync();
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        public class StockOpnameDetailVM
        {
            // Header
            public Guid Id { get; set; }
            public string? NoSO { get; set; }
            public DateTime? TglSO { get; set; }
            public string? SOBA { get; set; }
            public string? NamaProyek { get; set; }
            public string? NamaGudang { get; set; }

            public List<Row> Rows { get; set; } = new();

            public class Row
            {
                public Guid? MaterialId { get; set; }

                // 5 kolom dari MsInfrastruktur
                public string? Kode { get; set; }          // x.KodeBarang
                public string? NamaBarang { get; set; }    // x.NamaBarang
                public string? GroupDisplay { get; set; }  // Lookup IPRDGR
                public string? TipeDisplay { get; set; }   // Lookup TPRDTI
                public string? SatuanDisplay { get; set; } // Lookup ISTUAN

                // Detail SO
                public int StockSystem { get; set; }
                public int StockActual { get; set; }
                public int Selisih { get; set; }
                public bool So { get; set; }
                public string? Keterangan { get; set; }
                public string? BuktiFisik { get; set; } // path file bukti fisik
            }
        }

        [HttpGet("Detail/{id:guid}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            // Ambil header minimal
            var hdr = await _context.TrStockOpnameHdrs
                .AsNoTracking()
                .Where(h => h.Id == id)
                .Select(h => new
                {
                    h.Id,
                    h.NoSO,
                    h.TglSO,
                    h.SOBA
                })
                .FirstOrDefaultAsync();

            if (hdr == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Data tidak ditemukan");
                return RedirectToAction("Index");
            }

            // Proyek & Gudang dari helper Anda
            var namaProyek = GetNamaProyek();
            var namaGudang = GetNamaGudang();

            // Ambil detail + JOIN ke MsInfrastruktur via MaterialId + 3 Lookup
            var rows = await (
                from d in _context.TrStockOpnameDtls.AsNoTracking()
                where d.SohdrId == id && d.So
                join x in _context.MSInfrastrukturs.AsNoTracking()
                    on d.MaterialId equals x.Id into jx
                from x in jx.DefaultIfEmpty()

                let groupDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.GroupId : null) && l.Kode == "IPRDGR")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                let tipeDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.TipeId : null) && l.Kode == "TPRDTI")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                let satuanDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.SatuanId : null) && l.Kode == "ISTUAN")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                select new StockOpnameDetailVM.Row
                {
                    MaterialId = d.MaterialId,
                    Kode = x != null ? x.KodeBarang : null,
                    NamaBarang = x != null ? x.NamaBarang : null,
                    GroupDisplay = groupDisplay,
                    TipeDisplay = tipeDisplay,
                    SatuanDisplay = satuanDisplay,

                    StockSystem = d.StockSystem,
                    StockActual = d.StockActual,
                    Selisih = d.Selisih,
                    So = d.So,
                    Keterangan = d.Keterangan,
                    BuktiFisik = d.BuktiFisik
                }
            ).ToListAsync();

            var vm = new StockOpnameDetailVM
            {
                Id = hdr.Id,
                NoSO = hdr.NoSO,
                TglSO = hdr.TglSO,
                SOBA = hdr.SOBA,
                NamaProyek = namaProyek,
                NamaGudang = namaGudang,
                Rows = rows
            };

            return View(vm);
        }

        [HttpGet("Pdf/{id:guid}")]
        public async Task<IActionResult> Pdf(Guid id)
        {
            var result = await BuildStokOpnamePdfAsync(id);
            if (result == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Data tidak ditemukan atau tidak lengkap.");
                return RedirectToAction("Index");
            }

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{result.FileName}\"";
            return File(result.Bytes, "application/pdf");
        }

        [AllowAnonymous]
        [HttpGet("Preview")]
        public IActionResult Preview(Guid id, long ts, string sig)
        {
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Content("<h2>QR tidak valid / URL tidak asli</h2>", "text/html");

            var scheme = Request?.Scheme ?? "https";
            var pdfUrl = Url.Action(nameof(PreviewPdf), "StokOpname", new { id, ts, sig }, scheme);
            if (string.IsNullOrEmpty(pdfUrl))
                return Content("<h2>Preview tidak tersedia.</h2>", "text/html");

            var html = $@"<!doctype html>
<html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Preview Stok Opname</title>
<style>
html,body,iframe {{ height:100%; width:100%; margin:0; padding:0; border:0 }}
.badge {{ position:fixed; top:10px; left:10px; background:#0ea5e9; color:#fff; padding:6px 10px; border-radius:6px;
         font:12px/1.2 sans-serif; z-index:2 }}
</style>
</head><body>
<div class='badge'>Dokumen valid - PRPO</div>
<iframe src=""{pdfUrl}#toolbar=1&navpanes=0&scrollbar=1"" allowfullscreen></iframe>
</body></html>";
            return Content(html, "text/html");
        }

        [AllowAnonymous]
        [HttpGet("PreviewPdf")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> PreviewPdf(Guid id, long ts, string sig)
        {
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Unauthorized("Signature tidak valid.");

            var result = await BuildStokOpnamePdfAsync(id);
            if (result == null)
                return NotFound("Data tidak ditemukan atau tidak lengkap.");

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{result.FileName}\"";
            return File(result.Bytes, "application/pdf");
        }

        private async Task<StokOpnamePdfResult?> BuildStokOpnamePdfAsync(Guid id)
        {
            var hdr = await _context.TrStockOpnameHdrs
                .AsNoTracking()
                .Where(h => h.Id == id)
                .Select(h => new
                {
                    h.Id,
                    h.NoSO,
                    h.TglSO,
                    h.KodeProyek
                })
                .FirstOrDefaultAsync();

            if (hdr == null)
                return null;

            var proyek = await _context.MsProyeks
                .AsNoTracking()
                .Where(p => p.KodeProyek == hdr.KodeProyek)
                .Select(p => new { p.NamaProyek, p.NamaGudang })
                .FirstOrDefaultAsync();

            var rows = await (
                from d in _context.TrStockOpnameDtls.AsNoTracking()
                where d.SohdrId == id && d.So
                join x in _context.MSInfrastrukturs.AsNoTracking()
                    on d.MaterialId equals x.Id into jx
                from x in jx.DefaultIfEmpty()

                let tipeDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.TipeId : null) && l.Kode == "TPRDTI")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                let satuanDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.SatuanId : null) && l.Kode == "ISTUAN")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                select new
                {
                    Kode = x != null ? x.KodeBarang : null,
                    NamaBarang = x != null ? x.NamaBarang : null,
                    TipeDisplay = tipeDisplay,
                    SatuanDisplay = satuanDisplay,
                    d.StockSystem,
                    d.StockActual,
                    d.Selisih,
                    d.Keterangan
                }
            ).OrderBy(x => x.NamaBarang ?? x.Kode).ToListAsync();

            var items = rows.Select(r => new StokOpnamePdfItem
            {
                Material = BuildMaterialLabel(r.NamaBarang, r.Kode),
                Tipe = string.IsNullOrWhiteSpace(r.TipeDisplay) ? "-" : r.TipeDisplay!,
                Satuan = string.IsNullOrWhiteSpace(r.SatuanDisplay) ? "-" : r.SatuanDisplay!,
                StockSystem = r.StockSystem,
                StockActual = r.StockActual,
                Selisih = r.Selisih,
                Keterangan = r.Keterangan
            }).ToList();

            var nomorSo = string.IsNullOrWhiteSpace(hdr.NoSO) ? id.ToString("N") : hdr.NoSO!;
            var scheme = Request?.Scheme ?? "https";
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var unsigned = $"{id}|{ts}";
            var sig = Sign(unsigned);
            var previewUrl = Url.Action("Preview", "StokOpname", new { id, ts, sig }, scheme);
            var fallbackPayload = $"SO|{nomorSo}|{hdr.TglSO:yyyyMMdd}";
            var qrPayload = string.IsNullOrWhiteSpace(previewUrl) ? fallbackPayload : previewUrl;

            var vm = new StokOpnamePdfVm
            {
                NomorSO = nomorSo,
                TanggalSO = hdr.TglSO,
                NamaProyek = proyek?.NamaProyek ?? GetNamaProyek() ?? "-",
                NamaGudang = proyek?.NamaGudang ?? GetNamaGudang() ?? "-",
                Items = items,
                QrPayload = qrPayload
            };

            var logo = TryLoadDefaultLogo();
            var document = new StokOpnameDocument(vm, logo);
            var pdfBytes = document.GeneratePdf();
            var invalidChars = Path.GetInvalidFileNameChars();
            var safeNomor = new string(vm.NomorSO.Select(ch => invalidChars.Contains(ch) ? '-' : ch).ToArray());
            var fileName = $"SO_{safeNomor}.pdf";

            return new StokOpnamePdfResult(pdfBytes, fileName);

            static string BuildMaterialLabel(string? namaBarang, string? kode)
            {
                if (!string.IsNullOrWhiteSpace(namaBarang) && !string.IsNullOrWhiteSpace(kode))
                    return $"{namaBarang} ({kode})";
                if (!string.IsNullOrWhiteSpace(namaBarang))
                    return namaBarang;
                if (!string.IsNullOrWhiteSpace(kode))
                    return kode;
                return "-";
            }
        }

        private sealed record StokOpnamePdfResult(byte[] Bytes, string FileName);

        private string Sign(string input)
        {
            var secret = _configuration["App:PdfSignSecret"] ?? "CHANGE_ME_SECRET";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
            return System.Convert.ToHexString(hash).ToLowerInvariant();
        }

        private byte[]? TryLoadDefaultLogo()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(_env.WebRootPath))
                    return null;

                var candidates = new[]
                {
                    Path.Combine(_env.WebRootPath, "Image", "LOGO-04-e1703403815364-1536x444.png"),
                    Path.Combine(_env.WebRootPath, "Image", "logo.png"),
                    Path.Combine(_env.WebRootPath, "image", "logo.png")
                };

                foreach (var path in candidates)
                {
                    if (System.IO.File.Exists(path))
                        return System.IO.File.ReadAllBytes(path);
                }
            }
            catch
            {
                // abaikan: logo opsional
            }

            return null;
        }


        #region Approval
        [HttpGet("Approval")]
        public IActionResult Approval()
        {
            return View();
        }

        [HttpGet("DetailApproval/{id}")]
        public async Task<IActionResult> DetailAppr(Guid id)
        {
            // Ambil header minimal
            var hdr = await _context.TrStockOpnameHdrs
                .AsNoTracking()
                .Where(h => h.Id == id)
                .Select(h => new
                {
                    h.Id,
                    h.NoSO,
                    h.TglSO,
                    h.SOBA
                })
                .FirstOrDefaultAsync();

            if (hdr == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Data tidak ditemukan");
                return RedirectToAction("Index");
            }

            // Proyek & Gudang dari helper Anda
            var namaProyek = GetNamaProyek();
            var namaGudang = GetNamaGudang();
            

            // Ambil detail + JOIN ke MsInfrastruktur via MaterialId + 3 Lookup
            var rows = await (
                from d in _context.TrStockOpnameDtls.AsNoTracking()
                where d.SohdrId == id && d.So
                join x in _context.MSInfrastrukturs.AsNoTracking()
                    on d.MaterialId equals x.Id into jx
                from x in jx.DefaultIfEmpty()

                let groupDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.GroupId : null) && l.Kode == "IPRDGR")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                let tipeDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.TipeId : null) && l.Kode == "TPRDTI")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                let satuanDisplay = _context.LookupDetails
                    .Where(l => l.KodeLookup == (x != null ? x.SatuanId : null) && l.Kode == "ISTUAN")
                    .Select(l => l.DisplayLookup)
                    .FirstOrDefault()

                select new StockOpnameDetailVM.Row
                {
                    MaterialId = d.MaterialId,
                    Kode = x != null ? x.KodeBarang : null,
                    NamaBarang = x != null ? x.NamaBarang : null,
                    GroupDisplay = groupDisplay,
                    TipeDisplay = tipeDisplay,
                    SatuanDisplay = satuanDisplay,

                    StockSystem = d.StockSystem,
                    StockActual = d.StockActual,
                    Selisih = d.Selisih,
                    So = d.So,
                    Keterangan = d.Keterangan,
                    BuktiFisik = d.BuktiFisik
                }
            ).ToListAsync();

            var vm = new StockOpnameDetailVM
            {
                Id = hdr.Id,
                NoSO = hdr.NoSO,
                TglSO = hdr.TglSO,
                SOBA = hdr.SOBA,
                NamaProyek = namaProyek,
                NamaGudang = namaGudang,
                Rows = rows
            };
            return View(vm);
        }

        [HttpGet("getStokOpnameListapproval")]
        public async Task<JsonResult> GetStokOpnameListapproval([FromQuery] string? startDate, [FromQuery] string? endDate)
        {
            // Parsing aman dengan format dd-MM-yyyy (input filter)
            DateTime? start = null, end = null;
            const string dateParseFmt = "dd-MM-yyyy";
            var cultureParse = CultureInfo.InvariantCulture;

            if (!string.IsNullOrWhiteSpace(startDate) &&
                DateTime.TryParseExact(startDate, dateParseFmt, cultureParse, DateTimeStyles.None, out var s))
                start = s.Date;

            if (!string.IsNullOrWhiteSpace(endDate) &&
                DateTime.TryParseExact(endDate, dateParseFmt, cultureParse, DateTimeStyles.None, out var e))
                end = e.Date.AddDays(1); // inklusif sampai akhir hari

            var query = _context.TrStockOpnameHdrs
                .Where(x => x.Status == "SMBT" && x.KodeProyek == GetKodeProyek());

            // Terapkan filter tanggal
            if (start.HasValue && end.HasValue)
                query = query.Where(x => x.TglSO >= start.Value && x.TglSO < end.Value);
            else if (start.HasValue)
                query = query.Where(x => x.TglSO >= start.Value);
            else if (end.HasValue)
                query = query.Where(x => x.TglSO < end.Value);

            // Ambil data mentah untuk disusun ulang (supaya bisa resolve nama karyawan)
            var raw = await query
                .AsNoTracking()
                .OrderByDescending(x => x.DibuatTanggal ?? x.TglSO)
                .Select(x => new
                {
                    x.Id,
                    x.Status,
                    x.NoSO,
                    x.TglSO,
                    x.DibuatOleh,
                    x.DibuatTanggal,
                    x.DieditOleh,
                    x.DieditTanggal,
                    x.NamaApproval,
                    x.WaktuApproval,
                    x.NamaRevision,
                    x.WaktuRevision,
                    x.KeteranganRevision,
                    x.NamaReject,
                    x.WaktuReject,
                    x.KeteranganReject
                })
                .ToListAsync();

            // Kumpulkan semua kode karyawan unik
            var employeeCodes = raw
                .SelectMany(r => new[] { r.DibuatOleh, r.DieditOleh, r.NamaApproval, r.NamaRevision, r.NamaReject })
                .Where(code => !string.IsNullOrWhiteSpace(code))
                .Select(code => code!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Resolve nama karyawan sekali panggil
            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // Formatter tanggal sesuai contoh: 10-Sep-2025 18:56
            const string dateFmt = "dd-MMM-yyyy";           // untuk TglSO (tanggal-only)
            const string dateTimeFmt = "dd-MMM-yyyy HH:mm"; // untuk field datetime
            var fmtCulture = CultureInfo.InvariantCulture;

            string F(DateTime? dt) => dt.HasValue ? dt.Value.ToString(dateTimeFmt, fmtCulture) : string.Empty;
            string Name(string? code)
            {
                if (string.IsNullOrWhiteSpace(code)) return string.Empty;
                return employees != null
                    && employees.TryGetValue(code.Trim(), out var fullName)
                    && !string.IsNullOrWhiteSpace(fullName)
                        ? fullName
                        : code.Trim(); // fallback ke kode jika nama tidak ditemukan
            }

            var data = raw.Select(x => new
            {
                id = x.Id,
                status = x.Status,
                noSO = x.NoSO,
                // jika ingin ikut jam juga, ganti ke: x.TglSO.ToString(dateTimeFmt, fmtCulture)
                tglSO = x.TglSO.ToString(dateFmt, fmtCulture),

                userInput = Name(x.DibuatOleh),
                timeInput = F(x.DibuatTanggal),

                userSubmit = Name(x.DieditOleh),
                timeSubmit = F(x.DieditTanggal),

                userApprove = Name(x.NamaApproval),
                timeApprove = F(x.WaktuApproval),

                userRevise = Name(x.NamaRevision),
                timeRevise = F(x.WaktuRevision),
                keteranganRevise = x.KeteranganRevision,

                userDecline = Name(x.NamaReject),
                timeDecline = F(x.WaktuReject),
                keteranganDecline = x.KeteranganReject,

                // pakai lower-case agar match JS
                canEdit = x.Status == "NEW",
                canDelete = x.Status == "NEW",
                canDetail = x.Status != "NEW"
            }).ToList();

            return Json(new { data });
        }


        [HttpGet("GetPinModal")]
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

        [HttpPost("ValidatePin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);

            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            // 0) Validasi PIN – wajib, bila salah langsung gagal
            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? string.Empty))
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "PIN salah");
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }

            // 1) Validasi ItemId
            if (string.IsNullOrWhiteSpace(req.ItemId) || !Guid.TryParse(req.ItemId, out var soHdrId))
            {
                NotificationHelper.SetNotification(TempData, "error", "Data tidak valid", "ItemId kosong/invalid.");
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }

            // 2) Jika butuh keterangan & belum diisi – kembalikan partial modal
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            try
            {
                // 3) Ambil header SO
                var pr = await _context.TrStockOpnameHdrs.FindAsync(soHdrId);
                if (pr == null)
                    return Json(new { success = false, message = "Data tidak ditemukan." });

                // Validasi status saat ini
                if (!string.Equals(pr.Status, "SMBT", StringComparison.OrdinalIgnoreCase))
                {
                    NotificationHelper.SetNotification(TempData, "error", "Tidak bisa ubah status", $"Data dengan status {pr.Status} tidak dapat diubah.");
                    return Json(new { success = true, redirectUrl = Url.Action("Approval") });
                }

                // 4) Update status domain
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

                // 5) Jika APPR – hitung selisih & jalankan SP saldo
                if (req.NewStatus == "APPR")
                {
                    var aggregates = await _context.TrStockOpnameDtls
                        .AsNoTracking()
                        .Where(d => d.SohdrId == soHdrId && d.So)
                        .Select(d => new
                        {
                            MsInfraId = d.MaterialId,
                            QtySigned = (((int?)d.StockActual ?? 0) - ((int?)d.StockSystem ?? 0))
                        })
                        .GroupBy(x => x.MsInfraId)
                        .Select(g => new
                        {
                            MsInfraId = g.Key,
                            QtySigned = g.Sum(z => z.QtySigned)
                        })
                        .Where(x => x.MsInfraId != Guid.Empty && x.QtySigned != 0)
                        .ToListAsync();

                    var noDokumen = pr.NoSO;
                    var userOpname = pr.DibuatOleh ?? username;
                    var waktuPerubahan = pr.WaktuApproval ?? DateTime.Now;

                    /*
                    // (Opsional) Pre-check saldo untuk QtySigned < 0 agar tidak kena "Saldo tidak boleh negatif."
                    var minusIds = aggregates.Where(a => a.QtySigned < 0).Select(a => a.MsInfraId).Distinct().ToList();
                    if (minusIds.Count > 0)
                    {
                        var saldoMap = await _context.MSInfrastruktursaldos
                            .Where(s => minusIds.Contains(s.MsInfraId) && s.WaktuPerubahan <= waktuPerubahan)
                            .GroupBy(s => s.MsInfraId)
                            .Select(g => new
                            {
                                MsInfraId = g.Key,
                                Saldo = g.OrderByDescending(x => x.WaktuPerubahan).ThenByDescending(x => x.Id)
                                    .Select(x => (int?)x.SaldoAkhir).FirstOrDefault() ?? 0
                            })
                            .ToDictionaryAsync(x => x.MsInfraId, x => x.Saldo);

                        var deficits = aggregates
                            .Where(a => a.QtySigned < 0)
                            .Select(a => new { a.MsInfraId, Need = Math.Abs(a.QtySigned), Have = saldoMap.TryGetValue(a.MsInfraId, out var s) ? s : 0 })
                            .Where(x => x.Need > x.Have)
                            .ToList();

                        if (deficits.Count > 0)
                        {
                            var msg = string.Join(" | ", deficits.Select(d => $"Item {d.MsInfraId}: butuh {d.Need}, saldo {d.Have}"));
                            NotificationHelper.SetNotification(TempData, "error", "Saldo tidak cukup untuk SO", msg);
                            return Json(new { success = false, message = "Saldo tidak cukup." });
                        }
                    }
                    */

                    foreach (var item in aggregates)
                    {
                        var parms = new[]
                        {
                            new SqlParameter("@MsInfraId", item.MsInfraId),
                            new SqlParameter("@Act", "SO"),
                            new SqlParameter("@QtySigned", item.QtySigned),
                            new SqlParameter("@NoDokumen", (object?)noDokumen ?? DBNull.Value),
                            new SqlParameter("@UserPenerima", (object?)userOpname ?? DBNull.Value),
                            new SqlParameter("@UserPemakai", (object?)userOpname ?? DBNull.Value),
                            new SqlParameter("@WaktuPerubahan", waktuPerubahan)
                        };

                        await _context.Database.ExecuteSqlRawAsync(
                            "EXEC dbo.sp_MSInfraSaldo_Insert @MsInfraId, @Act, @QtySigned, @NoDokumen, @UserPenerima, @UserPemakai, @WaktuPerubahan",
                            parms
                        );
                    }
                }

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }
            catch (SqlException sex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal", sex.Message);
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal", ex.Message);
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }
        }

        #endregion
    }
}
