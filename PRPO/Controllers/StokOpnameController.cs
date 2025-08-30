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

        public StokOpnameController(AppDbContext context, DocumentNumberHelper documentNumberHelper, IWebHostEnvironment env, IEmployeeService employeeService)
        {
            _context = context;
            _env = env;
            _documentNumberHelper = documentNumberHelper;
            _employeeService = employeeService;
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
            var fmt = "dd-MM-yyyy";
            var culture = System.Globalization.CultureInfo.InvariantCulture;

            if (!string.IsNullOrWhiteSpace(startDate) &&
                DateTime.TryParseExact(startDate, fmt, culture, System.Globalization.DateTimeStyles.None, out var s))
            {
                start = s.Date;
            }
            if (!string.IsNullOrWhiteSpace(endDate) &&
                DateTime.TryParseExact(endDate, fmt, culture, System.Globalization.DateTimeStyles.None, out var e))
            {
                // inklusif sampai akhir hari
                end = e.Date.AddDays(1);
            }

            var query = _context.TrStockOpnameHdrs
                .Where(x => x.KodeProyek == GetKodeProyek());

            // Terapkan filter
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

            var data = await query
                .AsNoTracking()
                .OrderByDescending(x => x.DibuatTanggal)
                .Select(x => new
                {
                    id = x.Id,
                    status = x.Status,
                    noSO = x.NoSO,
                    tglSO = x.TglSO.ToString("dd-MM-yyyy"),
                    userInput = x.DibuatOleh,
                    timeInput = x.DibuatTanggal.HasValue
                                ? x.DibuatTanggal.Value.ToString("dd-MM-yyyy HH:mm")
                                : string.Empty,
                    userSubmit = x.DieditOleh,
                    timeSubmit = x.DieditTanggal.HasValue
                                 ? x.DieditTanggal.Value.ToString("dd-MM-yyyy HH:mm")
                                 : string.Empty,
                    userApprove = x.NamaApproval,
                    timeApprove = x.WaktuApproval.HasValue
                                  ? x.WaktuApproval.Value.ToString("dd-MM-yyyy HH:mm")
                                  : string.Empty,
                    userRevise = x.NamaRevision,
                    timeRevise = x.WaktuRevision.HasValue
                                 ? x.WaktuRevision.Value.ToString("dd-MM-yyyy HH:mm")
                                 : string.Empty,
                    keteranganRevise = x.KeteranganRevision,
                    userDecline = x.NamaReject,
                    timeDecline = x.WaktuReject.HasValue
                                  ? x.WaktuReject.Value.ToString("dd-MM-yyyy HH:mm")
                                  : string.Empty,
                    keteranganDecline = x.KeteranganReject,

                    // pakai lower-case agar match JS
                    canEdit = x.Status == "NEW",
                    canDetail = x.Status != "NEW"
                })
                .ToListAsync();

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

        [HttpGet("Create")]
        public IActionResult Create()
        {
            ViewBag.NamaGudang = GetNamaGudang();
            ViewBag.NamaProyek = GetNamaProyek();
            return View();
        }

        [HttpGet("GetdatamsinfraList")]
        public async Task<IActionResult> GetdatamsinfraList()
        {
            // hitung bulan sebelumnya
            var today = DateTime.Now;
            var bulanLalu = today.AddMonths(-1);
            var tahun = bulanLalu.Year;
            var bulan = bulanLalu.Month;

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

                    // stok bulan lalu
                    stok = _context.MSInfrastruktursaldos
    .Where(s => s.MsInfraId == x.Id
             && s.WaktuPerubahan.HasValue
             && s.WaktuPerubahan.Value.Year == tahun
             && s.WaktuPerubahan.Value.Month == bulan)
    .OrderByDescending(s => s.WaktuPerubahan)
    .Select(s => s.SaldoAkhir)
    .FirstOrDefault()
                })
                .ToListAsync();

            return Json(new { data });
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

                var strategy = _context.Database.CreateExecutionStrategy();
                Guid hdrId = Guid.Empty;

                await strategy.ExecuteAsync(async () =>
                {
                    await using var trx = await _context.Database.BeginTransactionAsync();

                    var noSO = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(
                        "SO",
                        tanggal: DateTime.Now,
                        kodeDivisi: kodeProyek
                    );

                    string? pathBA = null;
                    var baFile = Request.Form.Files["baFile"];
                    if (baFile != null && baFile.Length > 0)
                    {
                        pathBA = await SaveFileAsync(baFile, "HDR");
                    }

                    var hdr = new TrStockOpnameHdr
                    {
                        Id = Guid.NewGuid(),
                        NoSO = noSO,
                        TglSO = DateTime.Now.Date,
                        KodeProyek = kodeProyek,
                        SOBA = pathBA ?? string.Empty,
                        Status = "NEW",
                        DibuatOleh = dibuatOleh,
                        DibuatTanggal = DateTime.Now
                    };
                    _context.TrStockOpnameHdrs.Add(hdr);
                    await _context.SaveChangesAsync();

                    hdrId = hdr.Id;

                    var kodeList = items.Select(i => i.Kode).Distinct().ToList();

                    var materialMap = await _context.MSInfrastrukturs
                        .Where(m => kodeList.Contains(m.KodeBarang))
                        .Select(m => new { m.KodeBarang, m.Id })
                        .ToDictionaryAsync(x => x.KodeBarang, x => x.Id);

                    var missing = kodeList.Where(k => !materialMap.ContainsKey(k)).ToList();
                    if (missing.Count > 0)
                    {
                        throw new InvalidOperationException(
                            "Material berikut tidak ditemukan: " + string.Join(", ", missing));
                    }

                    var dtlList = new List<TrStockOpnameDtl>();
                    foreach (var it in items)
                    {
                        var buktiFile = Request.Form.Files[$"files_{it.Kode}"];
                        string? buktiPath = null;

                        if ((int)it.Selisih != 0)
                        {
                            if (buktiFile == null || buktiFile.Length == 0)
                                throw new InvalidOperationException($"Bukti fisik wajib untuk material {it.Kode}");

                            buktiPath = await SaveFileAsync(buktiFile, "DTL");
                        }
                        else if (buktiFile != null && buktiFile.Length > 0)
                        {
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
                            Selisih = (int)it.Selisih,
                            Keterangan = it.Keterangan,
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
            // IMPLEMENTASI CONTOH – sesuaikan dengan helper Anda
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

            // Step 1: query ke DB — ambil master infra + stok sistem + detail (subquery)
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
                             d.BuktiFisik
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
        }

        [HttpPost("SaveEdit/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveEdit(Guid id)
        {
            try
            {
                var hdr = await _context.TrStockOpnameHdrs.FirstOrDefaultAsync(h => h.Id == id);
                if (hdr == null) return Json(new { success = false, message = "Header tidak ditemukan." });

                // 1) Ganti BA (opsional)
                if (Request.Form.Files["baFile"] is IFormFile baFile && baFile.Length > 0)
                {
                    var baPath = await SaveFileAsync(baFile, "uploads/so_ba"); // implement sendiri
                    hdr.SOBA = "/" + baPath.Replace("\\", "/");
                }

                // 2) Parse items
                var itemsJson = Request.Form["items"].ToString();
                var items = System.Text.Json.JsonSerializer.Deserialize<List<SaveEditRequestItem>>(itemsJson)
                            ?? new List<SaveEditRequestItem>();

                // 3) Ambil master material (kode -> id)
                var mapKodeToId = await _context.MSInfrastrukturs
                    .Select(x => new { x.Id, x.KodeBarang })
                    .ToDictionaryAsync(x => x.KodeBarang, x => x.Id);

                // 4) Update/insert detail per item
                foreach (var it in items)
                {
                    if (!mapKodeToId.TryGetValue(it.kode, out var materialId)) continue;

                    var dtl = await _context.TrStockOpnameDtls
                        .FirstOrDefaultAsync(d => d.SohdrId == id && d.MaterialId == materialId);

                    if (dtl == null)
                    {
                        dtl = new TrStockOpnameDtl
                        {
                            Id = Guid.NewGuid(),
                            SohdrId = id,
                            MaterialId = materialId
                        };
                        _context.TrStockOpnameDtls.Add(dtl);
                    }

                    dtl.StockSystem = it.stockSistem;
                    dtl.StockActual = it.stockActual;
                    dtl.Selisih = it.selisih;
                    dtl.Keterangan = it.keterangan;

                    // jika ada file baru untuk material ini → ganti bukti fisik
                    var fileKey = $"files_{it.kode}";
                    if (Request.Form.Files[fileKey] is IFormFile buktiFile && buktiFile.Length > 0)
                    {
                        var path = await SaveFileAsync(buktiFile, "uploads/opname_bukti");
                        dtl.BuktiFisik = "/" + path.Replace("\\", "/");
                    }
                }

                await _context.SaveChangesAsync();
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpGet("Detail/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var hdr = await _context.TrStockOpnameHdrs
                .Include(h => h.Details) // kalau entity ada navigation
                .FirstOrDefaultAsync(h => h.Id == id);

            if (hdr == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Data tidak ditemukan");
                return RedirectToAction("Index");
            }

            // kirim data ke view
            ViewBag.NamaProyek = GetNamaProyek();
            ViewBag.NamaGudang = GetNamaGudang();
            return View(hdr);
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
            var hdr = await _context.TrStockOpnameHdrs
                .Include(h => h.Details) // kalau entity ada navigation
                .FirstOrDefaultAsync(h => h.Id == id);

            if (hdr == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "Data tidak ditemukan");
                return RedirectToAction("Index");
            }

            ViewBag.Id = id;
            ViewBag.NamaProyek = GetNamaProyek();
            ViewBag.NamaGudang = GetNamaGudang();
            return View(hdr);
        }

        [HttpGet("getStokOpnameListapproval")]
        public async Task<JsonResult> GetStokOpnameListapproval([FromQuery] string? startDate, [FromQuery] string? endDate)
        {
            // Parsing aman dengan format dd-MM-yyyy
            DateTime? start = null, end = null;
            var fmt = "dd-MM-yyyy";
            var culture = System.Globalization.CultureInfo.InvariantCulture;

            if (!string.IsNullOrWhiteSpace(startDate) &&
                DateTime.TryParseExact(startDate, fmt, culture, System.Globalization.DateTimeStyles.None, out var s))
            {
                start = s.Date;
            }
            if (!string.IsNullOrWhiteSpace(endDate) &&
                DateTime.TryParseExact(endDate, fmt, culture, System.Globalization.DateTimeStyles.None, out var e))
            {
                // inklusif sampai akhir hari
                end = e.Date.AddDays(1);
            }

            var query = _context.TrStockOpnameHdrs
                .Where(x => x.Status == "SMBT" && x.KodeProyek == GetKodeProyek());

            // Terapkan filter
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

            var data = await query
                .AsNoTracking()
                .OrderByDescending(x => x.DibuatTanggal)
                .Select(x => new
                {
                    id = x.Id,
                    status = x.Status,
                    noSO = x.NoSO,
                    tglSO = x.TglSO.ToString("dd-MM-yyyy"),
                    userInput = x.DibuatOleh,
                    timeInput = x.DibuatTanggal.HasValue
                                ? x.DibuatTanggal.Value.ToString("dd-MM-yyyy HH:mm")
                                : string.Empty,
                    userSubmit = x.DieditOleh,
                    timeSubmit = x.DieditTanggal.HasValue
                                 ? x.DieditTanggal.Value.ToString("dd-MM-yyyy HH:mm")
                                 : string.Empty,
                    userApprove = x.NamaApproval,
                    timeApprove = x.WaktuApproval.HasValue
                                  ? x.WaktuApproval.Value.ToString("dd-MM-yyyy HH:mm")
                                  : string.Empty,
                    userRevise = x.NamaRevision,
                    timeRevise = x.WaktuRevision.HasValue
                                 ? x.WaktuRevision.Value.ToString("dd-MM-yyyy HH:mm")
                                 : string.Empty,
                    keteranganRevise = x.KeteranganRevision,
                    userDecline = x.NamaReject,
                    timeDecline = x.WaktuReject.HasValue
                                  ? x.WaktuReject.Value.ToString("dd-MM-yyyy HH:mm")
                                  : string.Empty,
                    keteranganDecline = x.KeteranganReject,

                    // pakai lower-case agar match JS
                    canEdit = x.Status == "NEW",
                    canDetail = x.Status != "NEW"
                })
                .ToListAsync();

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


            // 0) Validasi PIN → WAJIB early return bila salah
            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
            {
                NotificationHelper.SetNotification(TempData, "error", "Error", "PIN salah");
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }

            // 1) Validasi ItemId (hindari ArgumentNullException / Guid.Parse gagal)
             if (string.IsNullOrWhiteSpace(req.ItemId) || !Guid.TryParse(req.ItemId, out var soHdrId))
            {
                NotificationHelper.SetNotification(TempData, "error", "Data tidak valid", "ItemId kosong/invalid.");
                return Json(new { success = true, redirectUrl = Url.Action("Approval") });
            }

            // 2) Jika butuh keterangan & belum diisi → kembalikan PARTIAL modal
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

                // >>> VALIDASI STATUS <<<
                if (!string.Equals(pr.Status, "SMBT", StringComparison.OrdinalIgnoreCase))
                {
                    NotificationHelper.SetNotification(TempData, "error", "Tidak bisa ubah status", $"Data dengan status {pr.Status} tidak dapat diubah.");
                    return Json(new { success = true, redirectUrl = Url.Action("Approval") });
                }
                // 4) Update domain status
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

                // 5) Jika APPR → hitung selisih per MsInfraId & EXEC SP ACT='SO'
                if (req.NewStatus == "APPR")
                {
                    // Ambil detail & agregasi:
                    // QtySigned = StockActual - StockSystem
                    // NOTE: trik cast ke (int?) bikin aman untuk properti int maupun int?
                    var aggregates = await _context.TrStockOpnameDtls
                        .AsNoTracking()
                        .Where(d => d.SohdrId == soHdrId)
                        .Select(d => new
                        {
                            MsInfraId = d.MaterialId, // ganti jika bukan langsung ke MSInfrastruktur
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

                    var noDokumen = pr.NoSO;                         // No SO
                    var userOpname = pr.DibuatOleh ?? username;       // satu nama, SP akan pilih sesuai tanda qty
                    var waktuPerubahan = pr.WaktuApproval ?? DateTime.Now;

                    // (Opsional) Pre-check saldo untuk yang QtySigned < 0 agar tidak kena "Saldo tidak boleh negatif."
                    // --- Uncomment jika ingin memblokir lebih awal ---
                    /*
                    var minusIds = aggregates.Where(a => a.QtySigned < 0).Select(a => a.MsInfraId).Distinct().ToList();
                    if (minusIds.Count > 0)
                    {
                        var saldoMap = await _context.MSInfrastruktursaldos
                            .Where(s => minusIds.Contains(s.MsInfraId) && s.WaktuPerubahan <= waktuPerubahan)
                            .GroupBy(s => s.MsInfraId)
                            .Select(g => new {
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
                            NotificationHelper.SetNotification(TempData, "error", "Saldo tidak cukup untuk SO-", msg);
                            return RedirectToAction("Approval", "PurchaseOrder");
                        }
                    }
                    */

                    // Eksekusi SP per MsInfraId
                    foreach (var item in aggregates)
                    {
                        var parms = new[]
                        {
                    new SqlParameter("@MsInfraId",      item.MsInfraId),
                    new SqlParameter("@Act",            "SO"),
                    new SqlParameter("@QtySigned",      item.QtySigned),
                    new SqlParameter("@NoDokumen",      (object?)noDokumen ?? DBNull.Value),
                    new SqlParameter("@UserPenerima",   (object?)userOpname ?? DBNull.Value), // dipakai jika QtySigned >= 0
                    new SqlParameter("@UserPemakai",    (object?)userOpname ?? DBNull.Value), // dipakai jika QtySigned < 0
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
                // Tangkap pesan SP, mis. 'Saldo tidak boleh negatif.'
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
