using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Core.Entities;
using PRPO.Infrastructure.Data;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace PRPO.Controllers
{
    [Authorize]

    public class UtilGroupUserController : Controller
    {
        private readonly AppDbContext _context;

        public UtilGroupUserController(AppDbContext context)
        {
            _context = context;
        }

        // GET: UtilGroupUser
        public IActionResult Index()
        {
            return View();
        }

        // GET: UtilGroupUser/GetAll
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var groups = await _context.UtilGroupUsers.ToListAsync();
            return Ok(new { data = groups });
        }

        // GET: UtilGroupUser/Create
        public IActionResult Create()
        {
            // Initialize with default values if needed
            var model = new UtilGroupUser
            {
                bPusat = false,
                bFilter = false,
                bConfidential = false
            };
            return View(model);
        }

        // POST: UtilGroupUser/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UtilGroupUser utilGroupUser)
        {
            if (ModelState.IsValid)
            {
                _context.Add(utilGroupUser);
                await _context.SaveChangesAsync();
                TempData["SuccessMessage"] = "Group created successfully!";
                return RedirectToAction(nameof(Index));
            }

            // If we got this far, something failed, redisplay form
            return View(utilGroupUser);
        }

        // GET: UtilGroupUser/Edit/5
        [HttpGet]
        public async Task<IActionResult> Edit(string id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var utilGroupUser = await _context.UtilGroupUsers.FindAsync(id);
            if (utilGroupUser == null)
            {
                return NotFound();
            }
            return View(utilGroupUser);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, UtilGroupUser utilGroupUser)
        {
            if (id != utilGroupUser.KodeGroup)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(utilGroupUser);
                    await _context.SaveChangesAsync();
                    TempData["SuccessMessage"] = "Group updated successfully!";
                    return RedirectToAction(nameof(Index));
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!UtilGroupUserExists(utilGroupUser.KodeGroup))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
            }
            return View(utilGroupUser);
        }

        private bool UtilGroupUserExists(string id)
        {
            return _context.UtilGroupUsers.Any(e => e.KodeGroup == id);
        }
    }
}