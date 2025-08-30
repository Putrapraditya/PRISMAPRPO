using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Services;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;

// Gunakan alias supaya 100% pakai entity EF yg benar
using MsHdr = PRPO.Core.Entities.MsJadwalHdr;
using MsDtl = PRPO.Core.Entities.MsJadwalDtl;

namespace PRPO.Controllers
{
    [Authorize]
    [Route("msjadwal")]
    public class MsJadwalController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmployeeService _employeeService;

        public MsJadwalController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
        }

        private string? GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

        /* ====================== VM utk POST ====================== */
        public class CreateJadwalVM
        {
            // Disamakan dgn name di view: <input name="SiteManagerId">
            public string? SiteManagerId { get; set; }

            public int? Tahap { get; set; }

            [DataType(DataType.Date)] public DateTime? TglMulai { get; set; }
            [DataType(DataType.Date)] public DateTime? TglSelesai { get; set; }
            public int? JumlahHari { get; set; }

            public List<CreateJadwalTermVM> Terms { get; set; } = new();
        }
        public class CreateJadwalTermVM
        {
            public Guid? TerminId { get; set; }
            public decimal? Bobot { get; set; }
            public Guid? NoRabId { get; set; }
            public List<CreateJadwalItemVM> Items { get; set; } = new();
        }
        public class CreateJadwalItemVM
        {
            public Guid? RabDetailId { get; set; }
            public string? Nama { get; set; }        // dari hidden mirror
            public int? Hari { get; set; }
            [DataType(DataType.Date)] public DateTime? StartDate { get; set; }
            [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
        }

        /* ====================== GET: Index ====================== */
        [HttpGet]
        public IActionResult Index() => View();

        /* ====================== GET: Create ====================== */
        [HttpGet("Create-unit")]
        public async Task<IActionResult> Create()
        {
            ViewBag.PersonList = await LoadPersonListAsync();

            ViewBag.TerminList = await _context.MsTerminHdrs
                .Where(x => x.Status == "Aktif")
                .Select(x => new { x.Id, x.NamaTermin })
                .ToListAsync();

            return View();
        }

        /* ====================== POST: Create ====================== */
        [HttpPost("Create-unit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(CreateJadwalVM model)
        {
            if (!ModelState.IsValid)
            {
                await RebindViewBagsAsync();
                return View(model);
            }

            var namaProyek = User.FindFirst("NamaProyek")?.Value ?? "-";
            var dibuatOleh = User.FindFirst(ClaimTypes.Name)?.Value ?? User.Identity?.Name ?? "-";

            string? siteManagerName = null;
            if (!string.IsNullOrEmpty(model.SiteManagerId))
            {
                try
                {
                    var emp = await _employeeService.GetEmployeeByCodeAsync(model.SiteManagerId);
                    siteManagerName = emp?.AccountName;
                }
                catch { }
            }

            var strategy = _context.Database.CreateExecutionStrategy();

            try
            {
                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _context.Database.BeginTransactionAsync();

                    // Generate nomor di dalam unit yg bisa diretry
                    var nomorJadwal = await GenerateNomorJadwalAsync();

                    var hdr = new MsHdr
                    {
                        Id = Guid.NewGuid(),
                        NamaProyek = namaProyek,
                        NomorJadwal = nomorJadwal,
                        SiteManagerId = model.SiteManagerId,
                        SiteManagerName = siteManagerName,
                        Tahap = model.Tahap,
                        TglMulai = model.TglMulai,
                        TglSelesai = model.TglSelesai,
                        JumlahHari = model.JumlahHari,
                        DibuatOleh = dibuatOleh,
                        WaktuDibuat = DateTime.UtcNow
                    };
                    await _context.MsJadwalHdrs.AddAsync(hdr);

                    var dtls = new List<MsDtl>();
                    if (model.Terms != null)
                    {
                        for (int ti = 0; ti < model.Terms.Count; ti++)
                        {
                            var term = model.Terms[ti];
                            if (term?.Items == null || term.Items.Count == 0) continue;

                            for (int ii = 0; ii < term.Items.Count; ii++)
                            {
                                var it = term.Items[ii];
                                dtls.Add(new MsDtl
                                {
                                    Id = Guid.NewGuid(),
                                    JadwalHdrId = hdr.Id,
                                    TermIndex = ti,
                                    ItemIndex = ii,
                                    TerminId = term.TerminId,
                                    Bobot = term.Bobot,
                                    NoRabId = term.NoRabId,
                                    RabDetailId = it.RabDetailId,
                                    NamaPekerjaan = it.Nama,
                                    Hari = it.Hari,
                                    StartDate = it.StartDate,
                                    EndDate = it.EndDate
                                });
                            }
                        }
                    }
                    if (dtls.Count > 0) await _context.MsJadwalDtls.AddRangeAsync(dtls);

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                });

                TempData["success"] = $"Jadwal berhasil disimpan.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                ModelState.AddModelError(string.Empty, $"Gagal menyimpan jadwal: {ex.Message}");
                await RebindViewBagsAsync();
                return View(model);
            }
        }
        /* ====================== Endpoint: RAB List utk Modal ====================== */
        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> GetDatarabBiayaOperasional()
        {
            var kodeProyek = GetKodeProyek();

            var rabQuery = from r in _context.Rabs
                           where r.Status == "APPR" && r.KodeProyek == kodeProyek
                           select new
                           {
                               r.Id,
                               r.NoRAB,
                               Tipe = r.TipeLookup.DisplayLookup,
                               Kategori = r.KategoriLookup.DisplayLookup,
                               r.Tahap,
                               r.TipeUnit,
                               r.Total_Unit,
                               r.DibuatOleh,
                               TotalBiayaActual = (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status select rd.Volume * rd.Harga_Satuan_Actual).Sum(),
                               UraianPekerjaan = string.Join(", ", (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status && rd.UraianPekerjaan != null select rd.UraianPekerjaan.NamaPekerjaan).Distinct())
                           };

            var rabData = await rabQuery.ToListAsync();

            var result = rabData.Select(r => new
            {
                id = r.Id,
                noRAB = r.NoRAB,
                tipe = r.Tipe,
                kategori = r.Kategori ?? "-",
                tahap = r.Tahap == 0 ? "-" : r.Tahap.ToString(),
                tipeUnit = r.TipeUnit ?? "-",
                total_Unit = r.Total_Unit == 0 ? "-" : r.Total_Unit.ToString(),
                totalBiayaActual = r.TotalBiayaActual,
                uraianPekerjaan = string.IsNullOrEmpty(r.UraianPekerjaan) ? "-" : r.UraianPekerjaan
            });

            return Json(new { data = result });
        }

        /* ====================== Endpoint: Ambil item SPK utk RAB ====================== */
        [HttpGet("GetRabSpkItems/{rabhdrId:guid}")]
        public async Task<IActionResult> GetRabSpkItems(Guid rabhdrId)
        {
            // Tambah filter Jenis == "SPK" kalau kolomnya ada di model RabDetails
            var items = await _context.RabDetails
                .Where(rd => rd.Rabhdrid == rabhdrId && rd.Status && rd.Jenis == "SPK" && rd.UraianPekerjaan != null /* && rd.Jenis == "SPK" */)
                .Select(rd => new { id = rd.Id, nama = rd.UraianPekerjaan.NamaPekerjaan })
                .ToListAsync();

            return Json(new { data = items });
        }

        /* ====================== Helpers ====================== */
        private async Task<string> GenerateNomorJadwalAsync()
        {
            var prefix = $"JDL-{DateTime.UtcNow:yyyyMMdd}-";

            var last = await _context.MsJadwalHdrs
                .Where(h => h.NomorJadwal.StartsWith(prefix))
                .OrderByDescending(h => h.NomorJadwal)
                .Select(h => h.NomorJadwal)
                .FirstOrDefaultAsync();

            int next = 1;
            if (!string.IsNullOrEmpty(last))
            {
                var tail = last.Substring(prefix.Length);
                if (int.TryParse(tail, out var n)) next = n + 1;
            }
            return prefix + next.ToString("D3");
        }

        private async Task RebindViewBagsAsync()
        {
            ViewBag.PersonList = await LoadPersonListAsync();
            ViewBag.TerminList = await _context.MsTerminHdrs
                .Where(x => x.Status == "Aktif")
                .Select(x => new { x.Id, x.NamaTermin })
                .ToListAsync();
        }

        private async Task<List<dynamic>> LoadPersonListAsync()
        {
            var list = new List<dynamic>();
            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            const string query = @"
SELECT EmployeeCode AS Id, AccountName AS Nama, EmployeeLevel AS Jabatan
FROM DA..HRD_Employee
WHERE isAktif = 'Y'";

            using var command = new SqlCommand(query, connection);
            using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                list.Add(new
                {
                    Id = reader["Id"].ToString(),
                    Nama = reader["Nama"].ToString(),
                    Jabatan = reader["Jabatan"].ToString()
                });
            }
            return list;
        }
    }
}
