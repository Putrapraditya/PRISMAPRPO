using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using Microsoft.AspNetCore.Mvc.Rendering;

using PRPO.Core.Entities;
using Microsoft.AspNetCore.Authorization;

namespace PRPO.Controllers
{
    [Authorize]

    public class UtilMenuController : Controller
    {
        private readonly AppDbContext _context;
        private readonly PrismaDbContext _prismaContext;
        private readonly PRPO.Services.MenuCacheTokenService _menuCacheTokenService;

        public UtilMenuController(AppDbContext context , PrismaDbContext prismaContext, PRPO.Services.MenuCacheTokenService menuCacheTokenService)
        {
            _context = context;
            _prismaContext = prismaContext;
            _menuCacheTokenService = menuCacheTokenService;
        }

        public async Task<IActionResult> Index()
        {
            return View(await _context.UtilMenus.ToListAsync());
        }

        [HttpGet]
        public async Task<IActionResult> GetMenus()
        {
            var menus = await _context.UtilMenus.ToListAsync();
            return Json(new { data = menus });
        }

        public async Task<IActionResult> Details(string id)
        {
            var menu = await _context.UtilMenus.FindAsync(id);
            if (menu == null) return NotFound();
            return View(menu);
        }

        public IActionResult Create()
        {
            var parentMenus = _context.UtilMenus
                .Where(m => m.bHeader == true)
                .Select(m => new SelectListItem
                {
                    Value = m.KodeMenu,
                    Text = m.JudulMenu
                }).ToList();

            ViewBag.ParentMenuList = parentMenus;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(UtilMenu utilMenu)
        {
            if (ModelState.IsValid)
            {
                utilMenu.bLock = false; // set default block 0 (false)
                _context.Add(utilMenu);
                await _context.SaveChangesAsync();
                _menuCacheTokenService.InvalidateMenuCache();
                return RedirectToAction(nameof(Index));
            }
            // Jika validasi gagal, kembalikan data ParentMenu lagi
            ViewBag.ParentMenuList = await _context.UtilMenus
                .Where(x => x.bHeader == true)
                .OrderBy(x => x.UrutanMenu)
                .ToListAsync();
            return View(utilMenu);
        }

        public async Task<IActionResult> Edit(string id)
        {
            if (id == null)
                return NotFound();

            var menu = await _context.UtilMenus.FindAsync(id);
            if (menu == null)
                return NotFound();

            // Buat ParentMenu list hanya yang bHeader = true dan bukan dirinya sendiri
            ViewBag.ParentMenuList = await _context.UtilMenus
                .Where(m => m.bHeader == true && m.KodeMenu != id)
                .Select(m => new SelectListItem
                {
                    Value = m.KodeMenu,
                    Text = m.JudulMenu
                }).ToListAsync();

            return View(menu);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(string id, UtilMenu menu)
        {
            if (id != menu.KodeMenu)
                return NotFound();

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(menu);
                    await _context.SaveChangesAsync();
                    _menuCacheTokenService.InvalidateMenuCache();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!_context.UtilMenus.Any(e => e.KodeMenu == menu.KodeMenu))
                        return NotFound();
                    else
                        throw;
                }
                return RedirectToAction(nameof(Index));
            }

            // Jika gagal validasi, isi ulang dropdown
            ViewBag.ParentMenuList = await _context.UtilMenus
                .Where(m => m.bHeader == true && m.KodeMenu != id)
                .Select(m => new SelectListItem
                {
                    Value = m.KodeMenu,
                    Text = m.JudulMenu
                }).ToListAsync();

            return View(menu);
        }

        public async Task<IActionResult> Delete(string id)
        {
            var menu = await _context.UtilMenus.FindAsync(id);
            if (menu == null) return NotFound();
            return View(menu);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(string id)
        {
            var menu = await _context.UtilMenus.FindAsync(id);
            _context.UtilMenus.Remove(menu!);
            await _context.SaveChangesAsync();
            _menuCacheTokenService.InvalidateMenuCache();
            return RedirectToAction(nameof(Index));
        }

        [HttpGet]
        public async Task<IActionResult> GetPermissions(string roleId)
        {
            var permissions = await _context.UtilGroupMenus
                .Where(x => x.KodeGroup == roleId)
                .Select(x => new { x.KodeMenu })
                .ToListAsync();
                
            return Ok(permissions);
        }

        public IActionResult Permission()
        {
            var roles = _prismaContext.UmRoles
                 .FromSqlRaw("SELECT * FROM um_db.dbo.um_role WHERE Application_For = 'PRPO'")
                 .ToList();
            var menus = _context.UtilMenus.ToList();
             var buttons = _context.UtilButtons.ToList();
             return View((roles, menus, buttons));
        }

        [HttpPost]
        public async Task<IActionResult> UpdatePermissions([FromBody] List<UtilGroupMenu> changes)
        {
            try
            {
                foreach (var change in changes)
                {
                    var existing = await _context.UtilGroupMenus
                        .FirstOrDefaultAsync(x => x.KodeGroup == change.KodeGroup && x.KodeMenu == change.KodeMenu);
                    
                    if (existing == null && change.bView)
                    {
                        // Insert new permission
                        _context.UtilGroupMenus.Add(new UtilGroupMenu 
                        { 
                            KodeGroup = change.KodeGroup,
                            KodeMenu = change.KodeMenu,
                            bView = true
                        });
                    }
                    else if (existing != null)
                    {
                        // Update existing permission
                        existing.bView = change.bView;
                        
                        // Remove if unchecked
                        if (!change.bView)
                        {
                            _context.UtilGroupMenus.Remove(existing);
                        }
                    }
                }
                
                await _context.SaveChangesAsync();
                _menuCacheTokenService.InvalidateMenuCache();
                return Ok();
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }

        public class PermissionChange
        {
            public string KodeGroup { get; set; }
            public string KodeMenu { get; set; }
            public string Action { get; set; } // "insert" or "delete"
        }

        public IActionResult ButtonPermissions()
        {
            var menus = _context.UtilMenus.ToList();
            var buttons = _context.UtilButtons.ToList();
            return View((menus, buttons));
        }
  
        [HttpPost]
        public async Task<IActionResult> CreateButton([FromBody] UtilButton button)
        {
            try {
                if (ModelState.IsValid) {
                    // Set audit fields
                    button.CreatedDate = DateTime.Now;
                    button.CreatedBy = User.Identity?.Name ?? "System";
                    
                    _context.UtilButtons.Add(button);
                    await _context.SaveChangesAsync();
                    
                    return Json(new { 
                        success = true,
                        buttonId = button.ButtonID 
                    });
                }
                
                // Log validation errors
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage);
                    
                return Json(new { 
                    success = false, 
                    message = "Invalid model state",
                    errors = errors 
                });
            }
            catch (Exception ex) {
                return Json(new { 
                    success = false, 
                    message = ex.Message 
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> UpdateButton([FromBody] UtilButton button)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }
        
            try
            {
                var existingButton = await _context.UtilButtons
                    .FirstOrDefaultAsync(b => b.ButtonID == button.ButtonID);
                    
                if (existingButton == null)
                {
                    return NotFound(new { success = false, message = "Button not found" });
                }
                
                existingButton.MenuID = button.MenuID;
                existingButton.ButtonName = button.ButtonName;
                existingButton.ButtonStyle = button.ButtonStyle;
                existingButton.ButtonIcon = button.ButtonIcon;
                existingButton.Description = button.Description;
                existingButton.ActionType = button.ActionType;
                existingButton.IsEnabled = button.IsEnabled;
                existingButton.ModifiedDate = DateTime.Now;
                existingButton.ModifiedBy = User.Identity.Name;
                
                _context.UtilButtons.Update(existingButton);
                await _context.SaveChangesAsync();
                
                return Ok(new { success = true, message = "Button updated successfully" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetButton(string id)
        {
            try
            {
                var button = await _context.UtilButtons
                    .FirstOrDefaultAsync(b => b.ButtonID == id);
                    
                if (button == null)
                {
                    return NotFound(new { success = false, message = "Button not found" });
                }
                
                return Ok(button);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
        
        [HttpGet]
        public async Task<IActionResult> GetButtonPermissions(string roleId)
        {
            try
            {
                var permissions = await _context.UtilGroupButtonPermissions
                    .Where(p => p.GroupID == roleId)
                    .Select(p => new 
                    {
                        buttonID = p.ButtonID,
                        isAllowed = p.IsAllowed
                    })
                    .ToListAsync();
                    
                return Ok(permissions);
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = ex.Message });
            }
        }
        
        [HttpPost]
        public async Task<IActionResult> UpdateButtonPermissions([FromBody] List<ButtonPermissionChange> changes)
        {
            try
            {
                foreach (var change in changes)
                {
                    var existing = await _context.UtilGroupButtonPermissions
                        .FirstOrDefaultAsync(x => x.GroupID == change.GroupID && x.ButtonID == change.ButtonID);
                    
                    if (existing == null && change.IsAllowed)
                    {
                        // Insert new permission
                        _context.UtilGroupButtonPermissions.Add(new UtilGroupButtonPermission 
                        { 
                            GroupID = change.GroupID,
                            ButtonID = change.ButtonID,
                            IsAllowed = true,
                            LastModified = DateTime.Now,
                            ModifiedBy = User.Identity?.Name ?? "System"
                        });
                    }
                    else if (existing != null)
                    {
                        if (!change.IsAllowed)
                        {
                            // Remove permission
                            _context.UtilGroupButtonPermissions.Remove(existing);
                        }
                        else
                        {
                            // Update existing permission
                            existing.IsAllowed = true;
                            existing.LastModified = DateTime.Now;
                            existing.ModifiedBy = User.Identity?.Name ?? "System";
                        }
                    }
                }
                
                await _context.SaveChangesAsync();
                return Ok();
            }
            catch (Exception ex)
            {
                return StatusCode(500, ex.Message);
            }
        }
        
        public class ButtonPermissionChange
        {
            public string GroupID { get; set; }
            public string ButtonID { get; set; }
            public bool IsAllowed { get; set; }
        }

    }
}

