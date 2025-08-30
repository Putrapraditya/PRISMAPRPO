using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Core.Entities;
using System.Linq;
using System.Threading.Tasks;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;

namespace PRPO.Controllers
{
    [Authorize]

    public class UtilMenuControlController : Controller
    {
        private readonly AppDbContext _context;

        public UtilMenuControlController(AppDbContext context)
        {
            _context = context;
        }

        // GET: UtilMenuControl
        public IActionResult Index()
        {
            return View();
        }

        // GET: UtilMenuControl/GetAll
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var data = await _context.UtilMenuControls.ToListAsync();
            return Json(new { data });
        }

        // GET: UtilMenuControl/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: UtilMenuControl/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("KodeMenu,NamaAssembly,NamaClass")] UtilMenuControl utilMenuControl)
        {
            if (ModelState.IsValid)
            {
                _context.Add(utilMenuControl);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(utilMenuControl);
        }

        // GET: UtilMenuControl/Edit/5
        public async Task<IActionResult> Edit(string id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var utilMenuControl = await _context.UtilMenuControls.FindAsync(id);
            if (utilMenuControl == null)
            {
                return NotFound();
            }
            return View(utilMenuControl);
        }

        // POST: UtilMenuControl/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, [Bind("KodeMenu,NamaAssembly,NamaClass")] UtilMenuControl utilMenuControl)
        {
            if (id != utilMenuControl.KodeMenu)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(utilMenuControl);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!UtilMenuControlExists(utilMenuControl.KodeMenu))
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
            return View(utilMenuControl);
        }

        // POST: UtilMenuControl/Delete/5
        [HttpPost]
        public async Task<IActionResult> Delete(string id)
        {
            var utilMenuControl = await _context.UtilMenuControls.FindAsync(id);
            if (utilMenuControl == null)
            {
                return Json(new { success = false, message = "Data not found!" });
            }

            _context.UtilMenuControls.Remove(utilMenuControl);
            await _context.SaveChangesAsync();
            return Json(new { success = true, message = "Delete successful" });
        }

        private bool UtilMenuControlExists(string id)
        {
            return _context.UtilMenuControls.Any(e => e.KodeMenu == id);
        }





    }
}