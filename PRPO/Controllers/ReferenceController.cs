using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using Microsoft.AspNetCore.Authorization;

namespace PRPO.Controllers
{
    [Authorize]

    public class ReferenceController : Controller
    {
        private readonly AppDbContext _context;

        public ReferenceController(AppDbContext context)
        {
            _context = context;
        }

        // View utama
        public IActionResult Index()
        {
            return View();
        }

        [HttpGet]
        public async Task<IActionResult> GetHeaders()
        {
            var headers = await _context.Set<LookupHeader>().ToListAsync();
            return Json(headers);
        }

        [HttpGet]
        public async Task<IActionResult> GetDetails(string kodeLookup)
        {
            var details = await _context.Set<LookupDetail>()
                .Where(x => x.Kode == kodeLookup)
                .ToListAsync();
            return Json(details);
        }

        [HttpPost]
        public async Task<IActionResult> CreateDetail([FromBody] LookupDetail detail)
        {
            _context.Add(detail);
            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        [HttpPut]
        public async Task<IActionResult> UpdateDetail(string kode, [FromBody] LookupDetail updated)
        {
            var detail = await _context.Set<LookupDetail>().FirstOrDefaultAsync(x => x.KodeLookup == kode);
            if (detail == null) return NotFound();

            detail.NilaiLookup = updated.NilaiLookup;
            detail.NilaiLookup2 = updated.NilaiLookup2;
            detail.NilaiLookup3 = updated.NilaiLookup3;
            detail.NilaiLookup4 = updated.NilaiLookup4;
            detail.DisplayLookup = updated.DisplayLookup;

            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }

        [HttpPut]
        public async Task<IActionResult> UpdateStatus(string kode, [FromBody] bool status)
        {
            var detail = await _context.Set<LookupDetail>().FirstOrDefaultAsync(x => x.Kode == kode);
            if (detail == null) return NotFound();

            detail.IsActive = status;
            await _context.SaveChangesAsync();
            return Json(new { success = true });
        }
    }
}
