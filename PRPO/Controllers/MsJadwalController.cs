using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Services;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using MsHdr = PRPO.Core.Entities.MsJadwalHdr;
using MsDtl = PRPO.Core.Entities.MsJadwalDtl;
using PRPO.Helpers;
using System.Globalization;
using PRPO.Core.Entities;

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

        #region ViewModels
        public class CreateJadwalVM
        {
            // header
            public string? SkemaPembayaran { get; set; }
            public string? SiteManagerId { get; set; }
            public int? Tahap { get; set; }
            [DataType(DataType.Date)] public DateTime? TglMulai { get; set; }
            [DataType(DataType.Date)] public DateTime? TglSelesai { get; set; }
            public int? JumlahHari { get; set; }
            public string? Kategori { get; set; }
            public string? UraianGlobal { get; set; }
            public decimal? GlobalBobot { get; set; }

            // kumpulan termin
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
            public string? Nama { get; set; }          
            public int? Hari { get; set; }
            [DataType(DataType.Date)] public DateTime? StartDate { get; set; }
            [DataType(DataType.Date)] public DateTime? EndDate { get; set; }
            public decimal? ItemBobot { get; set; }     
        }

        public class MsJadwalIndexVM
        {
            public Guid Id { get; set; }
            public string? Tipe { get; set; }
            public string? Kategori { get; set; }
            public string Jadwal { get; set; } = string.Empty;     // NomorJadwal
            public string Projek { get; set; } = string.Empty;     // NamaProyek
            public int? Tahap { get; set; }
            public string? SM { get; set; }                        // SiteManagerName
            public DateTime? TglMulai { get; set; }
            public DateTime? TglSelesai { get; set; }
            public int? JumlahHari { get; set; }
        }



        #endregion

        #region Index
        [HttpGet]
        public IActionResult Index() => View();

        [HttpGet("Getdatalistmsjadwal")]
        public async Task<IActionResult> GetIndexData()
        {
            var q =
                from h in _context.MsJadwalHdrs
                 .Where(h => h.NoProyek == GetKodeProyek())
                join d in _context.MsJadwalDtls on h.Id equals d.JadwalHdrId into dgrp
                from d0 in dgrp.DefaultIfEmpty()
                join r in _context.Rabs on d0.NoRabId equals r.Id into rgrp
                from r0 in rgrp.DefaultIfEmpty()
                group new { h, r0 } by new
                {
                    h.Id,
                    h.NomorJadwal,
                    h.NamaProyek,
                    h.Tahap,
                    h.SiteManagerName,
                    h.TglMulai,
                    h.TglSelesai,
                    h.JumlahHari,
                    h.Kategori,
                    h.DibuatOleh,
                    h.WaktuDibuat
                }
                into g
                select new
                {
                    g.Key.Id,
                    g.Key.NomorJadwal,
                    g.Key.NamaProyek,
                    g.Key.Tahap,
                    g.Key.SiteManagerName,
                    g.Key.TglMulai,
                    g.Key.TglSelesai,
                    g.Key.JumlahHari,
                    g.Key.DibuatOleh,
                    g.Key.WaktuDibuat,
                    // Tipe dari RAB (boleh null)
                    Tipe = g.Max(x => x.r0 != null ? x.r0.TipeLookup.DisplayLookup : null),

                    // Kategori: header > RAB
                    KategoriHeader = g.Key.Kategori,
                    KategoriRab = g.Max(x => x.r0 != null ? x.r0.KategoriLookup.DisplayLookup : null)
                };

            var list = await q.OrderByDescending(x => x.NomorJadwal).ToListAsync();

            string Fmt(DateTime? dt) =>
                dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm") : "-";

            string Fmtnonjam(DateTime? dt) =>
                dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy") : "-";

            var rows = list.Select(x => new
            {
                id = x.Id,
                tipe = string.IsNullOrWhiteSpace(x.Tipe) ? "-" : x.Tipe,
                kategori = !string.IsNullOrWhiteSpace(x.KategoriHeader) ? x.KategoriHeader
                              : string.IsNullOrWhiteSpace(x.KategoriRab) ? "-" : x.KategoriRab,
                jadwal = x.NomorJadwal,
                projek = x.NamaProyek,
                tahap = x.Tahap?.ToString() ?? "-",
                sm = string.IsNullOrWhiteSpace(x.SiteManagerName) ? "-" : x.SiteManagerName,
                tglMulai = Fmtnonjam(x.TglMulai),
                tglSelesai = Fmtnonjam(x.TglSelesai),
                jumlahHari = x.JumlahHari ?? 0,
                dibuatOleh = string.IsNullOrWhiteSpace(x.DibuatOleh) ? "-" : x.DibuatOleh,
                waktuDibuat = Fmt(x.WaktuDibuat),

            });

            return Json(new { data = rows });
        }
        #endregion

        #region create unit
        [HttpGet("Create-unit")]
        public async Task<IActionResult> Create(string? kategori)
        {
            ViewBag.PersonList = await LoadPersonListAsync();

            await RebindViewBagsAsync();

            ViewBag.Kategori = kategori; 
            return View("Create-unit");
        }

        [HttpPost("Create-unit")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUnit(CreateJadwalVM model)
        {
            if (string.IsNullOrWhiteSpace(model.SkemaPembayaran))
                model.SkemaPembayaran = "termin";

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                await RebindViewBagsAsync();
                return View("Create-unit", model);
            }

            return await SaveCreateAsync(model, viewNameOnError: "Create-unit");
        }

        #endregion

        #region create Non termin

        [HttpGet("Create-Nontermin")]
        public async Task<IActionResult> CreateNonTermin(string? kategori)
        {
            ViewBag.PersonList = await LoadPersonListAsync();
            await RebindViewBagsAsync();


            ViewBag.Kategori = kategori;
            return View("Create-Nontermin");
        }

        [HttpPost("Create-Nontermin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateNonTerminPost(CreateJadwalVM model)
        {
            if (string.IsNullOrWhiteSpace(model.SkemaPembayaran))
            {
                ModelState.AddModelError(nameof(model.SkemaPembayaran), "Skema Pembayaran wajib dipilih.");
            }

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                await RebindViewBagsAsync();
                return View("Create-Nontermin", model);
            }

            return await SaveCreateAsync(model, viewNameOnError: "Create-Nontermin");
        }

        #endregion

        #region SaveCreate
        private async Task<IActionResult> SaveCreateAsync(CreateJadwalVM model, string viewNameOnError)
        {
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
                catch { throw; }
            }

            if (model.SkemaPembayaran?.ToLower() == "borongan")
            {
                
            }
            else
            {
                if (model.Terms == null || model.Terms.Count == 0)
                {
                    ModelState.AddModelError("", "Minimal satu termin diperlukan.");
                }
            }

            if (!ModelState.IsValid)
            {
                await RebindViewBagsAsync();
                return View(viewNameOnError, model);
            }

            var strategy = _context.Database.CreateExecutionStrategy();

            try
            {
                await strategy.ExecuteAsync(async () =>
                {
                    await using var tx = await _context.Database.BeginTransactionAsync();

                    var nomorJadwal = await GenerateNomorJadwalAsync();

                    var hdr = new MsHdr
                    {
                        Id = Guid.NewGuid(),
                        NamaProyek = namaProyek,
                        NoProyek = GetKodeProyek(),
                        NomorJadwal = nomorJadwal,
                        SiteManagerId = model.SiteManagerId,
                        SiteManagerName = siteManagerName,
                        Tahap = model.Tahap,
                        SkemaPembayaran = model.SkemaPembayaran,
                        UraianGlobal = model.UraianGlobal,      
                        GlobalBobot = model.GlobalBobot,       
                        TglMulai = model.TglMulai,
                        TglSelesai = model.TglSelesai,
                        JumlahHari = model.JumlahHari,
                        DibuatOleh = dibuatOleh,
                        WaktuDibuat = DateTime.Now,
                        Kategori = string.IsNullOrWhiteSpace(model.Kategori) ? null : model.Kategori

                    };
                    await _context.MsJadwalHdrs.AddAsync(hdr);

                    var dtls = new List<MsDtl>();
                    if (model.Terms != null && model.Terms.Count > 0)
                    {
                        for (int ti = 0; ti < model.Terms.Count; ti++)
                        {
                            var term = model.Terms[ti];

                            if (term?.Items == null || term.Items.Count == 0)
                                continue; 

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
                                    EndDate = it.EndDate,
                                    ItemBobot = it.ItemBobot
                                });
                            }
                        }
                    }

                    if (dtls.Count > 0)
                        await _context.MsJadwalDtls.AddRangeAsync(dtls);

                    await _context.SaveChangesAsync();
                    await tx.CommitAsync();
                });

                TempData["success"] = "Jadwal berhasil disimpan.";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                throw;
          
            }
        }

        #endregion

        #region Getdata
        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> GetDatarabBiayaOperasional()
        {
            var kodeProyek = GetKodeProyek();

            var rabQuery =
                from r in _context.Rabs
                where r.Status == "APPR"
                      && r.KodeProyek == kodeProyek
                      // tambahkan filter: RAB belum dipakai di jadwal lain
                      && !_context.MsJadwalDtls.Any(j => j.NoRabId == r.Id)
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
                    TotalBiayaActual = (from rd in _context.RabDetails
                                        where rd.Rabhdrid == r.Id && rd.Status
                                        select rd.Volume * rd.Harga_Satuan_Actual).Sum(),
                    UraianPekerjaan = string.Join(", ",
                        (from rd in _context.RabDetails
                         where rd.Rabhdrid == r.Id && rd.Status && rd.UraianPekerjaan != null
                         select rd.UraianPekerjaan.NamaPekerjaan).Distinct())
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


        [HttpGet("GetRabSpkItems/{rabhdrId:guid}")]
        public async Task<IActionResult> GetRabSpkItems(Guid rabhdrId)
        {
            var items = await _context.RabDetails
                .Where(rd => rd.Rabhdrid == rabhdrId && rd.Status && rd.Jenis == "SPK" && rd.UraianPekerjaan != null)
                .Select(rd => new
                {
                    id = rd.Id,
                    nama = rd.UraianPekerjaan.NamaPekerjaan
                })
                .ToListAsync();

            return Json(new { data = items });
        }

        [HttpGet("geturaianpekerjaan")]
        public async Task<IActionResult> GetUraianPekerjaan()
        {
            var data = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .Select(x => new { x.Id, x.NamaPekerjaan })
                .ToListAsync();
            return Json(new { data = data });
        }

        private async Task<string> GenerateNomorJadwalAsync()
        {
            var prefix = $"J{DateTime.UtcNow:yyMM}";
            var last = await _context.MsJadwalHdrs
                .Where(h => h.NomorJadwal.StartsWith(prefix))
                .OrderByDescending(h => h.NomorJadwal)
                .Select(h => h.NomorJadwal)
                .FirstOrDefaultAsync();

            int next = 1;
            if (!string.IsNullOrEmpty(last))
            {
                var tail = last.Substring(prefix.Length);
                if (int.TryParse(tail, out var n))
                    next = n + 1;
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

        #endregion

        #region Detail

        [HttpGet("detail/{id:guid}")]
        public async Task<IActionResult> Detail(Guid id, [FromQuery] string? kategori = null)
        {
            var hdr = await _context.MsJadwalHdrs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == id);

            if (hdr == null) return NotFound();

            // ambil semua dtl
            var dtls = await _context.MsJadwalDtls
                .AsNoTracking()
                .Where(d => d.JadwalHdrId == id)
                .OrderBy(d => d.TermIndex).ThenBy(d => d.ItemIndex)
                .ToListAsync();

            // lookup TerminName & NoRAB
            var terminIds = dtls.Where(d => d.TerminId != null).Select(d => d.TerminId!.Value).Distinct().ToList();
            var terminLookup = await _context.MsTerminHdrs
                .Where(t => terminIds.Contains(t.Id))
                .ToDictionaryAsync(t => t.Id, t => t.NamaTermin);

            var rabIds = dtls.Where(d => d.NoRabId != null).Select(d => d.NoRabId!.Value).Distinct().ToList();
            var rabLookup = await _context.Rabs
                .Where(r => rabIds.Contains(r.Id))
                .ToDictionaryAsync(r => r.Id, r => r.NoRAB);

            // group by term
            var terms = dtls.GroupBy(d => d.TermIndex)
                .OrderBy(g => g.Key)
                .Select(g =>
                {
                    var first = g.First();
                    return new JadwalDetailTermVM
                    {
                        TermIndex = g.Key,
                        TerminId = first.TerminId,
                        TerminName = first.TerminId.HasValue && terminLookup.ContainsKey(first.TerminId.Value) ? terminLookup[first.TerminId.Value] : null,
                        Bobot = first.Bobot,
                        NoRabId = first.NoRabId,
                        NoRAB = first.NoRabId.HasValue && rabLookup.ContainsKey(first.NoRabId.Value) ? rabLookup[first.NoRabId.Value] : null,
                        Items = g.Select(x => new JadwalDetailItemVM
                        {
                            Id = x.Id,
                            NamaPekerjaan = x.NamaPekerjaan,
                            Hari = x.Hari,
                            StartDate = x.StartDate,
                            EndDate = x.EndDate
                        }).ToList()
                    };
                }).ToList();

            var vm = new JadwalDetailVM
            {
                Id = hdr.Id,
                NomorJadwal = hdr.NomorJadwal,
                NamaProyek = hdr.NamaProyek,
                SiteManagerName = hdr.SiteManagerName,
                Tahap = hdr.Tahap,
                Kategori = hdr.Kategori ?? kategori ?? "Unit",
                SkemaPembayaran = hdr.SkemaPembayaran ?? "termin",
                TglMulai = hdr.TglMulai,
                TglSelesai = hdr.TglSelesai,
                JumlahHari = hdr.JumlahHari,
                UraianGlobalId = hdr.UraianGlobal,
                UraianGlobalName = hdr.UraianGlobal,
                BobotGlobal = hdr.GlobalBobot,
                Terms = terms
            };

            return View(vm);
        }

        [HttpPost("detail/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Detail(Guid id, JadwalDetailVM model)
        {
            var hdr = await _context.MsJadwalHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();

            // Update only Start/End per item (and Hari)
            var allItemIds = model.Terms
                .SelectMany(t => t.Items)
                .Select(i => i.Id)
                .Distinct()
                .ToList();

            var dbItems = await _context.MsJadwalDtls
                .Where(d => d.JadwalHdrId == id && allItemIds.Contains(d.Id))
                .ToListAsync();

            // Map incoming changes by Id
            var incomingMap = model.Terms.SelectMany(t => t.Items)
                .ToDictionary(i => i.Id, i => i);

            foreach (var d in dbItems)
            {
                if (incomingMap.TryGetValue(d.Id, out var inc))
                {
                    d.StartDate = inc.StartDate;
                    d.EndDate = inc.EndDate;
                    d.Hari = CalcDays(inc.StartDate, inc.EndDate);
                }
            }

            // Recalc header min/max dates & durasi
            var minStart = dbItems.Where(x => x.StartDate.HasValue).Select(x => x.StartDate!.Value).DefaultIfEmpty().Min();
            var maxEnd = dbItems.Where(x => x.EndDate.HasValue).Select(x => x.EndDate!.Value).DefaultIfEmpty().Max();

            hdr.TglMulai = (minStart == default) ? hdr.TglMulai : minStart;
            hdr.TglSelesai = (maxEnd == default) ? hdr.TglSelesai : maxEnd;
            hdr.JumlahHari = CalcDays(hdr.TglMulai, hdr.TglSelesai);

            await _context.SaveChangesAsync();

            TempData["success"] = "Perubahan jadwal berhasil disimpan.";
            return RedirectToAction(nameof(Detail), new { id, kategori = hdr.Kategori });
        }

        private static int? CalcDays(DateTime? s, DateTime? e)
        {
            if (!s.HasValue || !e.HasValue) return null;
            var days = (e.Value.Date - s.Value.Date).TotalDays + 1;
            if (days < 1) days = 1;
            return (int)days;
        }

        #endregion


        #region Calendar

        public sealed class JadwalCalendarVM
        {
            public Guid JadwalHdrId { get; set; }
            public DateTime TglMulai { get; set; }
            public DateTime TglSelesai { get; set; }
            public string SkemaPembayaran { get; set; } = "";
            public bool IsTermin => string.Equals(SkemaPembayaran, "termin", StringComparison.OrdinalIgnoreCase);

            public int TotalHariHdr { get; set; }   // JumlahHari dari MsJadwalHdr

            public List<DateTime> Dates { get; set; } = new();
            public List<JadwalCalendarRowVM> Rows { get; set; } = new();

            // Penanda sel hijau
            public HashSet<string> HasDailyByDtlAndDate { get; set; } = new(StringComparer.Ordinal);
            public HashSet<string> HasApprovedByDtlAndDate { get; set; } = new(StringComparer.Ordinal);
            public HashSet<string> HasRejectedByDtlAndDate { get; set; } = new(StringComparer.Ordinal);

            // Progress kumulatif per tanggal (%)
            public Dictionary<DateTime, double> ProgressRencana { get; set; } = new();

            // 🔥 tambahan untuk kolom "Hari" di Progress Rencana
            public int ProgressHariDone { get; set; }
        }

        public sealed class JadwalCalendarRowVM
        {
            public Guid DtlId { get; set; }
            public string Term { get; set; } = "";
            public string ItemPekerjaan { get; set; } = "";
            public int Hari { get; set; }
        }

        public sealed class VerifyDailyDto
        {
            public Guid JadwalHdrId { get; set; }   // 👈 id header jadwal
            public Guid JadwalDtlId { get; set; }
            public Guid SpkHdrId { get; set; }
            public string ReportDate { get; set; } = "";
            public bool IsMatch { get; set; }
            public string? Note { get; set; }
        }
        private async Task<Guid?> SaveSanggahanFileAsync(IFormFile? file, CancellationToken ct = default)
        {
            if (file == null || file.Length == 0) return null;

            // folder simpan (wwwroot/uploads)
            var root = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
            Directory.CreateDirectory(root);

            var stored = $"{Guid.NewGuid():N}{Path.GetExtension(file.FileName)}";
            var full = Path.Combine(root, stored);

            await using (var fs = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await file.CopyToAsync(fs, ct);
            }

            var fa = new FileAttachment
            {
                Id = Guid.NewGuid(),                          // Wajib set kalau tidak ada DEFAULT NEWID() di DB
                OriginalName = file.FileName,
                StoredName = stored,
                Size = file.Length,                             // bigint NOT NULL
                MimeType = file.ContentType ?? "application/octet-stream",
                UploadPath = "/uploads",
                UploadedAt = DateTime.Now       // datetime NOT NULL (bukan UTC)
            };

            _context.FileAttachments.Add(fa);   // pastikan pakai DbContext yang benar (_ctx atau _context)
            await _context.SaveChangesAsync(ct);

            return fa.Id;
        }

        [HttpGet("calendar/{id:guid}")]
        public async Task<IActionResult> Calendar(Guid id)
        {
            // 1) Header (periode, skema, jumlah hari)
            var hdr = await _context.MsJadwalHdrs
                .AsNoTracking()
                .Where(h => h.Id == id)
                .Select(h => new
                {
                    h.Id,
                    h.TglMulai,
                    h.TglSelesai,
                    h.SkemaPembayaran, // "termin"/"borongan"
                    h.JumlahHari
                })
                .FirstOrDefaultAsync();

            if (hdr == null) return NotFound("Jadwal header tidak ditemukan.");
            if (hdr.TglMulai == null || hdr.TglSelesai == null)
                return BadRequest("TglMulai / TglSelesai belum diisi.");

            var start = hdr.TglMulai.Value.Date;
            var end = hdr.TglSelesai.Value.Date;
            if (end < start) (start, end) = (end, start);

            // 2) Daftar tanggal (inklusif)
            var dates = new List<DateTime>();
            for (var d = start; d <= end; d = d.AddDays(1)) dates.Add(d);

            // 3) Rows: skema Termin/Borongan
            var isTermin = string.Equals(hdr.SkemaPembayaran ?? "", "termin", StringComparison.OrdinalIgnoreCase);
            List<JadwalCalendarRowVM> rows;

            if (isTermin)
            {
                rows = await (from d in _context.MsJadwalDtls.AsNoTracking()
                              join t in _context.MsTerminHdrs.AsNoTracking() on d.TerminId equals t.Id into jt
                              from t in jt.DefaultIfEmpty()
                              where d.JadwalHdrId == id
                              orderby d.Id
                              select new JadwalCalendarRowVM
                              {
                                  DtlId = d.Id,
                                  Term = t != null ? (t.NamaTermin ?? "-") : "-",
                                  ItemPekerjaan = d.NamaPekerjaan ?? "-",
                                  Hari = d.Hari ?? 0
                              }).ToListAsync();
            }
            else
            {
                rows = await _context.MsJadwalDtls
                    .AsNoTracking()
                    .Where(d => d.JadwalHdrId == id)
                    .OrderBy(d => d.Id)
                    .Select(d => new JadwalCalendarRowVM
                    {
                        DtlId = d.Id,
                        Term = "Borongan",
                        ItemPekerjaan = d.NamaPekerjaan ?? "-",
                        Hari = d.Hari ?? 0
                    })
                    .ToListAsync();
            }

            var rowIds = rows.Select(r => r.DtlId).ToList();
            var rowIdsSet = rowIds.ToHashSet();

            // 4) Pemetaan RabDetailId → MsJadwalDtl.Id
            var dtlMapByRabDetail = await _context.MsJadwalDtls
                .AsNoTracking()
                .Where(d => d.JadwalHdrId == id)
                .Select(d => new { d.Id, d.RabDetailId })
                .ToListAsync();

            var rabDetail_to_DtlId = dtlMapByRabDetail
                .Where(x => x.RabDetailId != null)
                .GroupBy(x => x.RabDetailId!.Value)
                .ToDictionary(g => g.Key, g => g.First().Id);

            // 5) SPK header terkait jadwal ini
            var spkHdrs = await _context.SpkHdrs
                .AsNoTracking()
                .Where(s => s.JadwalHdrId == id)
                .Select(s => new { s.Id, s.RabDetailId })
                .ToListAsync();

            var spkHdrIds = spkHdrs.Select(s => s.Id).ToList();
            var spkHdr_to_RabDetail = spkHdrs
                .Where(s => s.RabDetailId != null)
                .ToDictionary(s => s.Id, s => s.RabDetailId!.Value);

            // 6) Tanda HIJAU (ada laporan harian)
            var hasDaily = new HashSet<string>(StringComparer.Ordinal);
            if (spkHdrIds.Count > 0)
            {
                var daily = await _context.SpkDailyReports
                    .AsNoTracking()
                    .Where(dr => spkHdrIds.Contains(dr.SpkHdrId)
                              && dr.ReportDate >= start && dr.ReportDate <= end)
                    .Select(dr => new { dr.SpkHdrId, dr.ReportDate, dr.TerminDtlId })
                    .ToListAsync();

                foreach (var dr in daily)
                {
                    // Utama: map via SPK.RabDetailId → MsJadwalDtl
                    if (spkHdr_to_RabDetail.TryGetValue(dr.SpkHdrId, out var rabDetailId) &&
                        rabDetail_to_DtlId.TryGetValue(rabDetailId, out var dtlId) &&
                        rowIdsSet.Contains(dtlId))
                    {
                        hasDaily.Add($"{dtlId:N}|{dr.ReportDate:yyyy-MM-dd}");
                        continue;
                    }
                    // Fallback: bila TerminDtlId langsung menunjuk MsJadwalDtl.Id
                    if (dr.TerminDtlId != null && rowIdsSet.Contains(dr.TerminDtlId.Value))
                    {
                        hasDaily.Add($"{dr.TerminDtlId.Value:N}|{dr.ReportDate:yyyy-MM-dd}");
                    }
                }
            }

            // 7) Status review per tanggal (ambil entri terbaru)
            var reviewRows = await _context.SpkDailyReviews
                .AsNoTracking()
                .Where(rv => rv.ReportDate >= start && rv.ReportDate <= end
                             && rowIds.Contains(rv.JadwalDtlId))
                .ToListAsync();

            var latestReviews = reviewRows
                .GroupBy(rv => new { rv.JadwalDtlId, ReportDate = rv.ReportDate.Date })
                .Select(g => g
                    .OrderByDescending(x => x.CreatedAtUtc)
                    .ThenByDescending(x => x.Id)
                    .First())
                .ToList();

            var hasApproved = new HashSet<string>(
                latestReviews
                    .Where(r => r.IsMatch)
                    .Select(r => $"{r.JadwalDtlId:N}|{r.ReportDate:yyyy-MM-dd}"),
                StringComparer.Ordinal
            );

            var hasRejected = new HashSet<string>(
                latestReviews
                    .Where(r => !r.IsMatch)
                    .Select(r => $"{r.JadwalDtlId:N}|{r.ReportDate:yyyy-MM-dd}"),
                StringComparer.Ordinal
            );

            // 8) Progress kumulatif per tanggal
            var totalHariHdr = hdr.JumlahHari ?? 0;
            var workedPerDate = dates.ToDictionary(d => d, d => 0);
            foreach (var d in dates)
                workedPerDate[d] = hasDaily.Count(k => k.EndsWith($"|{d:yyyy-MM-dd}"));

            var progressDict = new Dictionary<DateTime, double>();
            int cumulativeDays = 0;
            foreach (var d in dates)
            {
                cumulativeDays += workedPerDate[d];
                var pct = totalHariHdr > 0 ? (cumulativeDays / (double)totalHariHdr) * 100.0 : 0.0;
                progressDict[d] = Math.Min(pct, 100.0);
            }

            // 9) VM
            var vm = new JadwalCalendarVM
            {
                JadwalHdrId = id,
                TglMulai = start,
                TglSelesai = end,
                SkemaPembayaran = hdr.SkemaPembayaran ?? "",
                TotalHariHdr = totalHariHdr,
                Dates = dates,
                Rows = rows,
                HasDailyByDtlAndDate = hasDaily,
                HasApprovedByDtlAndDate = hasApproved,
                HasRejectedByDtlAndDate = hasRejected,
                ProgressRencana = progressDict,
                ProgressHariDone = cumulativeDays
            };

            return View(vm); // Views/MsJadwal/Calendar.cshtml
        }


        private static IEnumerable<DateTime> DateRange(DateTime start, DateTime endInclusive)
        {
            for (var d = start; d <= endInclusive; d = d.AddDays(1))
                yield return d;
        }



        [HttpGet("DailyDetail")]
        public async Task<IActionResult> DailyDetail(Guid jadwalDtlId, DateTime date, bool readOnly = false)
        {
            var dDate = date.Date;

            var map = await _context.MsJadwalDtls
                .AsNoTracking()
                .Where(d => d.Id == jadwalDtlId)
                .Select(d => new { d.RabDetailId, d.NamaPekerjaan, d.JadwalHdrId })
                .FirstOrDefaultAsync();

            if (map == null)
                return PartialView("_DailyDetail", new List<SpkDailyDetailVM>());

            List<SpkDailyDetailVM> rows;

            if (readOnly)
            {
                // 🔴 PREVIEW dari review (tanpa ambil kolom DateTime lain)
                var reviewRows = await _context.SpkDailyReviews
                    .AsNoTracking()
                    .Where(rv => rv.JadwalDtlId == jadwalDtlId && rv.ReportDate == dDate)
                    .ToListAsync();

                var latestPerSpk = reviewRows
                    .GroupBy(rv => rv.SpkHdrId)
                    .Select(g => g.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).First())
                    .ToList();

                if (latestPerSpk.Count == 0)
                {
                    ViewBag.ReadOnly = true;
                    return PartialView("_DailyDetail", new List<SpkDailyDetailVM>());
                }

                var spkIds = latestPerSpk.Select(x => x.SpkHdrId).Distinct().ToList();

                var spkData = await _context.SpkHdrs
                    .AsNoTracking()
                    .Where(h => spkIds.Contains(h.Id))
                    .Select(h => new { h.Id, h.Nomor, h.Kontraktor, h.JenisPekerjaan })
                    .ToListAsync();

                var spkDict = spkData.ToDictionary(x => x.Id, x => x);

                rows = latestPerSpk
                    .Select(rv =>
                    {
                        spkDict.TryGetValue(rv.SpkHdrId, out var info);
                        return new SpkDailyDetailVM
                        {
                            Id = rv.Id,
                            JadwalHdrId = map.JadwalHdrId,
                            JadwalDtlId = jadwalDtlId,
                            SpkHdrId = rv.SpkHdrId,
                            ReportDate = rv.ReportDate,
                            NomorSpk = info?.Nomor,
                            Kontraktor = info?.Kontraktor,
                            JenisPekerjaan = info?.JenisPekerjaan,

                            IsUnit = false,
                            UnitTotal = null,
                            UnitDone = null,
                            QtyTotal = null,
                            QtyDone = null,

                            // Biarkan note & sanggahan di-hydrate oleh GetDailyReview
                            Note = null,
                            CreatedBy = null,
                            // CreatedAtUtc tetap default
                            NamaItemPekerjaan = map.NamaPekerjaan ?? "-",
                            AttachmentIdsJson = null
                        };
                    })
                    .OrderBy(r => r.NomorSpk)
                    .ToList();

                ViewBag.ReadOnly = true;
                return PartialView("_DailyDetail", rows);
            }

            // 🟩 EDIT dari laporan harian
            var spkHdrIds = (map.RabDetailId == null)
                ? new List<Guid>()
                : await _context.SpkHdrs.AsNoTracking()
                    .Where(h => h.RabDetailId == map.RabDetailId)
                    .Select(h => h.Id)
                    .ToListAsync();

            rows = await (
                from dr in _context.SpkDailyReports.AsNoTracking()
                join h in _context.SpkHdrs.AsNoTracking() on dr.SpkHdrId equals h.Id
                where dr.ReportDate == dDate &&
                      (spkHdrIds.Contains(dr.SpkHdrId) ||
                       (dr.TerminDtlId != null && dr.TerminDtlId == jadwalDtlId))
                orderby h.Nomor
                select new SpkDailyDetailVM
                {
                    Id = dr.Id,
                    JadwalHdrId = map.JadwalHdrId,
                    JadwalDtlId = jadwalDtlId,
                    SpkHdrId = dr.SpkHdrId,
                    ReportDate = dr.ReportDate,
                    NomorSpk = h.Nomor,
                    Kontraktor = h.Kontraktor,
                    JenisPekerjaan = h.JenisPekerjaan,

                    IsUnit = dr.IsUnit,
                    UnitTotal = dr.UnitTotal,
                    UnitDone = dr.UnitDone,
                    QtyTotal = dr.QtyTotal,
                    QtyDone = dr.QtyDone,

                    Note = dr.Note,
                    CreatedBy = dr.CreatedBy,
                    // ⛔ HILANGKAN baris ini untuk menghindari cast dari NVARCHAR:
                    // CreatedAtUtc = dr.CreatedAtUtc,

                    NamaItemPekerjaan = map.NamaPekerjaan ?? "-",
                    AttachmentIdsJson = dr.AttachmentIdsJson
                }
            ).ToListAsync();

            ViewBag.ReadOnly = false;
            return PartialView("_DailyDetail", rows);
        }

        [HttpGet("GetDailyReview")]
        public async Task<IActionResult> GetDailyReview(Guid spkHdrId, DateTime date)
        {
            var d = date.Date;

            var review = await _context.SpkDailyReviews
                .AsNoTracking()
                .Where(r => r.SpkHdrId == spkHdrId && r.ReportDate == d)
                .OrderByDescending(r => r.CreatedAtUtc)
                .ThenByDescending(r => r.Id)
                .FirstOrDefaultAsync();

            if (review == null)
            {
                return Json(new { ok = true, isMatch = true, note = (string?)null, sanggahan = Array.Empty<object>() });
            }

            var sanggahanList = new List<object>();

            if (review.SanggahanFileId.HasValue)
            {
                // ✅ PROJECTION ONLY: hindari kolom NULL non-nullable
                var f = await _context.FileAttachments
                    .AsNoTracking()
                    .Where(x => x.Id == review.SanggahanFileId.Value)
                    .Select(x => new
                    {
                        x.Id,
                        x.OriginalName,
                        x.StoredName,
                        x.UploadPath,
                        x.MimeType
                    })
                    .FirstOrDefaultAsync();

                if (f != null)
                {
                    var url = BuildFileUrlSafe(f.UploadPath, f.StoredName, Url); // helper aman (di bawah)
                    sanggahanList.Add(new
                    {
                        id = f.Id,
                        name = f.OriginalName,
                        mime = string.IsNullOrWhiteSpace(f.MimeType) ? "application/octet-stream" : f.MimeType,
                        url
                    });
                }
            }

            return Json(new
            {
                ok = true,
                isMatch = review.IsMatch,
                note = review.Note,
                sanggahan = sanggahanList
            });
        }

        // Helper aman tanpa ketergantungan ke property entity non-nullable
        private static string BuildFileUrlSafe(string? uploadPath, string? storedName, IUrlHelper url)
        {
            var stored = storedName ?? "";
            var up = (uploadPath ?? "").Trim();

            if (string.IsNullOrWhiteSpace(stored))
                return "#";

            if (up.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                up.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return $"{up.TrimEnd('/')}/{stored}";
            }

            if (up.StartsWith("~/"))
            {
                // OK
            }
            else if (up.StartsWith("/"))
            {
                up = "~" + up;
            }
            else
            {
                up = "~/" + up;
            }

            return url.Content($"{up.TrimEnd('/')}/{stored}");
        }



        [HttpGet("DailyAttachments")]
        public async Task<IActionResult> DailyAttachments(Guid spkHdrId, DateTime date)
        {
            var d = date.Date;

            // Cari laporan harian SPK pada tanggal itu
            var daily = await _context.SpkDailyReports
                .AsNoTracking()
                .Where(x => x.SpkHdrId == spkHdrId && x.ReportDate == d)
                .Select(x => x.AttachmentIdsJson)
                .FirstOrDefaultAsync();

            var files = new List<FileAttachmentVM>();

            if (!string.IsNullOrWhiteSpace(daily))
            {
                // Parse JSON GUID array: ["guid1","guid2",...]
                List<Guid>? ids = null;
                try
                {
                    ids = System.Text.Json.JsonSerializer.Deserialize<List<Guid>>(daily);
                }
                catch { /* ignore */ }

                if (ids != null && ids.Count > 0)
                {
                    files = await _context.FileAttachments
                        .AsNoTracking()
                        .Where(f => ids.Contains(f.Id))
                        .Select(f => new FileAttachmentVM
                        {
                            Id = f.Id,
                            OriginalName = f.OriginalName,
                            StoredName = f.StoredName,
                            UploadPath = f.UploadPath,
                            MimeType = f.MimeType
                        })
                        .ToListAsync();
                }
            }

            return PartialView("_DailyAttachments", files);
        }

        // ===== VM =====
        public sealed class SpkDailyDetailVM
        {
            public Guid Id { get; set; }
            public Guid JadwalHdrId { get; set; }
            public Guid JadwalDtlId { get; set; }
            public Guid SpkHdrId { get; set; }
            public DateTime ReportDate { get; set; }
            public string? NomorSpk { get; set; }
            public string? Kontraktor { get; set; }
            public string? JenisPekerjaan { get; set; }
            public bool IsUnit { get; set; }
            public int? UnitTotal { get; set; }
            public int? UnitDone { get; set; }
            public decimal? QtyTotal { get; set; }
            public decimal? QtyDone { get; set; }
            public string? Note { get; set; }
            public string? CreatedBy { get; set; }
            public DateTime CreatedAtUtc { get; set; }
            public string NamaItemPekerjaan { get; set; } = "-";
            public string? AttachmentIdsJson { get; set; }
        }

        public sealed class FileAttachmentVM
        {
            public Guid Id { get; set; }
            public string? OriginalName { get; set; }
            public string? StoredName { get; set; }
            public string? UploadPath { get; set; }
            public string? MimeType { get; set; }
            // Helper (opsional): URL akses file jika kamu punya endpoint download/preview
            public string Url => string.IsNullOrEmpty(UploadPath) || string.IsNullOrEmpty(StoredName)
                ? ""
                : $"{UploadPath.TrimEnd('/')}/{StoredName}";
        }


        [HttpPost("VerifyDaily")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyDaily(VerifyDailyDto dto, IFormFile? SanggahanFile, CancellationToken ct)
        {
            if (!DateTime.TryParseExact(dto.ReportDate, "yyyy-MM-dd",
                                        CultureInfo.InvariantCulture,
                                        DateTimeStyles.None, out var reportDate))
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Tanggal laporan tidak valid.");
                return RedirectToAction("Calendar", new { id = dto.JadwalHdrId });
            }

            if (!dto.IsMatch)
            {
                if (string.IsNullOrWhiteSpace(dto.Note))
                {
                    NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Catatan wajib diisi jika laporan tidak sesuai.");
                    return RedirectToAction("Calendar", new { id = dto.JadwalHdrId });
                }
                if (SanggahanFile == null || SanggahanFile.Length == 0)
                {
                    NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Dokumentasi sanggahan wajib diunggah jika laporan tidak sesuai.");
                    return RedirectToAction("Calendar", new { id = dto.JadwalHdrId });
                }
            }

            Guid? fileId = null;
            if (SanggahanFile != null && SanggahanFile.Length > 0)
                fileId = await SaveSanggahanFileAsync(SanggahanFile, ct);

            var review = new SpkDailyReview
            {
                Id = Guid.NewGuid(),
                SpkHdrId = dto.SpkHdrId,
                JadwalDtlId = dto.JadwalDtlId,
                ReportDate = reportDate.Date,
                IsMatch = dto.IsMatch,
                Note = dto.Note,
                SanggahanFileId = fileId,
                CreatedBy = User?.Identity?.Name ?? "system",
                CreatedAtUtc = DateTime.Now
            };

            _context.SpkDailyReviews.Add(review);
            await _context.SaveChangesAsync(ct);

            await UpdateSpkStatusIfCompleted(dto.SpkHdrId, ct);

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
            return RedirectToAction("Calendar", new { id = dto.JadwalHdrId });
        }

        private async Task UpdateSpkStatusIfCompleted(Guid spkHdrId, CancellationToken ct = default)
        {
            var reviewRows = await _context.SpkDailyReviews
                .AsNoTracking()
                .Where(rv => rv.SpkHdrId == spkHdrId)
                .ToListAsync(ct);

            var latestReviews = reviewRows
                .GroupBy(rv => rv.ReportDate.Date)
                .Select(g => g
                    .OrderByDescending(x => x.CreatedAtUtc)
                    .ThenByDescending(x => x.Id)
                    .First())
                .ToList();

            if (latestReviews.Count == 0 || latestReviews.Any(r => !r.IsMatch))
                return;

            var spk = await _context.SpkHdrs.FirstOrDefaultAsync(h => h.Id == spkHdrId, ct);
            if (spk == null || string.Equals(spk.Status, "CMPL", StringComparison.OrdinalIgnoreCase))
                return;

            spk.Status = "CMPL";
            await _context.SaveChangesAsync(ct);
        }
        #endregion

    }
}
