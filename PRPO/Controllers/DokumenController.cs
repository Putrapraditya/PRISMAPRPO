using Microsoft.AspNetCore.Mvc;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authorization;

namespace PRPO.Controllers
{
    [Authorize]
    public class DokumenController : Controller
    {
        private readonly AppDbContext _context;
        public DokumenController(AppDbContext context)
        {
            _context = context;
        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpGet]
        public IActionResult GetData()
        {
            var data = _context.MsDokumens
                .Select(x => new
                {
                    x.KodePerusahaan,
                    x.KodeCabang,
                    x.KodeDivisi,
                    x.KodeDokumen,
                    x.Keterangan,
                    x.Prefix,
                    x.Suffix
                }).ToList();

            return Json(new { data });
        }

        [HttpGet]
        public IActionResult Create()
        {

            ViewBag.DivisiList = _context.LookupDetails
                .Where(x => x.KodeLookup == "DEPT")
                .ToList();
            
            return View();
        }

        [HttpGet]
        [Route("Dokumen/Edit/{kodePerusahaan}/{kodeCabang}/{kodeDivisi}/{kodeDokumen}")]
        public async Task<IActionResult> Edit(string kodePerusahaan, string kodeCabang, string kodeDivisi, string kodeDokumen)
        {
            var model = await _context.MsDokumens
                .FirstOrDefaultAsync(x => x.KodePerusahaan == kodePerusahaan 
                                   && x.KodeCabang == kodeCabang
                                   && x.KodeDivisi == kodeDivisi
                                   && x.KodeDokumen == kodeDokumen);
            
            if (model == null)
            {
                return NotFound();
            }
            
            ViewBag.DokumenDetailList = await _context.MsDokumenDetails
                .Where(x => x.KodePerusahaan == kodePerusahaan 
                         && x.KodeCabang == kodeCabang
                         && x.KodeDivisi == kodeDivisi
                         && x.KodeDokumen == kodeDokumen)
                .ToListAsync();
            
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(MsDokumen model)
        {
            if (ModelState.IsValid)
            {
                _context.Add(model);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var model = await _context.MsDokumens.FindAsync(id);
            if (model == null)
            {
                return NotFound();
            }
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, MsDokumen model)
        {
            if (id != model.KodeDokumen)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(model);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!MsDokumenExists(model.KodeDokumen))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(model);
        }

        private bool MsDokumenExists(string id)
        {
            return _context.MsDokumens.Any(e => e.KodeDokumen == id);
        }
    }
}