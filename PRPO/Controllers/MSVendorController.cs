using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using PRPO.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;


namespace PRPO.Controllers
{
    [Authorize]

    [Route("MSVendor")]

    public class MSVendorController : Controller
    {
        private readonly AppDbContext _context;

        public MSVendorController( AppDbContext context) {
            _context = context;
        }


        public ActionResult Index() {

            return View();
        }

        [HttpGet("ListDAtaMsVendor")]
        public async Task<IActionResult> List() 
        {
            var data = await _context.MSVendors
                .OrderByDescending(x => x.WaktuDibuat)
                .ToListAsync();
            return Json(new { data });
    
        }

        [HttpGet("CreateVendor")]
        public async Task<IActionResult> Create() {
            return View();
        }

        [HttpPost("CreateVendor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(MSVendor model)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                                       .SelectMany(v => v.Errors)
                                       .Select(e => e.ErrorMessage)
                                       .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return View(model);
            }

            var vendor = new MSVendor
            {
                Id = Guid.NewGuid(),
                NoVendor = GenerateVendorCode(), // Fungsi untuk generate kode vendor
                NameVendor = model.NameVendor,
                NoTelp = model.NoTelp,
                Email = model.Email,
                Alamat = model.Alamat,
                BankName = model.BankName,
                NoRek = model.NoRek,
                NameRek = model.NameRek,
                PIC = model.PIC,
                NoTelpPic = model.NoTelpPic,
                EmailPIC = model.EmailPIC,
                IsActive = true,
                DibuatOleh = User.Identity?.Name ?? "System",
                WaktuDibuat = DateTime.Now
            };

            _context.MSVendors.Add(vendor);
            await _context.SaveChangesAsync();

            return RedirectToAction("Index"); // Arahkan ke halaman daftar vendor
        }

        private string GenerateVendorCode()
        {

            string prefix = "VDR";
            int lastNumber = _context.MSVendors
                .Where(v => v.NoVendor.StartsWith(prefix))
                .Count();

            return $"{prefix}{(lastNumber + 1):D3}";
        }


        [HttpGet("EditVendor/{id}")]
        public async Task<IActionResult> Edit(Guid id)
        {
            var vendor = await _context.MSVendors
                .FirstOrDefaultAsync(v => v.Id == id);

            if (vendor == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Data Tidak Ditemukan");
                return RedirectToAction("Index");
            }

            return View(vendor);
        }
        [HttpPost("UpdateVendor")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateVendor(MSVendor vendor)
        {
            if (!ModelState.IsValid)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Validasi Gagal");
                return View("Edit", vendor);
            }

            var existingVendor = await _context.MSVendors
                .FirstOrDefaultAsync(v => v.Id == vendor.Id);

            if (existingVendor == null)
            {
                NotificationHelper.SetNotification(TempData, "error", "error", "Data Tidak Ditemukan");
                return RedirectToAction("Index");
            }

            // Update semua field yang bisa diedit
            existingVendor.NameVendor = vendor.NameVendor;
            existingVendor.NoTelp = vendor.NoTelp;
            existingVendor.Email = vendor.Email;
            existingVendor.Alamat = vendor.Alamat;
            existingVendor.BankName = vendor.BankName;
            existingVendor.NoRek = vendor.NoRek;
            existingVendor.NameRek = vendor.NameRek;
            existingVendor.PIC = vendor.PIC;
            existingVendor.NoTelpPic = vendor.NoTelpPic;
            existingVendor.EmailPIC = vendor.EmailPIC;
            existingVendor.IsActive = vendor.IsActive;

            // Update informasi editor
            existingVendor.WaktuEdit = DateTime.Now;
            existingVendor.DieditOleh = User.Identity?.Name ?? "System";

            _context.MSVendors.Update(existingVendor);
            await _context.SaveChangesAsync();

            NotificationHelper.SetNotification(TempData, "success", "success", "Data Berhasil Diupdate");
            return RedirectToAction("Index");
        }
    }
}
