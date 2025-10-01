using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data; // ganti sesuai lokasi AppDbContext & entities kamu

namespace YourApp.Controllers
{
    [ApiController]
    [Route("api/maps/{mapId:guid}/sectors")]
    public class SvgSectorApiController : ControllerBase
    {
        private readonly AppDbContext _db;
        public SvgSectorApiController(AppDbContext db) => _db = db;

        // GET: /api/maps/{mapId}/sectors
        [HttpGet("")]
        public async Task<IActionResult> List(Guid mapId)
        {
            var data = await _db.SvgSectorDatas
                .AsNoTracking()
                .Where(x => x.MapId == mapId)
                .Select(x => new {
                    x.Id,
                    x.ElementId,
                    x.Title,
                    x.Description,
                    x.ColorHex,
                    x.ValueNumber,
                    x.ExtraJson
                })
                .ToListAsync();
            return Ok(data);
        }

        // GET: /api/maps/{mapId}/sectors/{elementId}
        // Pakai catch-all agar ID dengan slash/spasi dsb tetap bisa
        [HttpGet("{*elementId}")]
        public async Task<IActionResult> Get(Guid mapId, string elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId)) return BadRequest();

            var row = await _db.SvgSectorDatas
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.MapId == mapId && x.ElementId == elementId);

            if (row == null) return NoContent(); // 204, supaya FE tidak error json()

            return Ok(new
            {
                row.Id,
                row.ElementId,
                row.Title,
                row.Description,
                row.ColorHex,
                row.ValueNumber,
                row.ExtraJson
            });
        }

        public class UpsertReq
        {
            public string ElementId { get; set; } = default!;
            public string? Title { get; set; }
            public string? Description { get; set; }
            public string? ColorHex { get; set; }
            public decimal? ValueNumber { get; set; }
            public string? ExtraJson { get; set; }
        }

        // POST: /api/maps/{mapId}/sectors
        [HttpPost("")]
        public async Task<IActionResult> Create(Guid mapId, [FromBody] UpsertReq req)
        {
            if (req == null || string.IsNullOrWhiteSpace(req.ElementId))
                return BadRequest("ElementId wajib.");

            var exists = await _db.SvgSectorDatas
                .AnyAsync(x => x.MapId == mapId && x.ElementId == req.ElementId);
            if (exists) return Conflict("Data sektor sudah ada. Gunakan PUT untuk update.");

            var row = new SvgSectorData
            {
                Id = Guid.NewGuid(),
                MapId = mapId,
                ElementId = req.ElementId.Trim(),
                Title = req.Title?.Trim(),
                Description = req.Description,
                ColorHex = req.ColorHex,
                ValueNumber = req.ValueNumber,
                ExtraJson = req.ExtraJson,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = User?.Identity?.Name
            };
            _db.SvgSectorDatas.Add(row);
            await _db.SaveChangesAsync();
            return Ok(new { success = true, id = row.Id });
        }

        // PUT: /api/maps/{mapId}/sectors/{elementId}
        [HttpPut("{*elementId}")]
        public async Task<IActionResult> Update(Guid mapId, string elementId, [FromBody] UpsertReq req)
        {
            if (string.IsNullOrWhiteSpace(elementId)) return BadRequest();

            var row = await _db.SvgSectorDatas
                .FirstOrDefaultAsync(x => x.MapId == mapId && x.ElementId == elementId);
            if (row == null) return NotFound();

            row.Title = req.Title?.Trim();
            row.Description = req.Description;
            row.ColorHex = req.ColorHex;
            row.ValueNumber = req.ValueNumber;
            row.ExtraJson = req.ExtraJson;
            row.UpdatedAt = DateTime.UtcNow;
            row.UpdatedBy = User?.Identity?.Name;

            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }

        // DELETE: /api/maps/{mapId}/sectors/{elementId}
        [HttpDelete("{*elementId}")]
        public async Task<IActionResult> Delete(Guid mapId, string elementId)
        {
            if (string.IsNullOrWhiteSpace(elementId)) return BadRequest();

            var row = await _db.SvgSectorDatas
                .FirstOrDefaultAsync(x => x.MapId == mapId && x.ElementId == elementId);
            if (row == null) return NotFound();

            _db.SvgSectorDatas.Remove(row);
            await _db.SaveChangesAsync();
            return Ok(new { success = true });
        }
    }
}
