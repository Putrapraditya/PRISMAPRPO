using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;
using System.Reflection.PortableExecutable;

namespace PRPO.Controllers
{
    [Authorize]

    public class MsTerminController : Controller
    {
        private readonly AppDbContext _context;

        public MsTerminController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var terminList = await _context.Set<MsTerminHdr>()
                                           .Include(t => t.TerminDtls)
                                           .ToListAsync();
            return View(terminList);
        }
        [HttpGet("new-guid")]
        public IActionResult GetNewGuid()
        {
            return Json(new { guid = Guid.NewGuid() });
        }

        [HttpGet]
        public async Task<IActionResult> TerminDetail(Guid? id)
        {
            if (id == null || id == Guid.Empty)
            {
                return View(new MsTerminHdr());
            }

            var terminHdr = await _context.MsTerminHdrs
                                          .Include(t => t.TerminDtls)
                                          .FirstOrDefaultAsync(t => t.Id == id);

            if (terminHdr == null) return NotFound();

            return View(terminHdr);
        }

        [HttpPost]
        public async Task<IActionResult> Create(MsTerminHdr model)
        {
            var totalPersen = model.TerminDtls.Sum(d => d.PersenTermin);
            if (totalPersen > 100)
            {
                TempData["ErrorMessage"] = "Total Persen Termin tidak boleh lebih dari 100%";
                return View("TerminDetail", model);
            }
            model.Id = Guid.NewGuid();
            model.WaktuDibuat = DateTime.Now;
            model.Kode = GenerateKodeTermin().ToString();
            model.DibuatOleh = "admin"; // bisa diganti sesuai login user

            // Set idTerminHdr untuk setiap TerminDtl
            foreach (var dtl in model.TerminDtls)
            {
                dtl.Id = Guid.NewGuid();
                dtl.IdTerminHdr = model.Id;
            }

            _context.MsTerminHdrs.Add(model);
            await _context.SaveChangesAsync();

            return RedirectToAction("Index");
        }

        [HttpPost]
        public async Task<IActionResult> Update(MsTerminHdr model)
        {
            var totalPersen = model.TerminDtls.Sum(d => d.PersenTermin);
            if (totalPersen > 100)
            {
                TempData["ErrorMessage"] = "Total Persen Termin tidak boleh lebih dari 100%";
                return View("TerminDetail", model);
            }
            var existingHdr = await _context.MsTerminHdrs
                                            .Include(h => h.TerminDtls)
                                            .FirstOrDefaultAsync(h => h.Id == model.Id);

            if (existingHdr == null) return NotFound();

            // Update header fields
            existingHdr.NamaTermin = model.NamaTermin;
            existingHdr.Status = model.Status;
            existingHdr.WaktuDiedit = DateTime.Now;
            existingHdr.DieditOleh = "admin"; // ganti sesuai user login

            // Hapus detail lama
            var oldDtls = await _context.MsTerminDtls
                                        .Where(d => d.IdTerminHdr == model.Id)
                                        .ToListAsync();

            _context.MsTerminDtls.RemoveRange(oldDtls);

            // Tambahkan detail baru
            foreach (var dtl in model.TerminDtls)
            {
                dtl.Id = Guid.NewGuid();
                dtl.IdTerminHdr = model.Id;
                _context.MsTerminDtls.Add(dtl);
            }

            // Update JumlahTermin berdasarkan jumlah detail yang diinput
            existingHdr.JumlahTermin = model.TerminDtls?.Count ?? 0;

            await _context.SaveChangesAsync();
            return RedirectToAction("Index");
        }

        private int GenerateKodeTermin()
        {
            var lastTermin = _context.MsTerminHdrs.OrderByDescending(x => x.Kode).FirstOrDefault();
            return lastTermin != null ? int.Parse(lastTermin.Kode) + 1 : 1;
        }

        private string GenerateNoTermin()
        {
            var lastTermin = _context.MsTerminDtls
                                   .OrderByDescending(x => x.NoTermin)
                                   .FirstOrDefault();

            if (lastTermin != null)
            {
                // Ekstrak angka dari kode terakhir (misal: "Termin 1" → 1)
                var lastNumber = int.Parse(lastTermin.NoTermin.Replace("Termin ", ""));
                return $"Termin {lastNumber + 1}";
            }

            return "Termin 1"; // Default untuk data pertama
        }
    }
}
