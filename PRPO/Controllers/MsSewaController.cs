using Microsoft.AspNetCore.Mvc;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using PRPO.Middlewares;
using Microsoft.AspNetCore.Authorization;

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
