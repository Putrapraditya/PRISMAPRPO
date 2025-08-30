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