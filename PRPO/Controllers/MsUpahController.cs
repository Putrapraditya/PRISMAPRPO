using Microsoft.AspNetCore.Mvc;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using Azure.Core;
using PRPO.Middlewares;
using Microsoft.AspNetCore.Authorization;
using ClosedXML.Excel;
using PRPO.Core.Entities.ViewModel;
using System.Globalization;
using System.IO;

namespace PRPO.Controllers
{
    [Authorize]

    public class MsUpahController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ErrorHandlerMiddleware _errorHandler;

        public MsUpahController(AppDbContext context, ErrorHandlerMiddleware errorHandler)
        {
            _context = context;
            _errorHandler = errorHandler;
        }

        public IActionResult Index()
        {
            var data = _context.MsUpahs.ToList();
            return View(data);
        }

        #region Pekerjaan
        public IActionResult GetDataPekerjaan()
        {
            var data = _context.MsUpahs.ToList();
            return PartialView("_DataPekerjaanGrid", data);
        }

        [HttpGet]
        public IActionResult ImportPekerjaan()
        {
            return View(new UpahImportResultViewModel());
        }

        [HttpGet]
        public IActionResult DownloadPekerjaanTemplate()
        {
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Template");

            worksheet.Cell(1, 1).Value = "Nama Pekerjaan";
            worksheet.Cell(1, 2).Value = "Group";
            worksheet.Cell(1, 3).Value = "Satuan";
            worksheet.Cell(1, 4).Value = "Harga";

            worksheet.Columns().AdjustToContents();

            using var stream = new MemoryStream();
            workbook.SaveAs(stream);
            stream.Position = 0;

            return File(
                stream.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                "Template Import Upah.xlsx");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportPekerjaan(IFormFile? file)
        {
            var viewModel = new UpahImportResultViewModel();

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
                    .Where(x => x.Kode == "UPRDGR")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();
                var satuanLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "USTUAN")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();

                var groupMap = BuildLookupDictionary(groupLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));
                var satuanMap = BuildLookupDictionary(satuanLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));

                var existingKeys = await _context.MsUpahs
                    .Select(x => new { x.NamaPekerjaan, x.GroupId, x.SatuanId })
                    .ToListAsync();
                var existingKeySet = new HashSet<string>(existingKeys.Select(x => StringSanitizer.NormalizeKey(
                    x.NamaPekerjaan,
                    x.GroupId,
                    x.SatuanId
                )));
                var seenKeys = new HashSet<string>(existingKeySet);

                var user = User.Identity?.Name ?? "System";

                var lastCode = await _context.MsUpahs
                    .OrderByDescending(x => x.WaktuDibuat)
                    .Select(x => x.KodePekerjaan)
                    .FirstOrDefaultAsync();

                int nextNumber = 1;
                if (!string.IsNullOrEmpty(lastCode) &&
                    lastCode.StartsWith("U", StringComparison.OrdinalIgnoreCase) &&
                    int.TryParse(lastCode.Substring(1), out var lastNumeric))
                {
                    nextNumber = lastNumeric + 1;
                }

                bool hasInsert = false;

                foreach (var row in rows)
                {
                    var result = new UpahImportRowResult
                    {
                        RowNumber = row.RowNumber(),
                        NamaPekerjaan = row.Cell(1).GetString().Trim(),
                        Group = row.Cell(2).GetString().Trim(),
                        Satuan = row.Cell(3).GetString().Trim(),
                        Harga = TryParseDecimal(row.Cell(4).GetString(), out var hargaValue) ? hargaValue : null
                    };

                    if (IsRowEmpty(result))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.NamaPekerjaan))
                    {
                        result.Message = "Nama pekerjaan wajib diisi.";
                        viewModel.Rows.Add(result);
                        continue;
                    }

                    if (!result.Harga.HasValue)
                    {
                        result.Message = "Harga tidak valid.";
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

                    var key = StringSanitizer.NormalizeKey(
                        result.NamaPekerjaan,
                        groupCode,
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

                    var kodePekerjaan = $"U{nextNumber:D5}";
                    nextNumber++;

                    var entity = new MsUpah
                    {
                        Id = Guid.NewGuid(),
                        KodePekerjaan = kodePekerjaan,
                        NamaPekerjaan = result.NamaPekerjaan,
                        GroupId = groupCode,
                        SatuanId = satuanCode,
                        HargaSatuan = result.Harga.Value,
                        DibuatOleh = user,
                        WaktuDibuat = DateTime.Now,
                        IsActive = true
                    };

                    int groupNumber = entity.GroupId.ExtractNumber();
                    int pekerjaanNumber = entity.KodePekerjaan.ExtractNumber();
                    entity.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

                    _context.MsUpahs.Add(entity);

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

            static bool IsRowEmpty(UpahImportRowResult row)
            {
                return string.IsNullOrWhiteSpace(row.NamaPekerjaan) &&
                       string.IsNullOrWhiteSpace(row.Group) &&
                       string.IsNullOrWhiteSpace(row.Satuan) &&
                       !row.Harga.HasValue;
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
        }

        [HttpGet]
        public async Task<IActionResult> GetPekerjaanDetails()
        {
            var data = await _context.MsUpahs
                .Select(x => new
                {
                    x.KodePekerjaan,
                    x.KodeCoa,
                    x.NamaPekerjaan,
                    x.GroupId,
                    x.SatuanId,
                    x.HargaSatuan,
                    x.IsActive,

                    // Lookup untuk GroupId (UPRDGR)
                    groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.GroupId && l.Kode == "UPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),

                    // Lookup untuk SatuanId (USTUAN)
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.SatuanId && l.Kode == "USTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextKodePekerjaanAsync()
        {
            var lastRecord = await _context.MsUpahs.OrderByDescending(x => x.WaktuDibuat).FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && lastRecord.KodePekerjaan.StartsWith("U") && int.TryParse(lastRecord.KodePekerjaan.Substring(1), out int lastCode))
            {
                nextNumber = lastCode + 1;
            }

            return "U" + nextNumber.ToString("D5");
        }

        [HttpGet]
        public async Task<IActionResult> CreatePekerjaan()
        {
            var groups = await _context.LookupDetails
                .Where(x => x.Kode == "UPRDGR")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            var units = await _context.LookupDetails
                .Where(x => x.Kode == "USTUAN")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            ViewBag.Groups = groups;   // ✅ Harus IList<SelectListItem>
            ViewBag.Units = units;     // ✅ Bukan string atau object biasa
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreatePekerjaan(MsUpah pekerjaan, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                var groups = await _context.LookupDetails
             .Where(x => x.Kode == "UPRDGR")
             .Select(x => new SelectListItem
             {
                 Value = x.KodeLookup,
                 Text = x.DisplayLookup
             }).ToListAsync();

                var units = await _context.LookupDetails
                    .Where(x => x.Kode == "USTUAN")
                    .Select(x => new SelectListItem
                    {
                        Value = x.KodeLookup,
                        Text = x.DisplayLookup
                    }).ToListAsync();

                ViewBag.Groups = groups;   // ✅ Harus IList<SelectListItem>
                ViewBag.Units = units;

                return View(pekerjaan);
            }
            var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            try
            {
                // Generate KodePekerjaan dengan format U00001
                pekerjaan.KodePekerjaan = await GenerateNextKodePekerjaanAsync();

                // Ambil nomor urut dari GroupId dan KodePekerjaan

                int groupNumber = pekerjaan.GroupId.ExtractNumber();
                int pekerjaanNumber = pekerjaan.KodePekerjaan.ExtractNumber();

                // Format KodeCOA = groupNumber.pekerjaanNumber → contoh: 1.3
                pekerjaan.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

                // Handle upload gambar
                if (GambarFile != null && GambarFile.Length > 0)
                {
                    var result = await FileUploadHelper.UploadFileAsync(GambarFile, wwwRootPath, "uploads/pekerjaan");
                    if (result.Success)
                    {
                        pekerjaan.gambarpekerjaan = result.FilePath;
                    }
                }

                pekerjaan.Id = Guid.NewGuid();
                pekerjaan.IsActive = true;
                pekerjaan.WaktuDibuat = DateTime.Now;
                pekerjaan.DibuatOleh = User.Identity?.Name ?? "System";

                _context.MsUpahs.Add(pekerjaan);
                await _context.SaveChangesAsync();
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                var errorMessageeditbarang = $"Terjadi Kesalahan Saat Menyimpan Data" + ex.Message;
                await _errorHandler.LogErrorManually(errorMessageeditbarang, HttpContext, ex);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", errorMessageeditbarang);
                return RedirectToAction(nameof(Index));

            }
        }

        [HttpGet]
        public async Task<IActionResult> EditPekerjaan(string kode)
        {
            var pekerjaan = await _context.MsUpahs.FirstOrDefaultAsync(p => p.KodePekerjaan == kode);
            if (pekerjaan == null)
                return NotFound();

            var groups = await _context.LookupDetails
               .Where(x => x.Kode == "UPRDGR")
               .Select(x => new SelectListItem
               {
                   Value = x.KodeLookup,
                   Text = x.DisplayLookup
               }).ToListAsync();

            var units = await _context.LookupDetails
                .Where(x => x.Kode == "USTUAN")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            ViewBag.Groups = groups;   // ✅ Harus IList<SelectListItem>
            ViewBag.Units = units;     // ✅ Bukan string atau object biasa

            return View(pekerjaan);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditPekerjaan(MsUpah model, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                var groups = await _context.LookupDetails.Where(x => x.Kode == "UPRDGR").ToListAsync();
                var units = await _context.LookupDetails.Where(x => x.Kode == "USTUAN").ToListAsync();

                ViewBag.Groups = new SelectList(groups, "DisplayLookup", "DisplayLookup", model.GroupId);
                ViewBag.Units = new SelectList(units, "DisplayLookup", "DisplayLookup", model.SatuanId);

                return View(model);
            }

            var existing = await _context.MsUpahs.AsNoTracking().FirstOrDefaultAsync(x => x.KodePekerjaan == model.KodePekerjaan);
            var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            try
            {
                existing.NamaPekerjaan = model.NamaPekerjaan;
                existing.GroupId = model.GroupId;
                existing.SatuanId = model.SatuanId;
                existing.HargaSatuan = model.HargaSatuan;


                int groupNumber = model.GroupId.ExtractNumber();
                int pekerjaanNumber = model.KodePekerjaan.ExtractNumber();
                existing.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

                // Handle upload gambar
                if (GambarFile != null && GambarFile.Length > 0)
                {
                    if (!string.IsNullOrEmpty(existing.gambarpekerjaan))
                    {
                        var oldPath = Path.Combine(wwwRootPath, existing.gambarpekerjaan.TrimStart('/'));
                        if (System.IO.File.Exists(oldPath)) System.IO.File.Delete(oldPath);
                    }

                    var result = await FileUploadHelper.UploadFileAsync(GambarFile, wwwRootPath, "uploads/pekerjaan");
                    if (result.Success)
                    {
                        existing.gambarpekerjaan = result.FilePath;
                    }
                }

                existing.DiubahOleh = User.Identity?.Name ?? "System";
                existing.WaktuDiubah = DateTime.Now;

                _context.MsUpahs.Update(existing);
                await _context.SaveChangesAsync();
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");

                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                var errorMessageeditbarang = $"Terjadi Kesalahan Saat Menyimpan Data" + ex.Message;
                await _errorHandler.LogErrorManually(errorMessageeditbarang, HttpContext, ex);
                NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", errorMessageeditbarang);
                return View(model);
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateStatuspekerjaan(Guid id, bool isActive)
        {
            try
            {
                if (id == Guid.Empty)
                {
                    await _errorHandler.LogErrorManually("ID tidak valid.", HttpContext);
                    return Json(new { success = false, message = "ID tidak valid." });
                }

                var upah = await _context.MsUpahs.FirstOrDefaultAsync(x => x.Id == id);

                if (upah == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan.", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                upah.IsActive = !isActive;
                upah.WaktuDiubah = DateTime.Now;

                _context.MsUpahs.Update(upah);
                await _context.SaveChangesAsync();

                return Json(new { success = true, message = "Status berhasil diperbarui." });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually(ex.Message, HttpContext);
                return Json(new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }

        #endregion

        #region Group
        public IActionResult GetDataGroup()
        {
            return PartialView("_DataGroupGrid");
        }

        public async Task<IActionResult> GetGroupDetails()
        {
            var data = await _context.LookupDetails
                .Where(x => x.Kode == "UPRDGR")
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
                .Where(x => x.Kode == "UPRDGR")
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
                    await _errorHandler.LogErrorManually("Nama Group tidak boleh kosong.", HttpContext);
                    return Json(new { success = false, message = "Nama Group tidak boleh kosong." });
                }

                var newKode = await GenerateNextGroupCode();

                var detail = new LookupDetail
                {
                    Kode = "UPRDGR",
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
        public async Task<IActionResult> UpdateGroup([FromBody] LookupDetail model)
        {
            try
            {
                if (model == null || string.IsNullOrEmpty(model.DisplayLookup))
                {
                    await _errorHandler.LogErrorManually("DisplayLookup tidak boleh kosong.", HttpContext);
                    return Json(new { success = false, message = "DisplayLookup tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "UPRDGR" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                    return Json(new { success = false, message = "Data tidak ditemukan." });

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
                    .FirstOrDefaultAsync(x => x.Kode == "UPRDGR" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                    return Json(new { success = false, message = "Data tidak ditemukan." });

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
                .Where(x => x.Kode == "USTUAN")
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
                .Where(x => x.Kode == "USTUAN")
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
                    await _errorHandler.LogErrorManually("Nama satuan tidak boleh kosong.", HttpContext);
                    return Json(new { success = false, message = "Nama satuan tidak boleh kosong." });
                }

                var newKode = await GenerateNextSatuanCode();

                var detail = new LookupDetail
                {
                    Kode = "USTUAN",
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
                     await _errorHandler.LogErrorManually("DisplayLookup tidak boleh kosong.", HttpContext);
                    return Json(new { success = false, message = "DisplayLookup tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "USTUAN" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                    return Json(new { success = false, message = "Data tidak ditemukan." });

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
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid.", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "USTUAN" && x.KodeLookup == request.kodeLookup);

                if (record == null)
                    return Json(new { success = false, message = "Data tidak ditemukan." });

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