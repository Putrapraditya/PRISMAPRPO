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
using PRPO.Core.Entities.ViewModel;
using System.IO;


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
        public IActionResult ImportBarang()
        {
            return View(new InfraImportResultViewModel());
        }

        [HttpGet]
        public IActionResult DownloadTemplateBarang()
        {
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Template");

            worksheet.Cell(1, 1).Value = "Nama Barang";
            worksheet.Cell(1, 2).Value = "Group";
            worksheet.Cell(1, 3).Value = "Tipe";
            worksheet.Cell(1, 4).Value = "Merk";
            worksheet.Cell(1, 5).Value = "Satuan";
            worksheet.Cell(1, 6).Value = "Harga";
            worksheet.Cell(1, 7).Value = "Stock (Y/N)";
            worksheet.Cell(1, 8).Value = "Stock Awal";

            worksheet.Cell(3, 1).Value = "Note :";
            worksheet.Cell(4, 1).Value = "Kolom Stock diisi Y / N.";
            worksheet.Cell(5, 1).Value = "Jika diisi Y, kolom Stock Awal wajib diisi.";

            worksheet.Range(3, 1, 3, 8).Merge();
            worksheet.Range(4, 1, 4, 8).Merge();
            worksheet.Range(5, 1, 5, 8).Merge();
            worksheet.Range(3, 1, 5, 8).Style.Alignment.SetHorizontal(XLAlignmentHorizontalValues.Left);

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "TemplateMasterInfrastruktur.xlsx");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportBarang(IFormFile? file)
        {
            var viewModel = new InfraImportResultViewModel();

            if (file == null || file.Length == 0)
            {
                viewModel.ErrorMessage = "File wajib diunggah.";
                return View(viewModel);
            }

            try
            {
                using var stream = new MemoryStream();
                await file.CopyToAsync(stream);
                stream.Position = 0;

                using var workbook = new XLWorkbook(stream);
                var worksheet = workbook.Worksheet(1);
                var usedRange = worksheet.RangeUsed();

                if (usedRange == null)
                {
                    viewModel.ErrorMessage = "File tidak memiliki data.";
                    return View(viewModel);
                }

                var rows = usedRange.RowsUsed().Skip(1).ToList();
                if (!rows.Any())
                {
                    viewModel.ErrorMessage = "File tidak memiliki data.";
                    return View(viewModel);
                }

                var groupLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "IPRDGR")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();
                var tipeLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "TPRDTI")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();
                var merkLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "IPRDMR")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();
                var satuanLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "ISTUAN")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();

                var groupMap = BuildLookupDictionary(groupLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));
                var tipeMap = BuildLookupDictionary(tipeLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));
                var merkMap = BuildLookupDictionary(merkLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));
                var satuanMap = BuildLookupDictionary(satuanLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));

                var existingKeys = await _context.MSInfrastrukturs
                    .Select(x => new { x.NamaBarang, x.GroupId, x.TipeId, x.MerkId, x.SatuanId })
                    .ToListAsync();
                var existingKeySet = new HashSet<string>(existingKeys.Select(x => StringSanitizer.NormalizeKey(
                    x.NamaBarang,
                    x.GroupId,
                    x.TipeId,
                    x.MerkId,
                    x.SatuanId
                )));
                var seenKeys = new HashSet<string>(existingKeySet);

                var kodeProyek = GetKodeProyek();
                var user = User.Identity?.Name ?? "System";

                var lastCode = await _context.MSInfrastrukturs
                    .OrderByDescending(x => x.KodeBarang)
                    .Select(x => x.KodeBarang)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(lastCode) &&
                    lastCode.StartsWith("I", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(lastCode.Substring(1), out var lastNumeric))
                {
                    nextNumber = lastNumeric + 1;
                }

                bool hasInsert = false;
                foreach (var row in rows)
                {
                    var firstCellText = row.Cell(1).GetString().Trim();
                    if (string.Equals(firstCellText, "Note :", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(firstCellText, "Kolom Stock diisi Y / N.", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(firstCellText, "Jika diisi Y, kolom Stock Awal wajib diisi.", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var stockText = row.Cell(7).GetString().Trim();
                    var stockAwalText = row.Cell(8).GetString().Trim();

                    var result = new InfraImportRowResult
                    {
                        RowNumber = row.RowNumber(),
                        NamaBarang = row.Cell(1).GetString().Trim(),
                        Group = row.Cell(2).GetString().Trim(),
                        Tipe = row.Cell(3).GetString().Trim(),
                        Merk = row.Cell(4).GetString().Trim(),
                        Satuan = row.Cell(5).GetString().Trim(),
                        Harga = TryParseDecimal(row.Cell(6).GetString(), out var hargaValue) ? hargaValue : null,
                        Stock = stockText.ToUpperInvariant()
                    };

                    if (IsRowEmpty(result))
                    {
                        continue;
                    }

                    if (!TryParseInt(stockAwalText, out var stockAwalValue))
                    {
                        result.Message = "Stock Awal tidak valid.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    result.StockAwal = stockAwalValue;

                    if (!result.Harga.HasValue)
                    {
                        result.Message = "Harga tidak valid.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.NamaBarang))
                    {
                        result.Message = "Nama Barang wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.Group))
                    {
                        result.Message = "Group wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }
                    if (!TryResolveLookup(groupMap, result.Group, out var groupCode))
                    {
                        result.Message = $"Group '{result.Group}' tidak ditemukan.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.Tipe))
                    {
                        result.Message = "Tipe wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }
                    if (!TryResolveLookup(tipeMap, result.Tipe, out var tipeCode))
                    {
                        result.Message = $"Tipe '{result.Tipe}' tidak ditemukan.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.Merk))
                    {
                        result.Message = "Merk wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }
                    if (!TryResolveLookup(merkMap, result.Merk, out var merkCode))
                    {
                        result.Message = $"Merk '{result.Merk}' tidak ditemukan.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.Satuan))
                    {
                        result.Message = "Satuan wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }
                    if (!TryResolveLookup(satuanMap, result.Satuan, out var satuanCode))
                    {
                        result.Message = $"Satuan '{result.Satuan}' tidak ditemukan.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.Stock))
                    {
                        result.Message = "Stock wajib diisi dengan Y atau N.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    var stockNormalized = result.Stock.ToUpperInvariant();
                    if (stockNormalized != "Y" && stockNormalized != "N")
                    {
                        result.Message = "Kolom Stock hanya boleh berisi Y atau N.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.Equals(stockNormalized, "N", StringComparison.OrdinalIgnoreCase) && result.StockAwal.HasValue)
                    {
                        result.StockAwal = null;
                    }

                    var key = StringSanitizer.NormalizeKey(
                        result.NamaBarang,
                        groupCode,
                        tipeCode,
                        merkCode,
                        satuanCode
                    );

                    if (seenKeys.Contains(key))
                    {
                        result.IsDuplicate = true;
                        result.Message = existingKeySet.Contains(key)
                            ? "Data sudah ada di sistem."
                            : "Data duplikat pada file.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (string.Equals(stockNormalized, "Y", StringComparison.OrdinalIgnoreCase) && !result.StockAwal.HasValue)
                    {
                        result.Message = "Stock Awal wajib diisi jika Stock = Y.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    var kodeBarang = $"I{nextNumber:D5}";
                    nextNumber++;

                    var entity = new MSInfrastruktur
                    {
                        Id = Guid.NewGuid(),
                        KodeBarang = kodeBarang,
                        NamaBarang = result.NamaBarang,
                        GroupId = groupCode,
                        TipeId = tipeCode,
                        MerkId = merkCode,
                        SatuanId = satuanCode,
                        HargaSatuan = result.Harga.Value,
                        DibuatOleh = user,
                        WaktuDibuat = DateTime.Now,
                        IsActive = true,
                        KodeProyek = kodeProyek
                    };

                    int groupNumber = entity.GroupId.ExtractNumber();
                    int barangNumber = entity.KodeBarang.ExtractNumber();
                    entity.KodeCoa = $"{groupNumber}.{barangNumber}";

                    var jenis = string.Equals(stockNormalized, "Y", StringComparison.OrdinalIgnoreCase) ? "STK" : "NSTK";
                    entity.Jenis = jenis;

                    _context.MSInfrastrukturs.Add(entity);

                    if (string.Equals(jenis, "STK", StringComparison.OrdinalIgnoreCase))
                    {
                        var saldo = new MSInfrastruktursaldo
                        {
                            Id = Guid.NewGuid(),
                            MsInfraId = entity.Id,
                            Act = "ADD",
                            SaldoAwal = result.StockAwal ?? 0,
                            JmlTerima = 0,
                            JmlPakai = 0,
                            SaldoAkhir = result.StockAwal ?? 0,
                            WaktuPerubahan = DateTime.Now
                        };

                        _context.MSInfrastruktursaldos.Add(saldo);
                    }

                    seenKeys.Add(key);
                    result.Inserted = true;
                    result.Message = "Berhasil diimport.";
                    viewModel.Rows.Add(result);
                    hasInsert = true;
                }

                if (hasInsert)
                {
                    await _context.SaveChangesAsync();
                    NotificationHelper.SetNotification(TempData, "success", "Import selesai", $"Berhasil mengimpor {viewModel.InsertedCount} data baru.");
                }
                else if (!viewModel.Rows.Any())
                {
                    viewModel.ErrorMessage = "Tidak ada baris valid yang diproses.";
                }
            }
            catch (Exception ex)
            {
                var message = $"Gagal memproses file: {ex.Message}";
                viewModel.ErrorMessage = message;
                await _errorHandler.LogErrorManually(message, HttpContext, ex);
            }

            return View(viewModel);

            static bool IsRowEmpty(InfraImportRowResult row)
            {
                return string.IsNullOrWhiteSpace(row.NamaBarang) &&
                       string.IsNullOrWhiteSpace(row.Group) &&
                       string.IsNullOrWhiteSpace(row.Tipe) &&
                       string.IsNullOrWhiteSpace(row.Merk) &&
                       string.IsNullOrWhiteSpace(row.Satuan) &&
                       !row.Harga.HasValue &&
                       string.IsNullOrWhiteSpace(row.Stock) &&
                       !row.StockAwal.HasValue;
            }

            static bool TryResolveLookup(Dictionary<string, string> map, string value, out string code)
            {
                var key = StringSanitizer.NormalizeText(value);
                if (string.IsNullOrEmpty(key))
                {
                    code = string.Empty;
                    return false;
                }

                return map.TryGetValue(key, out code);
            }

            static Dictionary<string, string> BuildLookupDictionary(IEnumerable<(string Code, string Display)> source)
            {
                var dictionary = new Dictionary<string, string>();
                foreach (var (code, display) in source)
                {
                    var codeKey = StringSanitizer.NormalizeText(code);
                    if (!string.IsNullOrEmpty(codeKey) && !dictionary.ContainsKey(codeKey))
                    {
                        dictionary[codeKey] = code;
                    }

                    var displayKey = StringSanitizer.NormalizeText(display);
                    if (!string.IsNullOrEmpty(displayKey) && !dictionary.ContainsKey(displayKey))
                    {
                        dictionary[displayKey] = code;
                    }
                }

                return dictionary;
            }

            static bool TryParseDecimal(string? text, out decimal value)
            {
                value = 0m;
                if (string.IsNullOrWhiteSpace(text))
                {
                    return false;
                }

                var styles = NumberStyles.Number | NumberStyles.AllowCurrencySymbol;
                if (decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out value))
                {
                    return true;
                }

                return decimal.TryParse(text, styles, new CultureInfo("id-ID"), out value);
            }

            static bool TryParseInt(string? text, out int? value)
            {
                value = null;
                if (string.IsNullOrWhiteSpace(text))
                {
                    return true;
                }

                var normalized = text.Replace(".", string.Empty).Replace(",", ".");
                if (decimal.TryParse(normalized, NumberStyles.Number | NumberStyles.AllowCurrencySymbol, CultureInfo.InvariantCulture, out var decimalValue))
                {
                    value = (int)Math.Round(decimalValue, MidpointRounding.AwayFromZero);
                    return true;
                }

                return false;
            }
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
