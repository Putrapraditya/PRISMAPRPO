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


        public MSInfrastrukturController(AppDbContext context, IConfiguration configuration, DocumentNumberHelper documentNumberHelper, ErrorHandlerMiddleware errorHandler, IInfrastrukturRepository repository)
        {
            _context = context;
            _configuration = configuration;
            _documentNumberHelper = documentNumberHelper;
            _errorHandler = errorHandler;
            _repository = repository;

        }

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
        public async Task<IActionResult> CreateBarang(MSInfrastruktur barang, IFormFile GambarFile)
        {
            ModelState.Remove("KodeCoa");
            ModelState.Remove("GambarFile");

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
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

                await _repository.CreateBarangAsync(barang, GambarFile, wwwRootPath, user);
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
