using Microsoft.AspNetCore.Mvc;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using PRPO.Middlewares;
using Microsoft.AspNetCore.Authorization;
using ClosedXML.Excel;
using PRPO.Core.Entities.ViewModel;
using System.Globalization;
using System.IO;

namespace PRPO.Controllers
{
    [Authorize]

    public class MsSewaController : Controller
    {
        private readonly AppDbContext _context;
        private readonly ErrorHandlerMiddleware _errorHandler;
        public MsSewaController(AppDbContext context, ErrorHandlerMiddleware errorHandler)
        {
            _context = context;
            _errorHandler = errorHandler;
        }
        public IActionResult Index()
        {
            var data = _context.MsSewas.ToList();
            return View(data);
        }


        #region item
        public IActionResult GetDataItem()
        {
            return PartialView("_DataBarangGrid");
        }

        [HttpGet]
        public IActionResult ImportItem()
        {
            return View(new SewaImportResultViewModel());
        }

        [HttpGet]
        public IActionResult DownloadItemTemplate()
        {
            using var workbook = new XLWorkbook();
            var worksheet = workbook.Worksheets.Add("Template");

            worksheet.Cell(1, 1).Value = "Nama Sewa";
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
                "Template Import Sewa.xlsx");
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ImportItem(IFormFile? file)
        {
            var viewModel = new SewaImportResultViewModel();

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
                    .Where(x => x.Kode == "SPRDGR")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();
                var satuanLookups = await _context.LookupDetails
                    .Where(x => x.Kode == "SSTUAN")
                    .Select(x => new { x.KodeLookup, x.DisplayLookup })
                    .ToListAsync();

                var groupMap = BuildLookupDictionary(groupLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));
                var satuanMap = BuildLookupDictionary(satuanLookups.Select(x => (x.KodeLookup, x.DisplayLookup)));

                var existingKeys = await _context.MsSewas
                    .Select(x => new { x.namaItem, x.GroupId, x.SatuanId })
                    .ToListAsync();
                var existingKeySet = new HashSet<string>(existingKeys.Select(x => StringSanitizer.NormalizeKey(
                    x.namaItem,
                    x.GroupId,
                    x.SatuanId
                )));
                var seenKeys = new HashSet<string>(existingKeySet);

                var user = User.Identity?.Name ?? "System";

                var lastCode = await _context.MsSewas
                    .OrderByDescending(x => x.WaktuDibuat)
                    .Select(x => x.kodeItem)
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
                    var result = new SewaImportRowResult
                    {
                        RowNumber = row.RowNumber(),
                        NamaSewa = row.Cell(1).GetString().Trim(),
                        Group = row.Cell(2).GetString().Trim(),
                        Satuan = row.Cell(3).GetString().Trim(),
                        Harga = TryParseDecimal(row.Cell(4).GetString(), out var hargaValue) ? hargaValue : null
                    };

                    if (IsRowEmpty(result))
                    {
                        continue;
                    }

                    if (string.IsNullOrWhiteSpace(result.NamaSewa))
                    {
                        result.Message = "Nama sewa wajib diisi.";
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
                        result.NamaSewa,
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

                    var kodeItem = $"U{nextNumber:D5}";
                    nextNumber++;

                    var entity = new MsSewa
                    {
                        Id = Guid.NewGuid(),
                        kodeItem = kodeItem,
                        namaItem = result.NamaSewa,
                        GroupId = groupCode,
                        SatuanId = satuanCode,
                        HargaSatuan = result.Harga.Value,
                        DibuatOleh = user,
                        WaktuDibuat = DateTime.Now,
                        IsActive = true
                    };

                    int groupNumber = entity.GroupId.ExtractNumber();
                    int itemNumber = entity.kodeItem.ExtractNumber();
                    entity.KodeCoa = $"{groupNumber}.{itemNumber}";

                    _context.MsSewas.Add(entity);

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

            static bool IsRowEmpty(SewaImportRowResult row)
            {
                return string.IsNullOrWhiteSpace(row.NamaSewa) &&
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
        public async Task<IActionResult> GetItemnDetails()
        {
            var data = await _context.MsSewas
                .Select(x => new
                {
                    x.kodeItem,
                    x.KodeCoa,
                    x.namaItem,
                    x.GroupId,
                    x.SatuanId,
                    x.HargaSatuan,
                    x.IsActive,

                    // Lookup untuk GroupId (UPRDGR)
                    groupDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.GroupId && l.Kode == "SPRDGR")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault(),

                    // Lookup untuk SatuanId (USTUAN)
                    satuanDisplay = _context.LookupDetails
                        .Where(l => l.KodeLookup == x.SatuanId && l.Kode == "SSTUAN")
                        .Select(l => l.DisplayLookup)
                        .FirstOrDefault()
                })
                .ToListAsync();

            return Json(new { data });
        }

        private async Task<string> GenerateNextKodeItemAsync()
        {
            var lastRecord = await _context.MsSewas.OrderByDescending(x => x.WaktuDibuat).FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && lastRecord.kodeItem.StartsWith("U") && int.TryParse(lastRecord.kodeItem.Substring(1), out int lastCode))
            {
                nextNumber = lastCode + 1;
            }

            return "U" + nextNumber.ToString("D5");
        }


        [HttpGet]
        public async Task<IActionResult> CreateItem()
        {
            var groups = await _context.LookupDetails
                .Where(x => x.Kode == "SPRDGR")
                .Select(x => new SelectListItem
                {
                    Value = x.KodeLookup,
                    Text = x.DisplayLookup
                }).ToListAsync();

            var units = await _context.LookupDetails
                .Where(x => x.Kode == "SSTUAN")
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
        public async Task<IActionResult> CreateItem(MsSewa item, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                var groups = await _context.LookupDetails
        .Where(x => x.Kode == "SPRDGR")
        .Select(x => new SelectListItem
        {
            Value = x.KodeLookup,
            Text = x.DisplayLookup
        }).ToListAsync();

                var units = await _context.LookupDetails
                    .Where(x => x.Kode == "SSTUAN")
                    .Select(x => new SelectListItem
                    {
                        Value = x.KodeLookup,
                        Text = x.DisplayLookup
                    }).ToListAsync();

                ViewBag.Groups = groups;   // ✅ Harus IList<SelectListItem>
                ViewBag.Units = units;     // ✅ Bukan string atau object biasa

                return View(item);
            }

            var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            try
            {
                // Generate KodePekerjaan dengan format U00001
                item.kodeItem = await GenerateNextKodeItemAsync();

                // Ambil nomor urut dari GroupId dan KodePekerjaan

                int groupNumber = item.GroupId.ExtractNumber();
                int pekerjaanNumber = item.kodeItem.ExtractNumber();

                // Format KodeCOA = groupNumber.pekerjaanNumber → contoh: 1.3
                item.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

                // Handle upload gambar
                if (GambarFile != null && GambarFile.Length > 0)
                {
                    var result = await FileUploadHelper.UploadFileAsync(GambarFile, wwwRootPath, "uploads/Item");
                    if (result.Success)
                    {
                        item.gambarSewa = result.FilePath;
                    }
                }

                item.Id = Guid.NewGuid();
                item.IsActive = true;
                item.WaktuDibuat = DateTime.Now;
                item.DibuatOleh = User.Identity?.Name ?? "System";

                _context.MsSewas.Add(item);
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
        public async Task<IActionResult> Edititem(string kode)
        {
            var Items = await _context.MsSewas.FirstOrDefaultAsync(p => p.kodeItem == kode);
            if (Items == null)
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

            return View(Items);
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditItem(MsSewa model, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                var groups = await _context.LookupDetails.Where(x => x.Kode == "UPRDGR").ToListAsync();
                var units = await _context.LookupDetails.Where(x => x.Kode == "USTUAN").ToListAsync();

                ViewBag.Groups = new SelectList(groups, "DisplayLookup", "DisplayLookup", model.GroupId);
                ViewBag.Units = new SelectList(units, "DisplayLookup", "DisplayLookup", model.SatuanId);

                return View(model);
            }

            var existing = await _context.MsSewas.AsNoTracking().FirstOrDefaultAsync(x => x.kodeItem == model.kodeItem);
            var wwwRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            try
            {
                existing.namaItem = model.namaItem;
                existing.GroupId = model.GroupId;
                existing.SatuanId = model.SatuanId;
                existing.HargaSatuan = model.HargaSatuan;


                int groupNumber = model.GroupId.ExtractNumber();
                int pekerjaanNumber = model.gambarSewa.ExtractNumber();
                existing.KodeCoa = $"{groupNumber}.{pekerjaanNumber}";

                // Handle upload gambar
                if (GambarFile != null && GambarFile.Length > 0)
                {
                    if (!string.IsNullOrEmpty(existing.gambarSewa))
                    {
                        var oldPath = Path.Combine(wwwRootPath, existing.gambarSewa.TrimStart('/'));
                        if (System.IO.File.Exists(oldPath)) System.IO.File.Delete(oldPath);
                    }

                    var result = await FileUploadHelper.UploadFileAsync(GambarFile, wwwRootPath, "uploads/Item");
                    if (result.Success)
                    {
                        existing.gambarSewa = result.FilePath;
                    }
                }

                existing.DiubahOleh = User.Identity?.Name ?? "System";
                existing.WaktuDiubah = DateTime.Now;

                _context.MsSewas.Update(existing);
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

        [HttpPost]
        public async Task<IActionResult> UpdateStatusItem(Guid id, bool isActive)
        {
            try
            {
                if (id == Guid.Empty)
                {
                    await _errorHandler.LogErrorManually("ID tidak valid.", HttpContext);
                    return Json(new { success = false, message = "ID tidak valid." });
                }

                var Item = await _context.MsSewas.FirstOrDefaultAsync(x => x.Id == id);

                if (Item == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan.", HttpContext);
                    return Json(new { success = false, message = "Data tidak ditemukan." });
                }

                Item.IsActive = !isActive;
                Item.WaktuDiubah = DateTime.Now;

                _context.MsSewas.Update(Item);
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
                .Where(x => x.Kode == "SPRDGR")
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
                .Where(x => x.Kode == "SPRDGR")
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
                    Kode = "SPRDGR",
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
                await _errorHandler.LogErrorManually("Terjadi kesalahan: " + ex.Message, HttpContext,ex);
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
                    .FirstOrDefaultAsync(x => x.Kode == "SPRDGR" && x.KodeLookup == model.KodeLookup);

                if (existing == null)
                {
                    await _errorHandler.LogErrorManually("Data tidak ditemukan.", HttpContext);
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
        public async Task<IActionResult> ToggleGroupStatus([FromBody] ToggleRequest request)
        {
            try
            {
                if (request == null || string.IsNullOrEmpty(request.kodeLookup))
                {
                    await _errorHandler.LogErrorManually("Kode lookup tidak valid.", HttpContext);
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "SPRDGR" && x.KodeLookup == request.kodeLookup);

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
                .Where(x => x.Kode == "SSTUAN")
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
                .Where(x => x.Kode == "SSTUAN")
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
                    return Json(new { success = false, message = "Nama satuan tidak boleh kosong." });
                }

                var newKode = await GenerateNextSatuanCode();

                var detail = new LookupDetail
                {
                    Kode = "SSTUAN",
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
                    return Json(new { success = false, message = "DisplayLookup tidak boleh kosong." });
                }

                var existing = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "SSTUAN" && x.KodeLookup == model.KodeLookup);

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
                    return Json(new { success = false, message = "Kode lookup tidak valid." });
                }

                var record = await _context.LookupDetails
                    .FirstOrDefaultAsync(x => x.Kode == "SSTUAN" && x.KodeLookup == request.kodeLookup);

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
