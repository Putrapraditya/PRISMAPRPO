using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using PRPO.Helpers;
using PRPO.Middlewares;
using PRPO.Core.Interfaces;
using System.Security.Claims;
using System.Globalization;
using PRPO.Services;
using ClosedXML.Excel;
using System.Text.RegularExpressions;


namespace PRPO.Controllers
{
    [Authorize]
    public class MSInfrastrukturController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly ErrorHandlerMiddleware _errorHandler;
        private readonly IInfrastrukturRepository _repository;
        private readonly IEmployeeService _employeeService;


        public MSInfrastrukturController(AppDbContext context, IConfiguration configuration, DocumentNumberHelper documentNumberHelper, ErrorHandlerMiddleware errorHandler, IInfrastrukturRepository repository, IEmployeeService employeeService)
        {
            _context = context;
            _configuration = configuration;
            _documentNumberHelper = documentNumberHelper;
            _errorHandler = errorHandler;
            _repository = repository;
            _employeeService = employeeService;

        }

        private string? GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;


        public IActionResult Index()
        {
            return View();
        }

        #region Barang 
        public IActionResult GetDataBarang()
        {
            return PartialView("_DataInfrastrukturGrid");
        }


        [HttpGet]
        public async Task<IActionResult> GetBarangDetails()
        {
            var kodeProyek = GetKodeProyek();
            var data = await _repository.GetAllBarangDetailsAsync();
            return Json(new { data });
        }


        [HttpGet]
        public async Task<IActionResult> CreateBarang()
        {
            try{
            
            ViewBag.Groups = await _repository.GetGroupsAsync();
            ViewBag.Units = await _repository.GetUnitsAsync();
            ViewBag.Tipe = await _repository.GetTipeAsync();
            ViewBag.Merk = await _repository.GetMerkAsync();
            return View();
            
            }catch{
            
                var errormessagegetcreatebarang = $"Terjadi Kesalahan Saat Mengambil Data";
                await _errorHandler.LogErrorManually(errormessagegetcreatebarang, HttpContext);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Mengambil Data", errormessagegetcreatebarang);
                return RedirectToAction(nameof(Index));

            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateBarang(MSInfrastruktur barang, IFormFile GambarFile, int? stok)
        {
            // field yang diisi otomatis
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            // validasi stok ketika jenis = STK
            if (string.Equals(barang.Jenis, "STK", StringComparison.OrdinalIgnoreCase))
            {
                if (stok is null || stok < 0)
                {
                    ModelState.AddModelError("stok", "Stok awal wajib diisi dan tidak boleh negatif untuk jenis STK.");
                }
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                // reload dropdowns
                ViewBag.Groups = await _repository.GetGroupsAsync();
                ViewBag.Units = await _repository.GetUnitsAsync();
                ViewBag.Tipe = await _repository.GetTipeAsync();
                ViewBag.Merk = await _repository.GetMerkAsync();
                return View(barang);
            }

            try
            {
                var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                var user = User.Identity?.Name ?? "System";
                var kodeproyek = GetKodeProyek();
                if (barang.Id == Guid.Empty)
                    barang.Id = Guid.NewGuid();
                barang.KodeProyek = GetKodeProyek();

                // simpan barang
                await _repository.CreateBarangAsync(barang, GambarFile, wwwRootPath, user);

                if (string.Equals(barang.Jenis, "STK", StringComparison.OrdinalIgnoreCase))
                {
                    var saldo = new MSInfrastruktursaldo
                    {
                        Id = Guid.NewGuid(),
                        MsInfraId = barang.Id,
                        NoDokumen = null,              // tidak ada dokumen saat create master
                        Act = "ADD",
                        SaldoAwal = 0,
                        JmlTerima = 0,
                        JmlPakai = 0,
                        SaldoAkhir = (stok ?? 0),
                        UserPenerima = null,
                        UserPemakai = null,
                        WaktuPerubahan = DateTime.Now
                    };

                    _context.MSInfrastruktursaldos.Add(saldo);
                    await _context.SaveChangesAsync();
                }

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                var errorMessageeditbarang = $"Terjadi Kesalahan Saat Menyimpan Data: {ex.Message}";
                await _errorHandler.LogErrorManually(errorMessageeditbarang, HttpContext, ex);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", errorMessageeditbarang);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpGet]
        public async Task<IActionResult> EditBarang(string kode)
        {
            try
            {

                var barang = await _repository.GetBarangByKodeAsync(kode);
                if (barang == null) return NotFound();

                ViewBag.Groups = await _repository.GetGroupsAsync();
                ViewBag.Units = await _repository.GetUnitsAsync();
                ViewBag.Tipe = await _repository.GetTipeAsync();
                ViewBag.Merk = await _repository.GetMerkAsync();

                return View(barang);
            }
            catch
            {
                var errormessagegeteditbarang = $"Terjadi Kesalahan Saat Mengambil Data";
                await _errorHandler.LogErrorManually(errormessagegeteditbarang, HttpContext);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Mengambil Data", errormessagegeteditbarang);
                return RedirectToAction(nameof(Index));
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditBarang(MSInfrastruktur model, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                ViewBag.Groups = await _repository.GetGroupsAsync();
                ViewBag.Units = await _repository.GetUnitsAsync();
                ViewBag.Tipe = await _repository.GetTipeAsync();
                ViewBag.Merk = await _repository.GetMerkAsync();
                return View(model);
            }
            try
            {
                var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                var user = User.Identity?.Name ?? "System";

                await _repository.UpdateBarangAsync(model, GambarFile, wwwRootPath, user);
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                var errorMessageeditbarang = $"Terjadi Kesalahan Saat Menyimpan Data" + ex.Message;
                await _errorHandler.LogErrorManually(errorMessageeditbarang, HttpContext,ex);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", errorMessageeditbarang);
                return View(model);
            }
           
        }



        [HttpPost]
        public async Task<IActionResult> UpdateStatusBarang(Guid id, bool isActive)
        {
            try
            {
                var result = await _repository.UpdateStatusBarangAsync(id, isActive);
                return Json(result);
            }
            catch (Exception ex)
            {
                var errorMessage = $"Terjadi Kesalahan Saat Menyimpan Data" + ex.Message;
                await _errorHandler.LogErrorManually(errorMessage, HttpContext, ex);
                return Json(new { success = false, message = errorMessage });
            }
        }


        [HttpGet]
        public async Task<IActionResult> DetailBarang(Guid id)
        {
            var item = await _context.MSInfrastrukturs
                .AsNoTracking()
                .Where(x => x.Id == id)
                .Select(x => new DetailBarangVM
                {
                    MsInfraId = x.Id,
                    NamaBarang = x.NamaBarang,
                    SatuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.SatuanId && l.Kode == "ISTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault()
                })
                .FirstOrDefaultAsync();

            if (item == null) return NotFound();

            // default periode: bulan berjalan
            var today = DateTime.Today;
            item.PeriodFrom = new DateTime(today.Year, today.Month, 1);
            item.PeriodTo = item.PeriodFrom.AddMonths(1).AddDays(-1);

            return View(item);
        }

        // AJAX: data tabel
        [HttpGet]
        public async Task<IActionResult> GetInfraSaldoHistory(Guid id, DateTime start, DateTime end, string jenis = "ALL")
        {
            var q = _context.MSInfrastruktursaldos
                .AsNoTracking()
                .Where(s => s.MsInfraId == id &&
                            s.WaktuPerubahan >= start.Date &&
                            s.WaktuPerubahan < end.Date.AddDays(1));

            if (!string.IsNullOrWhiteSpace(jenis) && !string.Equals(jenis, "ALL", StringComparison.OrdinalIgnoreCase))
            {
                q = q.Where(s => s.Act == jenis);
            }

            // 1) Ambil raw rows (angka & kode user)
            var rows = await q
                .OrderByDescending(s => s.WaktuPerubahan).ThenByDescending(s => s.Id)
                .Select(s => new
                {
                    TanggalStok = s.WaktuPerubahan,
                    Act = s.Act,
                    NoDokumen = s.NoDokumen,
                    StokSebelum = s.SaldoAwal ?? 0,
                    JmlTerima = s.JmlTerima ?? 0,
                    JmlPakai = s.JmlPakai ?? 0,
                    StokSaatIni = s.SaldoAkhir ?? ((s.SaldoAwal ?? 0) + (s.JmlTerima ?? 0) - (s.JmlPakai ?? 0)),
                    KodePenerima = s.UserPenerima,
                    KodePemakai = s.UserPemakai,
                    WaktuPerubahan = s.WaktuPerubahan
                })
                .ToListAsync();

            // 2) Kumpulkan kode user unik → panggil service untuk dapat nama
            var employeeCodes = rows
                .SelectMany(r => new[] { r.KodePenerima, r.KodePemakai })
                .Where(c => !string.IsNullOrWhiteSpace(c))
                .Distinct()
                .ToList();

            var nameMap = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
            // diasumsikan mengembalikan Dictionary<string, string> { kode -> nama }

            // 3) Bentuk payload final: format tanggal & map nama user
            var data = rows.Select(r => new
            {
                TanggalStok = r.TanggalStok?.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                Act = r.Act,
                NoDokumen = r.NoDokumen,
                StokSebelum = r.StokSebelum,
                JmlTerima = r.JmlTerima,
                JmlPakai = r.JmlPakai,
                StokSaatIni = r.StokSaatIni,
                Penerima = (!string.IsNullOrWhiteSpace(r.KodePenerima) && nameMap.TryGetValue(r.KodePenerima, out var penerima))
                                    ? penerima : r.KodePenerima,
                Pemakai = (!string.IsNullOrWhiteSpace(r.KodePemakai) && nameMap.TryGetValue(r.KodePemakai, out var pemakai))
                                    ? pemakai : r.KodePemakai,
                WaktuPerubahan = r.WaktuPerubahan?.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture)
            });

            return Json(new { data });
        }

        // EXPORT: CSV
        [HttpGet]
        public async Task<IActionResult> ExportInfraSaldoHistory(Guid id, DateTime start, DateTime end, string jenis = "ALL")
        {
            var item = await _context.MSInfrastrukturs.AsNoTracking()
                .Where(i => i.Id == id)
                .Select(i => i.NamaBarang)
                .FirstOrDefaultAsync();
            if (item == null) return NotFound();

            var data = await _context.MSInfrastruktursaldos.AsNoTracking()
                .Where(s => s.MsInfraId == id &&
                            s.WaktuPerubahan >= start.Date &&
                            s.WaktuPerubahan < end.Date.AddDays(1) &&
                            (jenis == "ALL" || s.Act == jenis))
                .OrderBy(s => s.WaktuPerubahan).ThenBy(s => s.Id)
                .ToListAsync();

            using var wb = new XLWorkbook();
            var ws = wb.Worksheets.Add("History");

            var headers = new[]
            {
        "Tanggal Stok","Jenis","No Dokumen","Stok Sebelum","Jml Terima",
        "Jml Pakai","Stok Saat Ini","Penerima","Pemakai","Waktu Perubahan"
    };
            for (int c = 0; c < headers.Length; c++)
                ws.Cell(1, c + 1).Value = headers[c];

            var headerRange = ws.Range(1, 1, 1, headers.Length);
            headerRange.Style.Font.Bold = true;
            headerRange.Style.Fill.BackgroundColor = XLColor.LightGray;
            headerRange.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;

            int r = 2;
            foreach (var s in data)
            {
                var stokAwal = s.SaldoAwal ?? 0m;
                var terima = s.JmlTerima ?? 0m;
                var pakai = s.JmlPakai ?? 0m;
                var stokAkhir = s.SaldoAkhir ?? (stokAwal + terima - pakai);
                var tgl = s.WaktuPerubahan ?? DateTime.MinValue;

                ws.Cell(r, 1).Value = tgl.Date;
                ws.Cell(r, 2).Value = s.Act ?? "";
                ws.Cell(r, 3).Value = s.NoDokumen ?? "";
                ws.Cell(r, 4).Value = stokAwal;
                ws.Cell(r, 5).Value = terima;
                ws.Cell(r, 6).Value = pakai;
                ws.Cell(r, 7).Value = stokAkhir;
                ws.Cell(r, 8).Value = s.UserPenerima ?? "";
                ws.Cell(r, 9).Value = s.UserPemakai ?? "";
                ws.Cell(r, 10).Value = tgl;

                r++;
            }

            ws.Column(1).Style.DateFormat.Format = "dd mmm yyyy";
            ws.Column(10).Style.DateFormat.Format = "dd mmm yyyy HH:mm";
            for (int c = 4; c <= 7; c++)
                ws.Column(c).Style.NumberFormat.Format = "#,##0";

            var lastRow = Math.Max(1, r - 1);
            var tableRange = ws.Range(1, 1, Math.Max(1, lastRow), headers.Length);
            var table = tableRange.CreateTable("TblHistory");
            table.SetShowAutoFilter(true);

            ws.SheetView.FreezeRows(1);
            ws.Columns().AdjustToContents();

            // === PENTING: JANGAN return Stream yang di-dispose ===
            // Simpan ke byte[] lalu return File(bytes,...)
            using var ms = new MemoryStream();
            wb.SaveAs(ms);
            var bytes = ms.ToArray();

            // Sanitize nama file dari karakter ilegal OS
            var safeItem = Regex.Replace(item, @"[^\w\s\-\.\(\)]", "_");
            var fname = $"History_{safeItem}_{DateTime.Now:yyyyMMddHHmm}.xlsx";
            const string contentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            return File(bytes, contentType, fname);
        }
        private static string Csv(string? s)
            => string.IsNullOrEmpty(s) ? "" : $"\"{s.Replace("\"", "\"\"")}\"";

        
        #endregion

        #region Group
        public IActionResult GetDataGroup()
        {
            return PartialView("_DataGroupGrid");
        }

        public async Task<IActionResult> GetGroupDetails()
        {
            var data = await _context.LookupDetails
                .Where(x => x.Kode == "IPRDGR")
                .Select(x => new {
                    kode = x.KodeLookup,
                    kodeLookup = x.KodeLookup,
                    displayLookup = x.DisplayLookup,
                    isActive = x.IsActive
                }).ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextGroupCode()
        {
            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "IPRDGR")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateGroup([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    var errorMessage = "Nama Group tidak boleh kosong";
                    await _errorHandler.LogErrorManually(errorMessage, HttpContext);
                    return Json(new { success = false, message = errorMessage });
                }

                var newKode = await GenerateNextGroupCode();

                var detail = new LookupDetail
                {
                    Kode = "IPRDGR",
                    KodeLookup = newKode,
                    NilaiLookup = newKode,
                    DisplayLookup = model.DisplayLookup.Trim(),
                    IsActive = model.IsActive ?? true
                };

                _context.LookupDetails.Add(detail);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                throw;

            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateGroup([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("DisplayLookup tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "DisplayLookup tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "IPRDGR" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                existing.DisplayLookup = model.DisplayLookup;

                _context.LookupDetails.Update(existing);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleGroupStatus([FromBody] ToggleRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrEmpty(request.kodeLookup))
                {
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "IPRDGR" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                {

                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });

                }
                record.IsActive = !record.IsActive;

                _context.LookupDetails.Update(record);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                throw;
            }
        }

        #endregion

        #region Tipe
        public IActionResult GetDataTipe()
        {
            return PartialView("_TipeGrid");
        }
        public async Task<IActionResult> GetTipeDetails()
        {
            var data = await _context.LookupDetails
                .Where(x => x.Kode == "TPRDTI")
                .Select(x => new {
                    kode = x.KodeLookup,
                    kodeLookup = x.KodeLookup,
                    displayLookup = x.DisplayLookup,
                    isActive = x.IsActive
                }).ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextTipeCode()
        {
            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "TPRDTI")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTipe([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("Nama Merk tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "Nama Merk tidak boleh kosong." });
                }

                var newKode = await GenerateNextTipeCode();

                var detail = new LookupDetail
                {
                    Kode = "TPRDTI",
                    KodeLookup = newKode,
                    NilaiLookup = newKode,
                    DisplayLookup = model.DisplayLookup.Trim(),
                    IsActive = model.IsActive ?? true
                };

                _context.LookupDetails.Add(detail);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTipe([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("Nama Merk tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "Nama Merk tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "TPRDTI" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                existing.DisplayLookup = model.DisplayLookup;

                _context.LookupDetails.Update(existing);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleTipeStatus([FromBody] ToggleRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrEmpty(request.kodeLookup))
                {
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "TPRDTI" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                record.IsActive = !record.IsActive;

                _context.LookupDetails.Update(record);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        #endregion

        #region Merk
        public IActionResult GetDatamerk()
        {
            return PartialView("_MerkGrid");
        }
        public async Task<IActionResult> GetMerkDetails()
        {
            var data = await _context.LookupDetails
                .Where(x => x.Kode == "IPRDMR")
                .Select(x => new {
                    kode = x.KodeLookup,
                    kodeLookup = x.KodeLookup,
                    displayLookup = x.DisplayLookup,
                    isActive = x.IsActive
                }).ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextMerkCode()
        {
            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "IPRDMR")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateMerk([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("Nama Merk tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "Nama Merk tidak boleh kosong." });
                }

                var newKode = await GenerateNextMerkCode();

                var detail = new LookupDetail
                {
                    Kode = "IPRDMR",
                    KodeLookup = newKode,
                    NilaiLookup = newKode,
                    DisplayLookup = model.DisplayLookup.Trim(),
                    IsActive = model.IsActive ?? true
                };

                _context.LookupDetails.Add(detail);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });

            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateMerk([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("Nama Merk tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "Nama Merk tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "IPRDMR" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                existing.DisplayLookup = model.DisplayLookup;

                _context.LookupDetails.Update(existing);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleMerkStatus([FromBody] ToggleRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrEmpty(request.kodeLookup))
                {
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "IPRDMR" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                record.IsActive = !record.IsActive;

                _context.LookupDetails.Update(record);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        #endregion

        #region Satuan

        public IActionResult GetSatuan()
        {
            return PartialView("_SatuanGrid");
        }

        [HttpGet]
        public async Task<IActionResult> GetSatuanDetails()
        {
            var data = await _context.LookupDetails
                .Where(x => x.Kode == "ISTUAN")
                .Select(x => new {
                    kode = x.KodeLookup,
                    kodeLookup = x.KodeLookup,
                    displayLookup = x.DisplayLookup,
                    isActive = x.IsActive
                }).ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextSatuanCode()
        {
            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "ISTUAN")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateSatuan([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("Nama satuan tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "Nama satuan tidak boleh kosong." });
                }

                var newKode = await GenerateNextSatuanCode();

                var detail = new LookupDetail
                {
                    Kode = "ISTUAN",
                    KodeLookup = newKode,
                    NilaiLookup = newKode,
                    DisplayLookup = model.DisplayLookup.Trim(),
                    IsActive = model.IsActive ?? true
                };

                _context.LookupDetails.Add(detail);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSatuan([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("DisplayLookup tidak boleh kosong", HttpContext);
                    return Json(new { success = false, message = "DisplayLookup tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "ISTUAN" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                existing.DisplayLookup = model.DisplayLookup;

                _context.LookupDetails.Update(existing);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleSatuanStatus([FromBody] ToggleRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrEmpty(request.kodeLookup))
                {
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "ISTUAN" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                record.IsActive = !record.IsActive;

                _context.LookupDetails.Update(record);
                await _context.SaveChangesAsync();

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext, ex);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        public class ToggleRequest
        {
            public string kodeLookup { get; set; }
        }

        #endregion

    }
}
