using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using System.Security.Claims;
using System.Text.Json;

[ApiController]
[Route("api/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly AppDbContext _db;
    public NotificationsController(AppDbContext db) => _db = db;

    private string? GetUserId() => User.FindFirstValue(ClaimTypes.NameIdentifier);

    [HttpGet("unread-count")]
    public async Task<IActionResult> UnreadCount(CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();

        var count = await _db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == uid && !n.IsRead)
            .CountAsync(ct);

        return Ok(new { count });
    }

    [HttpGet("latest")]
    public async Task<IActionResult> Latest([FromQuery] int take = 20, CancellationToken ct = default)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();

        take = Math.Clamp(take, 1, 100);

        var data = await _db.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == uid)
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(take)
            .Select(n => new
            {
                n.Id,
                n.Title,
                n.Message,
                n.Url,
                n.Severity,
                n.IsRead,
                n.CreatedAtUtc
            })
            .ToListAsync(ct);

        return Ok(new { data });
    }

    [HttpPost("{id:guid}/read")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead([FromRoute] Guid id, CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();

        var notif = await _db.Notifications.FirstOrDefaultAsync(n => n.Id == id && n.UserId == uid, ct);
        if (notif is null) return NotFound(new { success = false, message = "Notifikasi tidak ditemukan." });

        if (!notif.IsRead)
        {
            notif.IsRead = true;
            notif.ReadAtUtc = DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
        }
        return Ok(new { success = true });
    }

    // Tambahan: tandai semua notifikasi user sebagai dibaca
    [HttpPost("read-all")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var uid = GetUserId();
        if (uid is null) return Unauthorized();

        var unread = await _db.Notifications
            .Where(n => n.UserId == uid && !n.IsRead)
            .ToListAsync(ct);

        if (unread.Count == 0)
            return Ok(new { success = true, updated = 0 });

        var now = DateTime.UtcNow;
        foreach (var n in unread)
        {
            n.IsRead = true;
            n.ReadAtUtc = now;
        }
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true, updated = unread.Count });
    }

    // Endpoint uji kirim notifikasi
    [HttpPost("send-test-notif")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendTestNotif(CancellationToken ct)
    {
        var uid = GetUserId();
        if (string.IsNullOrEmpty(uid)) return Unauthorized();

        var payload = new NotificationPayload(
            UserId: uid,
            Title: "Halo " + uid,
            Message: "Notifikasi ini dikirim ke user login.",
            Url: "/Home/Index",
            Severity: 1
        );

        var ob = new NotificationOutbox
        {
            Type = "Dev.Test",
            Payload = System.Text.Json.JsonSerializer.Serialize(payload),
            Status = 0
        };

        _db.NotificationOutboxes.Add(ob);
        await _db.SaveChangesAsync(ct);
        return Ok(new { success = true });
    }
}
