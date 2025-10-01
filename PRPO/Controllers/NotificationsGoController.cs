using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using PRPO.Infrastructure.Data;

[Route("notifications")]
public class NotificationsGoController : Controller
{
    private readonly AppDbContext _db;
    public NotificationsGoController(AppDbContext db) => _db = db;

    [HttpGet("go/{id:guid}", Name = "Notifications.Go")]
    public async Task<IActionResult> Go(Guid id)
    {
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (uid is null) return Unauthorized();

        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == uid);
        if (n is null) return NotFound();

        if (!n.IsRead)
        {
            n.IsRead = true;
            n.ReadAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync();
        }

        var target = n.Url ?? "~/";
        return Url.IsLocalUrl(target) ? LocalRedirect(target) : Redirect(Url.Content("~/"));
    }
}
