using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Models;
using PRPO.Infrastructure.Data;
using System.Threading.Tasks;
using PRPO.Core.Entities;
using Microsoft.AspNetCore.Mvc.Rendering;
using PRPO.Helpers;
using PRPO.Middlewares;
using Microsoft.EntityFrameworkCore.Metadata.Internal;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Security.Claims;
using StackExchange.Profiling.Internal;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using Microsoft.IdentityModel.Tokens;
using System.Text.RegularExpressions;
using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore.Storage;

namespace PRPO.Controllers
{
    [Authorize]

    [Route("Rancangan-Anggaran-Biaya")]
    public partial class RABController : Controller
    {
        private readonly AppDbContext _context;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly ErrorHandlerMiddleware _errorHandler;
        private readonly IConfiguration _configuration;
        private readonly IPermissionService _permissionService;
        private readonly IEmployeeService _employeeService;


        public RABController(AppDbContext context, IPermissionService permissionService, ErrorHandlerMiddleware errorHandler, IConfiguration configuration, DocumentNumberHelper documentNumberHelper, IEmployeeService employeeService)
        {
            _context = context;
            _documentNumberHelper = documentNumberHelper;
            _errorHandler = errorHandler;
            _configuration = configuration;
            _permissionService = permissionService;
            _employeeService = employeeService;
        }


        #region List RAB

        #region Index RAB
        [HttpGet("")]
        public IActionResult Index()
        {

            return View("Index");
        }

        [HttpGet("GetRabData")]
        public async Task<IActionResult> GetRAB(DateTime? startDate, DateTime? endDate, string status)
        {
            try
            {
                // 0) Kode Proyek dari klaim
                var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
                if (string.IsNullOrEmpty(kodeProyek))
                    return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });

                // 1) Rentang tanggal (default: 30 hari ke belakang s/d besok)
                startDate ??= DateTime.Now.Date.AddMonths(-1);
                endDate ??= DateTime.Now.Date.AddDays(1);
                var start = startDate.Value.Date;
                var end = endDate.Value.Date.AddDays(1); // eksklusif

                // 2) Query RAB + akumulasi biaya actual dari RabDetails
                var rabQuery =
                    from rab in _context.Rabs.AsNoTracking()
                    where rab.KodeProyek == kodeProyek
                          && rab.DibuatTanggal >= start
                          && rab.DibuatTanggal < end
                          && rab.IsDelete == false
                    join detail in _context.RabDetails.AsNoTracking()
                        on rab.Id equals detail.Rabhdrid into details
                    from d in details.DefaultIfEmpty()
                    group d by new
                    {
                        rab.Id,
                        rab.NoRAB,
                        rab.Tahap,
                        rab.TipeUnit,
                        rab.Total_Unit,
                        rab.Status,
                        rab.DibuatTanggal,
                        rab.DibuatOleh,
                        rab.DieditTanggal,
                        rab.DieditOleh,

                        rab.NamaApproval,
                        rab.WaktuApproval,
                        rab.NamaReject,
                        rab.KeteranganReject,
                        rab.WaktuReject,

                        rab.ApprovalDirector,
                        rab.NamaApprovalDirector,
                        rab.WaktuApprovalDirector,
                        rab.NamaRejectDirector,
                        rab.KeteranganRejectDirector,
                        rab.WaktuRejectDirector,

                        rab.NamaRevisionDirector,
                        rab.KeteranganRevisionDirector,
                        rab.WaktuRevisionDirector,
                        rab.NamaRevision,
                        rab.KeteranganRevision,
                        rab.WaktuRevision,

                        TipeDisplay = rab.TipeLookup.DisplayLookup,
                        KategoriDisplay = rab.KategoriLookup.DisplayLookup
                    }
                    into g
                    orderby g.Key.DibuatTanggal descending
                    select new
                    {
                        g.Key.Id,
                        g.Key.NoRAB,
                        g.Key.Tahap,
                        g.Key.TipeUnit,
                        g.Key.Total_Unit,
                        g.Key.Status,
                        g.Key.DibuatTanggal,
                        g.Key.DibuatOleh,
                        g.Key.DieditTanggal,
                        g.Key.DieditOleh,

                        g.Key.NamaApproval,
                        g.Key.WaktuApproval,
                        g.Key.NamaReject,
                        g.Key.KeteranganReject,
                        g.Key.WaktuReject,

                        g.Key.ApprovalDirector,
                        g.Key.NamaApprovalDirector,
                        g.Key.WaktuApprovalDirector,
                        g.Key.NamaRejectDirector,
                        g.Key.KeteranganRejectDirector,
                        g.Key.WaktuRejectDirector,

                        g.Key.NamaRevisionDirector,
                        g.Key.KeteranganRevisionDirector,
                        g.Key.WaktuRevisionDirector,
                        g.Key.NamaRevision,
                        g.Key.KeteranganRevision,
                        g.Key.WaktuRevision,

                        g.Key.TipeDisplay,
                        g.Key.KategoriDisplay,

                        // TotalBiayaActual = ∑ (Volume * Harga_Satuan_Actual)
                        // Volume bisa int? → cast ke decimal? sebelum ?? 0m
                        TotalBiayaActual = g.Sum(x =>
                            x != null
                                ? (((decimal?)x.Volume ?? 0m) * ((decimal?)x.Harga_Satuan_Actual ?? 0m))
                                : 0m
                        )
                    };

                var rabData = await rabQuery.ToListAsync();
                var rabIds = rabData.Select(r => r.Id).ToList();

                // 3) Ambil nama karyawan sekaligus
                var employeeCodes = new HashSet<string>();
                foreach (var r in rabData)
                {
                    if (!string.IsNullOrEmpty(r.DibuatOleh)) employeeCodes.Add(r.DibuatOleh);
                    if (!string.IsNullOrEmpty(r.DieditOleh)) employeeCodes.Add(r.DieditOleh);
                    if (!string.IsNullOrEmpty(r.NamaApproval)) employeeCodes.Add(r.NamaApproval);
                    if (!string.IsNullOrEmpty(r.NamaReject)) employeeCodes.Add(r.NamaReject);
                    if (!string.IsNullOrEmpty(r.NamaApprovalDirector)) employeeCodes.Add(r.NamaApprovalDirector);
                    if (!string.IsNullOrEmpty(r.NamaRejectDirector)) employeeCodes.Add(r.NamaRejectDirector);
                    if (!string.IsNullOrEmpty(r.NamaRevisionDirector)) employeeCodes.Add(r.NamaRevisionDirector);
                    if (!string.IsNullOrEmpty(r.NamaRevision)) employeeCodes.Add(r.NamaRevision);
                }
                var employeeNameDict = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

                // 4) Dana Terpakai - BOP (VERIF, CMPL)
                var danaTerpakaiBopDict =
                    await (from h in _context.BOPHdrs.AsNoTracking()
                           join d in _context.BOPDtls.AsNoTracking() on h.Id equals d.BOPId
                           where h.RABId.HasValue
                                 && rabIds.Contains(h.RABId.Value)
                                 && (h.Status == "VERIF" || h.Status == "CMPL")
                           group d by h.RABId.Value into g
                           select new
                           {
                               RabId = g.Key,
                               TotalDanaTerpakai = g.Sum(x => (decimal?)x.Total ?? 0m)
                           })
                    .ToDictionaryAsync(x => x.RabId, x => x.TotalDanaTerpakai);

                // 5) Dana Terpakai - PO (APPR, CMPL)
                //    TotalDetail = ∑ ((HargaSatuanActual ?? 0) * (Kuantitas ?? 0)) - diskon%
                //    PPN/Ongkir: pakai cast (decimal?)x.PPN agar ?? 0m selalu valid
                var danaTerpakaiPoDict =
                    await (from h in _context.TrPOHdrs.AsNoTracking()
                           where h.NoRab.HasValue
                                 && rabIds.Contains(h.NoRab!.Value)
                                 && ((h.Status ?? "") == "APPR" || (h.Status ?? "") == "CMPL")
                           select new
                           {
                               RabId = h.NoRab!.Value,
                               TotalDetail = _context.TrPODtls.AsNoTracking()
                                   .Where(d => d.PODhrId == h.Id)
                                   .Select(d =>
                                       (((decimal?)d.HargaSatuanActual ?? 0m) * ((decimal?)d.Kuantitas ?? 0m))
                                       - (
                                           (((decimal?)d.HargaSatuanActual ?? 0m) * ((decimal?)d.Kuantitas ?? 0m))
                                           * (((decimal?)d.Diskon ?? 0m) / 100m)
                                         )
                                   )
                                   .Sum(),
                               PPN = (decimal?)h.PPN ?? 0m,
                               Ongkir = (decimal?)h.Ongkir ?? 0m
                           })
                    .GroupBy(x => x.RabId)
                    .Select(g => new
                    {
                        RabId = g.Key,
                        TotalDanaTerpakai = g.Sum(x => x.TotalDetail + (x.TotalDetail * (x.PPN / 100m)) + x.Ongkir)
                    })
                    .ToDictionaryAsync(x => x.RabId, x => x.TotalDanaTerpakai);

                // 6) Dana Terpakai - SPK (APPR, CMPL)
                //    ---- OPTIONAL ----
                //    Default: kosong (agar compile walau DbSet SPK belum ada).
                //    Jika sudah ada DbSet & entity, UNCOMMENT blok di bawah dan sesuaikan nama entitas/properti.

                var danaTerpakaiSpkDict =
                    await (from h in _context.SpkHdrs.AsNoTracking()
                           where h.RabHdrId.HasValue
                                 && rabIds.Contains(h.RabHdrId!.Value)
                                 && ((h.Status ?? "") == "APPR" || (h.Status ?? "") == "CMPL")
                           group h by h.RabHdrId!.Value into g
                           select new
                           {
                               RabId = g.Key,
                               TotalDanaTerpakai = g.Sum(x =>
                                   (((decimal?)x.Kuantitas ?? 0m) * ((decimal?)x.HargaSatuan ?? 0m))
                               )
                           })
                    .ToDictionaryAsync(x => x.RabId, x => x.TotalDanaTerpakai);


                // 7) Mapping akhir
                var mappedData = rabData.Select(rab =>
                {
                    var bop = danaTerpakaiBopDict.GetValueOrDefault(rab.Id, 0m);
                    var po = danaTerpakaiPoDict.GetValueOrDefault(rab.Id, 0m);
                    var spk = danaTerpakaiSpkDict.GetValueOrDefault(rab.Id, 0m);
                    var danaTerpakai = bop + po + spk;

                    return new
                    {
                        rab.Id,
                        rab.NoRAB,
                        rab.Tahap,
                        rab.TipeUnit,
                        rab.Total_Unit,
                        rab.Status,

                        Tipe = rab.TipeDisplay ?? string.Empty,
                        Kategori = rab.KategoriDisplay ?? string.Empty,

                        rab.TotalBiayaActual,
                        HargaTerpakai = danaTerpakai,
                        HargaSelisih = rab.TotalBiayaActual - danaTerpakai,

                        DibuatOleh = string.IsNullOrEmpty(rab.DibuatOleh)
                            ? string.Empty
                            : employeeNameDict.GetValueOrDefault(rab.DibuatOleh, string.Empty),
                        DibuatTanggal = rab.DibuatTanggal.ToString("yyyy-MM-dd HH:mm"),

                        DieditOleh = string.IsNullOrEmpty(rab.DieditOleh)
                            ? string.Empty
                            : employeeNameDict.GetValueOrDefault(rab.DieditOleh, string.Empty),
                        DieditTanggal = rab.DieditTanggal?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,

                        NamaApproval = rab.NamaApproval ?? string.Empty,
                        WaktuApproval = rab.WaktuApproval?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,

                        NamaRevision = rab.NamaRevision ?? string.Empty,
                        WaktuRevision = rab.WaktuRevision?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                        KeteranganRevision = rab.KeteranganRevision ?? string.Empty,

                        NamaReject = rab.NamaReject ?? string.Empty,
                        WaktuReject = rab.WaktuReject?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                        KeteranganReject = rab.KeteranganReject ?? string.Empty,

                        NamaApprovalDirector = rab.NamaApprovalDirector ?? string.Empty,
                        WaktuApprovalDirector = rab.WaktuApprovalDirector?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,

                        NamaRevisionDirector = rab.NamaRevisionDirector ?? string.Empty,
                        WaktuRevisionDirector = rab.WaktuRevisionDirector?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                        KeteranganRevisionDirector = rab.KeteranganRevisionDirector ?? string.Empty,

                        NamaRejectDirector = rab.NamaRejectDirector ?? string.Empty,
                        WaktuRejectDirector = rab.WaktuRejectDirector?.ToString("yyyy-MM-dd HH:mm") ?? string.Empty,
                        KeteranganRejectDirector = rab.KeteranganRejectDirector ?? string.Empty,

                        CanEdit = rab.Status == "NEW",
                        CanSend = rab.Status == "NEW",
                        Candelete = rab.Status == "NEW",
                        CanView = true
                    };
                }).ToList();

                // 8) Filter status (opsional)
                if (!string.IsNullOrWhiteSpace(status))
                {
                    mappedData = mappedData
                        .Where(x => string.Equals(x.Status, status, StringComparison.OrdinalIgnoreCase))
                        .ToList();
                }

                // 9) Return
                return Json(new { data = mappedData });
            }
            catch (Exception ex)
            {
                return StatusCode(StatusCodes.Status500InternalServerError, new
                {
                    message = "Terjadi kesalahan saat memproses data RAB.",
                    error = ex.Message
                });
            }
        }



        [HttpGet("GetTipeOptions")]
        public async Task<IActionResult> GetTipeOptions()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var tipe = await _context.LookupDetails
                .Where(x => x.Kode == "RABTP")
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(tipe);
        }

        [HttpGet("GetKategoriOptions")]
        public async Task<IActionResult> GetKategoriOptions()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var kategori = await _context.LookupDetails
                .Where(x => x.Kode == "RABKG" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(kategori);
        }

        [HttpGet("GetDataById/{id}")]
        public async Task<IActionResult> GetDataById(string id)
        {
            if (!Guid.TryParse(id, out Guid guidId))
            {
                return BadRequest(new { message = "ID tidak valid" });
            }

            var data = await _context.Rabs
                .Where(r => r.Id == guidId) // Sekarang sama-sama Guid
                .Select(r => new
                {
                    Id = r.Id,
                    Tipe = r.Tipe,
                    Kategori = r.Kategori,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    TotalUnit = r.Total_Unit,
                })
                .FirstOrDefaultAsync();

            if (data == null)
            {
                return NotFound(new { message = "Data tidak ditemukan" });
            }

            return Json(data);
        }

        private async Task<string> GenerateNextTipeCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "RABTP")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        private async Task<string> GenerateNextKategoriCode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "RABKG")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }

        [HttpPost("Create-Tipe")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateTipe([FromBody] CreateTipeModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (string.IsNullOrEmpty(model.displayLookup))
                return Json(new { success = false, message = "Nama tipe tidak boleh kosong." });
            var newKode = await GenerateNextTipeCode();

            var lookupDetail = new LookupDetail
            {
                Kode = "RABTP",
                KodeLookup = newKode,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Tipe berhasil ditambahkan.", data = lookupDetail });
        }

        [HttpPost("Create-Kategori")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateKategori([FromBody] CreateTipeModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (string.IsNullOrEmpty(model.displayLookup))
                return Json(new { success = false, message = "Nama kategori tidak boleh kosong." });
            var newKodekg = await GenerateNextKategoriCode();

            var lookupDetail = new LookupDetail
            {
                Kode = "RABKG",
                KodeLookup = newKodekg,
                NilaiLookup = kodeProyek,
                DisplayLookup = model.displayLookup
            };

            _context.LookupDetails.Add(lookupDetail);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Kategori berhasil ditambahkan.", data = lookupDetail });
        }

        [HttpPost("Create-Rab")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateRab(Rab model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var NIKClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

            string documentCode = "RAB";
            var kodeRAB = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                                        .SelectMany(v => v.Errors)
                                        .Select(e => e.ErrorMessage)
                                        .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return View("Index");
            }

            try
            {

                model.NoRAB = kodeRAB;
                model.Status = "NEW";
                model.KodeProyek = kodeProyek;
                model.DibuatOleh = NIKClaim ?? "System";

                _context.Rabs.Add(model);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Terjadi Kesalahan", ex.Message);
                return View("Index");
            }
        }

        [HttpPut("SendSummitData/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendSummitData(Guid id)
        {
            try
            {
                var rab = await _context.Rabs.FindAsync(id);
                if (rab == null)
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Data tidak ditemukan.",
                        type = "error"
                    });
                }

                var rabdtl = await _context.RabDetails.Where(r => r.Rabhdrid == rab.Id).ToListAsync();
                if (!rabdtl.Any())
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Silahkan input Data detail terlebih dahulu",
                        type = "info"
                    });
                }

                if (rab.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari NEW.",
                        type = "warning"
                    });
                }

                // ===== Update status =====
                rab.Status = "SMBT";
                rab.Approval = 0;
                await _context.SaveChangesAsync();

                // ===== Enqueue notifikasi ke PRPO_PM & PRPO_Direktur (non-blok) =====
                try
                {
                    // Ambil nomor RAB (fallback beberapa properti umum)
                    string noRab =
                        (rab.GetType().GetProperty("NoRAB")?.GetValue(rab) as string) ??
                        (rab.GetType().GetProperty("NomorRAB")?.GetValue(rab) as string) ??
                        (rab.GetType().GetProperty("Nomor")?.GetValue(rab) as string) ??
                        rab.Id.ToString();

                    // URL detail (optional). Kalau mau TANPA url, set ke null saja.
                    var detailUrl = Url.Action("Detail", "RAB", new { id = rab.Id });
                    // string? detailUrl = null; // <-- kalau ingin notif tanpa URL

                    // helper lokal untuk enqueue ke satu user
                    void EnqueueToUser(string userId, string title, string message, byte severity, string type)
                    {
                        var payload = new NotificationPayload(
                            UserId: userId,
                            Title: title,
                            Message: message,
                            Url: detailUrl, // atau null jika tanpa URL
                            Severity: severity
                        );

                        _context.NotificationOutboxes.Add(new NotificationOutbox
                        {
                            Type = type,
                            Payload = System.Text.Json.JsonSerializer.Serialize(payload),
                            Status = 0
                        });
                    }

                    // helper lokal untuk query user by role lalu enqueue
                    async Task EnqueueToRoleAsync(string roleId, string typeLabel)
                    {
                        const string sql = @"
SELECT e.NIK
FROM UM_DB.dbo.UM_Employee e
JOIN UM_DB.dbo.UM_User u ON e.NIK = u.UserID
WHERE u.RoleID = @roleId";

                        using var conn = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                        using var cmd = new SqlCommand(sql, conn);
                        cmd.Parameters.AddWithValue("@roleId", roleId);
                        await conn.OpenAsync();
                        using var rd = await cmd.ExecuteReaderAsync();
                        while (await rd.ReadAsync())
                        {
                            var nik = rd.GetString(0);
                            EnqueueToUser(
                                nik,
                                "RAB Dikirim",
                                $"RAB dengan Nomor {noRab} membutuhkan persetujuan.",
                                severity: 2, // warning/info
                                type: $"RAB.Submitted.{typeLabel}"
                            );
                        }
                    }

                    // kirim ke 2 role
                    await EnqueueToRoleAsync("PRPO_PM", "PRPO_PM");
                    await EnqueueToRoleAsync("PRPO_Direktur", "PRPO_Direktur");

                    await _context.SaveChangesAsync();
                }
                catch
                {
                    // Jangan blokir UX jika enqueue notif gagal (opsional: log error)
                }

                return Ok(new
                {
                    success = true,
                    message = "Status berhasil diperbarui dan data telah dikirim.",
                    type = "success"
                });
            }
            catch (Exception ex)
            {
                return Ok(new
                {
                    success = false,
                    message = "Terjadi kesalahan internal server.",
                    type = "error",
                    error = ex.Message
                });
            }
        }

        [HttpPut("deteleData/{id}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteData(Guid id)
        {
            try
            {
                var rab = await _context.Rabs.FindAsync(id);
                if (rab == null)
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Data tidak ditemukan.",
                        type = "error"
                    });
                }



                if (rab.Status != "NEW")
                {
                    return Ok(new
                    {
                        success = false,
                        message = "Mau Ngapain Mas !! Status hanya bisa dikirim dari Delete.",
                        type = "warning"  // 👈 Warning (kuning)
                    });
                }

                // Update status
                rab.Status = "DEL";
                rab.IsDelete = true;
                rab.DieditOleh = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                rab.DieditTanggal = DateTime.Now;

                await _context.SaveChangesAsync();

                return Ok(new
                {
                    success = true,
                    message = "Status berhasil diperbarui dan data telah DiDelete.",
                    type = "success"
                });
            }
            catch (Exception ex)
            {
                // Log ex ke file jika perlu
                return Ok(new
                {
                    success = false,
                    message = "Terjadi kesalahan internal server.",
                    type = "error",
                    error = ex.Message
                });
            }
        }




        public class CreateTipeModel
        {
            public string displayLookup { get; set; }
            public string kodeLookup { get; set; }
        }


        #endregion

        #region Detail RAB

        [HttpGet("DetailRAB/{id}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var namaproyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;


            using var connection = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
            await connection.OpenAsync();

            const string query = @"
        SELECT EmployeeCode AS Id, AccountName AS Nama, EmployeeLevel AS Jabatan
        FROM DA..HRD_Employee
        WHERE isAktif = 'Y'";

            var personList = new List<dynamic>();

            using var command = new SqlCommand(query, connection);
            using var reader = await command.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                personList.Add(new
                {
                    Id = reader["Id"].ToString(),
                    Nama = reader["Nama"].ToString(),
                    Jabatan = reader["Jabatan"].ToString()
                });
            }

            ViewBag.PersonList = personList;
            ViewBag.Logistiks = personList; // Or load a different list if needed
            ViewBag.NamaProyek = namaproyek;
            ViewBag.KategoriBAList = _context.LookupDetails
                .Where(x => x.Kode == "BATP")
                .Select(x => new { x.KodeLookup, x.DisplayLookup })
                .ToList();

            var detail = await _context.Rabs
                .Where(r => r.Id == id)
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    r.TipeUnit,
                    r.Tahap,
                    r.Total_Unit,
                    StatusCode = r.Status,
                    Status = r.Status == "NEW" ? "New" :
                             r.Status == "SMBT" ? "Submitted" :
                             r.Status == "DRFT" ? "Draft" :
                             r.Status == "RVSD" ? "Revised" :
                             r.Status == "APPR" ? "Approved" :
                             r.Status == "DECL" ? "Decline" :
                             r.Status == "NAPD" ? "Nedd Approval Director" :
                             "Unknown",
                    Tipe = r.TipeLookup.DisplayLookup,
                    Kategori = r.KategoriLookup.DisplayLookup,
                })
                .FirstOrDefaultAsync();

            ViewBag.StatusCode = detail?.StatusCode;

            return View(detail);
        }

        [HttpGet("GetRabDetailData/{rabhdrid}")]
        public async Task<IActionResult> GetRABDetail(Guid rabhdrid)
        {
            var data = await GetRABDetailDataAsync(rabhdrid);
            return Json(new { data });
        }

        private async Task<List<object>> GetRABDetailDataAsync(Guid rabhdrid)
        {
            // 1. Eager-load
            var rawData = await _context.RabDetails
                .Include(r => r.UraianPekerjaan)
                .Include(r => r.UraianMaterial)
                .Include(r => r.Rab)
                .Where(r => r.Rabhdrid == rabhdrid && r.Status)
                .ToListAsync();

            var rabDetailIds = rawData.Select(r => r.Id).ToList();

            var referencedIds = new HashSet<Guid>();

            if (rabDetailIds.Count > 0)
            {
                var bopRefs = await _context.BOPDtls
                    .Where(d => d.Uraian_Material.HasValue && rabDetailIds.Contains(d.Uraian_Material.Value))
                    .Select(d => d.Uraian_Material!.Value)
                    .ToListAsync();

                var poRefs = await _context.TrPODtls
                    .Where(d => d.Uraian_Material.HasValue && rabDetailIds.Contains(d.Uraian_Material.Value))
                    .Select(d => d.Uraian_Material!.Value)
                    .ToListAsync();

                var spkRefs = await _context.SpkHdrs
                    .Where(s => s.RabDetailId.HasValue && rabDetailIds.Contains(s.RabDetailId.Value))
                    .Select(s => s.RabDetailId!.Value)
                    .ToListAsync();

                referencedIds.UnionWith(bopRefs);
                referencedIds.UnionWith(poRefs);
                referencedIds.UnionWith(spkRefs);
            }

            // 2. Ambil ID (Guid) yang tidak null
            var opsIds = rawData
                .Where(r => r.tipe_material?.ToLower() == "ops" && r.Uraian_material.HasValue)
                .Select(r => r.Uraian_material.Value)
                .Distinct()
                .ToList();

            var bahanIds = rawData
                .Where(r => r.tipe_material?.ToLower() == "bahan" && r.Uraian_material.HasValue)
                .Select(r => r.Uraian_material.Value)
                .Distinct()
                .ToList();

            // 3. Dictionary<Guid,string>
            var opsNames = await _context.MsSewas
                .Where(s => opsIds.Contains(s.Id))
                .ToDictionaryAsync(s => s.Id, s => s.namaItem);

            var bahanNames = await _context.MSInfrastrukturs
                .Where(m => bahanIds.Contains(m.Id))
                .ToDictionaryAsync(m => m.Id, m => m.NamaBarang);

            // 4. Karyawan
            var employeeCodes = new HashSet<string>();
            rawData.ForEach(r =>
            {
                if (!string.IsNullOrEmpty(r.DibuatOleh)) employeeCodes.Add(r.DibuatOleh);
                if (!string.IsNullOrEmpty(r.DubahOleh)) employeeCodes.Add(r.DubahOleh);
            });
            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // 5. Build hasil
            var results = rawData.Select(r =>
{
    var totalBiaya = r.Volume * r.Harga_Satuan;
    var totalBiayaActual = r.VolumeActual * r.Harga_Satuan_Actual;

    string uraianMaterialNama = r.tipe_material?.ToLower() switch
    {
        "ops" when r.Uraian_material.HasValue &&
                   opsNames.TryGetValue(r.Uraian_material.Value, out var o) => o ?? "",
        "bahan" when r.Uraian_material.HasValue &&
                     bahanNames.TryGetValue(r.Uraian_material.Value, out var b) => b ?? "",
        _ => r.UraianMaterial?.ToString() ?? ""
    };

    return new
    {
        r.Id,
        r.Jenis,
        r.Volume,
        Pekerjaan = r.UraianPekerjaan?.NamaPekerjaan,
        Material = uraianMaterialNama,
        r.VolumeActual,
        SisaVolume = r.Volume - r.VolumeActual,
        r.Catatan,
        r.Satuan,
        r.Harga_Satuan,
        Total_Biaya = totalBiaya,
        HargaSatuanActual = r.Harga_Satuan_Actual,
        TotalBiayaActual = totalBiayaActual,
        Selisih = totalBiaya - totalBiayaActual,
        DibuatOleh = !string.IsNullOrEmpty(r.DibuatOleh)
                        ? employeeNames.GetValueOrDefault(r.DibuatOleh, "")
                        : "",
        WaktuDibuat = r.WaktuDibuat.HasValue
                        ? r.WaktuDibuat.Value.ToString("dd-MMM-yyyy HH:mm")
                        : null,
        DubahOleh = !string.IsNullOrEmpty(r.DubahOleh)
                        ? employeeNames.GetValueOrDefault(r.DubahOleh, "")
                        : "",
        WaktuDiubah = r.WaktuDiubah.HasValue
                        ? r.WaktuDiubah.Value.ToString("dd-MMM-yyyy HH:mm")
                        : null,
        r.Harga_Satuan_IsEdit,
        r.Volume_IsEdit,
        HasReference = referencedIds.Contains(r.Id),
        canview = r.Rab.Status != "NEW",
        r.UpdateDetail
    };
})
.Cast<object>()
.ToList();

            return results;
        }

        [HttpGet("GetRabDetailHistory/{rabhdrid}")]
        public async Task<IActionResult> GetRabDetailHistory(Guid rabhdrid)
        {
            var histories = await _context.RabDetailHistories
                .Where(h => h.RabId == rabhdrid)
                .OrderByDescending(h => h.TanggalPerubahan)
                .ToListAsync();

            var employeeCodes = histories
                .Where(h => !string.IsNullOrEmpty(h.DibuatOleh))
                .Select(h => h.DibuatOleh!)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var employeeNames = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            var data = histories.Select(h => new
            {
                h.Id,
                Action = string.IsNullOrEmpty(h.Action) ? "Update Detail" : h.Action,
                TanggalSebelum = h.TanggalSebelum.HasValue
                    ? h.TanggalSebelum.Value.ToString("dd-MMM-yyyy HH:mm")
                    : "-",
                TanggalPerubahan = h.TanggalPerubahan.ToString("dd-MMM-yyyy HH:mm"),
                Oleh = string.IsNullOrEmpty(h.DibuatOleh)
                    ? "-"
                    : employeeNames.GetValueOrDefault(h.DibuatOleh, h.DibuatOleh)
            });

            return Json(new { data });
        }

        [HttpGet("GetRabDetailHistoryDetail/{historyId}")]
        public async Task<IActionResult> GetRabDetailHistoryDetail(Guid historyId)
        {
            var details = await _context.RabDetailHistoryItems
                .Where(i => i.HistoryId == historyId)
                .OrderBy(i => i.Sequence)
                .Select(i => new
                {
                    i.Sequence,
                    i.Jenis,
                    i.Pekerjaan,
                    i.Material,
                    i.Satuan,
                    i.VolumeActual,
                    i.HargaSatuanActual,
                    i.Total
                })
                .ToListAsync();

            return Json(new { data = details });
        }


        [HttpGet("AddDetailRAB/{id}")]
        public async Task<IActionResult> AddDetail(Guid id, [FromQuery] string mode = "add")
        {
            // normalisasi mode
            mode = string.IsNullOrWhiteSpace(mode) ? "add" : mode.ToLowerInvariant();
            if (mode != "add" && mode != "update") mode = "add";

            var rabData = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(x => x.Id == id)
                .Select(r => new
                {
                    IdRAB = r.Id,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    Tipe = r.TipeLookup.DisplayLookup,
                    Kategori = r.KategoriLookup.DisplayLookup
                })
                .FirstOrDefaultAsync();

            if (rabData == null) return NotFound();

            var lookupCodes = new[] { "UPRDGR", "USTUAN", "IPRDGR", "ISTUAN", "TPRDTI", "IPRDMR", "SPRDGR", "SSTUAN" };
            var lookups = await _context.LookupDetails
                .Where(ld => lookupCodes.Contains(ld.Kode))
                .ToDictionaryAsync(ld => ld.Kode + "_" + ld.KodeLookup, ld => ld.DisplayLookup);

            // pekerjaan
            var pekerjaanData = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .ToListAsync();

            var pekerjaanList = pekerjaanData.Select(p => new
            {
                p.Id,
                p.KodePekerjaan,
                p.NamaPekerjaan,
                GroupId = lookups.GetValueOrDefault("UPRDGR_" + p.GroupId, ""),
                SatuanId = lookups.GetValueOrDefault("USTUAN_" + p.SatuanId, "")
            }).ToList();

            // material
            var materialData = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true)
                .ToListAsync();

            var materialList = materialData.Select(m => new
            {
                m.Id,
                m.KodeBarang,
                m.NamaBarang,
                GroupId = lookups.GetValueOrDefault("IPRDGR_" + m.GroupId, ""),
                SatuanId = lookups.GetValueOrDefault("ISTUAN_" + m.SatuanId, ""),
                TipeId = lookups.GetValueOrDefault("TPRDTI_" + m.TipeId, ""),
                MerkId = lookups.GetValueOrDefault("IPRDMR_" + m.MerkId, "")
            }).ToList();

            // sewa
            var sewaData = await _context.MsSewas
                .Where(x => x.IsActive == true)
                .ToListAsync();

            var sewalist = sewaData.Select(m => new
            {
                m.Id,
                m.kodeItem,
                m.namaItem,
                GroupId = lookups.GetValueOrDefault("SPRDGR_" + m.GroupId, ""),
                SatuanId = lookups.GetValueOrDefault("SSTUAN_" + m.SatuanId, "")
            }).ToList();

            ViewBag.pekerjaanList = pekerjaanList;
            ViewBag.materialList = materialList;
            ViewBag.sewalist = sewalist;
            ViewBag.Tipe = rabData.Tipe;
            ViewBag.Kategori = rabData.Kategori;
            ViewBag.Tahap = rabData.Tahap;
            ViewBag.TipeUnit = rabData.TipeUnit;
            ViewBag.IdRAB = rabData.IdRAB;

            // === penanda mode & form action ===
            ViewBag.Mode = mode; // "add" | "update"
            ViewBag.FormAction = mode == "update" ? "UpdateRABDetail" : "CreateRAB";

            return View();
        }

        [HttpGet("GetSewaById")]
        public async Task<IActionResult> GetSewaById(Guid id)
        {
            var data = await _context.MsSewas
                .Where(x => x.Id == id)
                .Select(x => new { 
                    satuan = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == x.SatuanId && ld.Kode == "SSTUAN").DisplayLookup,
                    hargaSatuan = x.HargaSatuan 
                })
                .FirstOrDefaultAsync();
            return Json(data);
        }

        [HttpGet("GetPekerjaanData")]
        public async Task<IActionResult> GetPekerjaanData()
        {
            var pekerjaanData = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .Select(p => new {
                    p.Id,
                    p.KodePekerjaan,
                    p.NamaPekerjaan,
                    GroupId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == p.GroupId && ld.Kode == "UPRDGR").DisplayLookup,
                    SatuanId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == p.SatuanId && ld.Kode == "USTUAN").DisplayLookup
                })
                .ToListAsync();
            return Json(new { data = pekerjaanData });
        }

        [HttpGet("GetMaterialData")]
        public async Task<IActionResult> GetMaterialData()
        {
            var materialData = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true)
                .Select(m => new {
                    m.Id,
                    m.KodeBarang,
                    m.NamaBarang,
                    GroupId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == m.GroupId && ld.Kode == "IPRDGR").DisplayLookup,
                    SatuanId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == m.SatuanId && ld.Kode == "ISTUAN").DisplayLookup,
                    TipeId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == m.TipeId && ld.Kode == "TPRDTI").DisplayLookup,
                    MerkId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == m.MerkId && ld.Kode == "IPRDMR").DisplayLookup
                })
                .ToListAsync();
            return Json(new { data = materialData });
        }

        [HttpGet("GetSewaData")]
        public async Task<IActionResult> GetSewaData()
        {
            var sewaData = await _context.MsSewas
                .Where(x => x.IsActive == true)
                .Select(s => new {
                    s.Id,
                    s.kodeItem,
                    s.namaItem,
                    GroupId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == s.GroupId && ld.Kode == "SPRDGR").DisplayLookup,
                    SatuanId = _context.LookupDetails.FirstOrDefault(ld => ld.KodeLookup == s.SatuanId && ld.Kode == "SSTUAN").DisplayLookup
                })
                .ToListAsync();
            return Json(new { data = sewaData });
        }

        [HttpGet("GetPekerjaanById")]
        public async Task<IActionResult> GetPekerjaanById(Guid id)
        {
            var upah = await (from p in _context.MsUpahs
                              join ld in _context.LookupDetails on new { Kode = "USTUAN", KodeLookup = p.SatuanId } equals new { ld.Kode, ld.KodeLookup } into lookups
                              from l in lookups.DefaultIfEmpty()
                              where p.Id == id
                              select new
                              {
                                  satuan = p.SatuanId,
                                  hargaSatuan = p.HargaSatuan,
                                  satuanNama = l.DisplayLookup ?? ""
                              }).FirstOrDefaultAsync();

            return Json(new
            {
                satuan = upah?.satuanNama,
                hargaSatuan = upah?.hargaSatuan
            });
        }

        [HttpGet("GetMaterialById")]
        public async Task<IActionResult> GetMaterialById(Guid id)
        {
            var material = await (from m in _context.MSInfrastrukturs
                                  join ld in _context.LookupDetails on new { Kode = "ISTUAN", KodeLookup = m.SatuanId } equals new { ld.Kode, ld.KodeLookup } into lookups
                                  from l in lookups.DefaultIfEmpty()
                                  where m.Id == id
                                  select new
                                  {
                                      satuan = m.SatuanId,
                                      hargaSatuan = m.HargaSatuan,
                                      satuanNama = l.DisplayLookup ?? ""
                                  }).FirstOrDefaultAsync();

            return Json(new
            {
                satuan = material?.satuanNama,
                hargaSatuan = material?.hargaSatuan
            });
        }

        [HttpPost("CreateRAB")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddDetail(RabDetail rabDetail)
        {
            // baca mode dari form: default = add
            var mode = (Request?.Form["Mode"].ToString() ?? "add").Trim().ToLowerInvariant();
            if (mode != "add" && mode != "update") mode = "add";

            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
                    .SelectMany(v => v.Errors)
                    .Select(e => e.ErrorMessage)
                    .ToList();

                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                return RedirectToAction(nameof(Index));
            }

            // Cek status hanya untuk ADD (bukan update)
            if (mode == "add")
            {
                string status = await CekStatusRabDhrid(rabDetail.Rabhdrid);
                if (!string.Equals(status, "New", StringComparison.OrdinalIgnoreCase))
                {
                    NotificationHelper.SetNotification(TempData, "error", "Gagal Menyimpan Data", "Data tidak tersimpan karena status RAB bukan New.");
                    return RedirectToAction("Detail", new { id = rabDetail.Rabhdrid });
                }
            }

            try
            {
                var nik = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;

                // INSERT baris baru, bedanya hanya flag UpdateDetail
                var entity = new RabDetail
                {
                    Id = Guid.NewGuid(),
                    Rabhdrid = rabDetail.Rabhdrid,
                    Catatan = rabDetail.Catatan,
                    Jenis = rabDetail.Jenis,
                    tipe_material = rabDetail.tipe_material,
                    Uraian_pekerjaan = rabDetail.Uraian_pekerjaan,
                    Uraian_material = rabDetail.Uraian_material,
                    Volume = rabDetail.Volume,
                    VolumeActual = rabDetail.Volume,           // awal = sama
                    Satuan = rabDetail.Satuan,
                    Harga_Satuan = rabDetail.Harga_Satuan,
                    Harga_Satuan_Actual = rabDetail.Harga_Satuan,     // awal = sama
                    Total_Biaya = rabDetail.Total_Biaya,
                    Status = rabDetail.Status,
                    DibuatOleh = nik,
                    WaktuDibuat = DateTime.Now,

                    // ⬇️ INI POINTNYA
                    UpdateDetail = (mode == "update")
                };

                _context.RabDetails.Add(entity);
                await _context.SaveChangesAsync();

                var msg = mode == "update" ? "Data update-detail berhasil disimpan." : "Data berhasil disimpan.";
                NotificationHelper.SetNotification(TempData, "success", "Berhasil", msg);
                return RedirectToAction("Detail", new { id = rabDetail.Rabhdrid });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                NotificationHelper.SetNotification(TempData, "error", "Gagal", "Terjadi kesalahan saat menyimpan.");
                return RedirectToAction("Detail", new { id = rabDetail.Rabhdrid });
            }
        }

        private async Task<string> CekStatusRabDhrid(Guid id)
        {
            var data = await _context.Rabs
                .Where(r => r.Id == id)
                .Select(r => new { r.Status })
                .FirstOrDefaultAsync();

            return data?.Status ?? "Unknown";
        }

        private async Task<bool> IsRabDetailReferencedAsync(Guid detailId, string? jenis)
        {
            var jenisCode = jenis?.ToUpperInvariant();

            if (string.IsNullOrEmpty(jenisCode) || jenisCode == "BOP")
            {
                if (await _context.BOPDtls.AnyAsync(x => x.Uraian_Material == detailId))
                {
                    return true;
                }
            }

            if (string.IsNullOrEmpty(jenisCode) || jenisCode == "PO")
            {
                if (await _context.TrPODtls.AnyAsync(x => x.Uraian_Material == detailId))
                {
                    return true;
                }
            }

            if (string.IsNullOrEmpty(jenisCode) || jenisCode == "SPK")
            {
                if (await _context.SpkHdrs.AnyAsync(x => x.RabDetailId == detailId))
                {
                    return true;
                }
            }

            return false;
        }

        [HttpDelete("DeleteRAB/{id}")]
        public async Task<IActionResult> Delete(Guid id)
        {
            var rabDetail = await _context.RabDetails.FindAsync(id);
            if (rabDetail == null)
            {
                return NotFound();
            }

            if (await IsRabDetailReferencedAsync(id, rabDetail.Jenis))
            {
                return BadRequest(new { message = "Data detail sudah digunakan dan tidak dapat dihapus." });
            }

            rabDetail.Status = false;

            _context.RabDetails.Update(rabDetail);
            await _context.SaveChangesAsync();

            return Ok(new { message = "Data berhasil disoft delete." });
        }

        [HttpPost("UpdateVolumeHarga")]
        public async Task<IActionResult> UpdateVolumeHarga(Guid id, int volume, decimal hargaSatuan)
        {
            var detail = await _context.RabDetails.FindAsync(id);
            if (detail == null)
                return NotFound();

            if (await IsRabDetailReferencedAsync(id, detail.Jenis))
            {
                return BadRequest(new { success = false, message = "Data detail sudah digunakan dan tidak dapat diedit." });
            }

            var nik = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "System";

            bool volumeChanged = detail.VolumeActual != volume;
            bool hargaChanged = detail.Harga_Satuan_Actual != hargaSatuan;

            // hanya update nilai actual (bukan planned)
            detail.VolumeActual = volume;
            detail.Harga_Satuan_Actual = hargaSatuan;

            // tidak ubah Total_Biaya planned, cukup update waktu/flag
            detail.DubahOleh = nik;
            detail.WaktuDiubah = DateTime.Now;

            if (volumeChanged)
                detail.Volume_IsEdit = true;

            if (hargaChanged)
                detail.Harga_Satuan_IsEdit = true;

            await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                message = "Data berhasil diperbarui",
                volumeActual = detail.VolumeActual,
                hargaSatuanActual = detail.Harga_Satuan_Actual
            });
        }


        [HttpPost("SubmitUpdateToNew")]
        public async Task<IActionResult> SubmitUpdateToNew(Guid id)
        {
            var rabHdr = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == id);
            if (rabHdr == null)
                return NotFound();

            if (!string.Equals(rabHdr.Status, "APPR", StringComparison.OrdinalIgnoreCase))
            {
                return BadRequest(new { success = false, message = "Status RAB harus Approve." });
            }

            List<RabDetail> pendingUpdateDetails = await _context.RabDetails
                .Where(r => r.Rabhdrid == id && r.UpdateDetail && r.Status)
                .ToListAsync();

            if (!pendingUpdateDetails.Any())
            {
                return BadRequest(new { success = false, message = "Tidak ada data update detail yang perlu disubmit." });
            }

            List<RabDetail> existingDetails = new List<RabDetail>();

            var nik = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "System";
            var now = DateTime.Now;

            var executionStrategy = _context.Database.CreateExecutionStrategy();

            try
            {
                await executionStrategy.ExecuteAsync(async () =>
                {
                    await using var transaction = await _context.Database.BeginTransactionAsync();

                    pendingUpdateDetails = await _context.RabDetails
                        .Where(r => r.Rabhdrid == id && r.UpdateDetail && r.Status)
                        .ToListAsync();

                    if (!pendingUpdateDetails.Any())
                    {
                        throw new InvalidOperationException("PENDING_NOT_FOUND");
                    }

                    existingDetails = await _context.RabDetails
                        .Include(r => r.UraianPekerjaan)
                        .Include(r => r.UraianMaterial)
                        .Where(r => r.Rabhdrid == id && !r.UpdateDetail && r.Status)
                        .ToListAsync();

                    var opsIds = existingDetails
                        .Where(r => string.Equals(r.tipe_material, "ops", StringComparison.OrdinalIgnoreCase) && r.Uraian_material.HasValue)
                        .Select(r => r.Uraian_material!.Value)
                        .Distinct()
                        .ToList();

                    var bahanIds = existingDetails
                        .Where(r => string.Equals(r.tipe_material, "bahan", StringComparison.OrdinalIgnoreCase) && r.Uraian_material.HasValue)
                        .Select(r => r.Uraian_material!.Value)
                        .Distinct()
                        .ToList();

                    var opsNames = opsIds.Count == 0
                        ? new Dictionary<Guid, string>()
                        : await _context.MsSewas
                            .Where(s => opsIds.Contains(s.Id))
                            .ToDictionaryAsync(s => s.Id, s => s.namaItem ?? string.Empty);

                    var bahanNames = bahanIds.Count == 0
                        ? new Dictionary<Guid, string>()
                        : await _context.MSInfrastrukturs
                            .Where(m => bahanIds.Contains(m.Id))
                            .ToDictionaryAsync(m => m.Id, m => m.NamaBarang ?? string.Empty);

                    var history = new RabDetailHistory
                    {
                        Id = Guid.NewGuid(),
                        RabId = id,
                        Action = "Submit Update Detail",
                        TanggalSebelum = rabHdr.DieditTanggal ?? rabHdr.DibuatTanggal,
                        TanggalPerubahan = now,
                        DibuatOleh = nik,
                        DibuatTanggal = now
                    };

                    var historyItems = new List<RabDetailHistoryItem>();
                    var sequence = 1;
                    foreach (var item in existingDetails)
                    {
                        var total = item.VolumeActual * item.Harga_Satuan_Actual;
                        var materialName = item.tipe_material?.ToLower() switch
                        {
                            "ops" when item.Uraian_material.HasValue && opsNames.TryGetValue(item.Uraian_material.Value, out var ops) => ops,
                            "bahan" when item.Uraian_material.HasValue && bahanNames.TryGetValue(item.Uraian_material.Value, out var bahan) => bahan,
                            _ => item.UraianMaterial?.NamaBarang ?? string.Empty
                        };

                        historyItems.Add(new RabDetailHistoryItem
                        {
                            Id = Guid.NewGuid(),
                            HistoryId = history.Id,
                            Sequence = sequence++,
                            Jenis = item.Jenis,
                            Pekerjaan = item.UraianPekerjaan?.NamaPekerjaan,
                            Material = materialName,
                            Satuan = item.Satuan,
                            VolumeActual = item.VolumeActual,
                            HargaSatuanActual = item.Harga_Satuan_Actual,
                            Total = total
                        });
                    }

                    if (historyItems.Count > 0)
                    {
                        history.Items = historyItems;
                        _context.RabDetailHistories.Add(history);
                        _context.RabDetailHistoryItems.AddRange(historyItems);
                    }

                    foreach (var updateItem in pendingUpdateDetails)
                    {
                        updateItem.DubahOleh = nik;
                        updateItem.WaktuDiubah = now;
                    }

                    rabHdr.Status = "NEW";
                    rabHdr.Approval = null;
                    rabHdr.ApprovalDirector = null;
                    rabHdr.DieditOleh = nik;
                    rabHdr.DieditTanggal = now;

                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();
                });

                return Ok(new { success = true, message = "Status RAB berhasil diubah menjadi NEW." });
            }
            catch (InvalidOperationException ex) when (ex.Message == "PENDING_NOT_FOUND")
            {
                return BadRequest(new { success = false, message = "Tidak ada data update detail yang perlu disubmit." });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Terjadi kesalahan: " + ex.Message });
            }
        }
        #endregion

        #region Berita Acara

        [HttpGet("GetBAContent")]
        public IActionResult GetBAContent(Guid id)
        {
            return PartialView("_PartialBA");
        }


        [HttpGet("GetDataRABBA/{rabhdrid}")]
        public async Task<IActionResult> GetData(Guid rabhdrid)
        {
            var culture = new System.Globalization.CultureInfo("en-US");

            // --- 🔹 Ambil data BA dulu ---
            var rawData = await _context.TrRAB_BAHdrs
                .Where(x => x.No_RAB == rabhdrid && x.IsActive == true)
                .Select(x => new
                {
                    x.Id,
                    Noba = _context.Rabs
                        .Where(r => r.Id == x.No_RAB)
                        .Select(r => r.NoRAB)
                        .FirstOrDefault(),

                    KeterangaBa = _context.LookupDetails
                        .Where(ld => ld.Id == x.Keterangan_BA)
                        .Select(ld => ld.DisplayLookup)
                        .FirstOrDefault(),
                    x.Site_Manager,
                    x.Logistik,
                    x.DibuatOleh,
                    x.DibuatTanggal,
                    x.DieditOleh,
                    x.DieditTanggal
                })
                .ToListAsync();

            // --- 🔹 Kumpulkan kode karyawan (dibuat & diedit) ---
            var employeeCodes = new HashSet<string>();
            foreach (var item in rawData)
            {
                if (!string.IsNullOrEmpty(item.DibuatOleh)) employeeCodes.Add(item.DibuatOleh);
                if (!string.IsNullOrEmpty(item.DieditOleh)) employeeCodes.Add(item.DieditOleh);
            }

            // --- 🔹 Ambil nama karyawan sekaligus ---
            var employeeNameDict = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // --- 🔹 Mapping final dengan nama lengkap ---
            var data = rawData.Select(x => new
            {
                x.Id,
                Noba = x.Noba,
                KeterangaBa = x.KeterangaBa,
                x.Site_Manager,
                x.Logistik,

                DibuatOleh = string.IsNullOrEmpty(x.DibuatOleh)
                    ? "-"
                    : employeeNameDict.GetValueOrDefault(x.DibuatOleh, x.DibuatOleh),
                DibuatTanggal = x.DibuatTanggal.HasValue
                    ? x.DibuatTanggal.Value.ToString("dd-MMM-yyyy HH:mm", culture)
                    : "-",

                DieditOleh = string.IsNullOrEmpty(x.DieditOleh)
                    ? "-"
                    : employeeNameDict.GetValueOrDefault(x.DieditOleh, x.DieditOleh),
                DieditTanggal = x.DieditTanggal.HasValue
                    ? x.DieditTanggal.Value.ToString("dd-MMM-yyyy HH:mm", culture)
                    : "-"
            }).ToList();

            return Json(new { data });
        }

        private async Task<string> GenerateNextKategoriBACode()
        {

            var lastRecord = await _context.LookupDetails
                .Where(x => x.Kode == "BATP")
                .OrderByDescending(x => x.KodeLookup)
                .FirstOrDefaultAsync();

            int nextNumber = 1;
            if (lastRecord != null && int.TryParse(lastRecord.KodeLookup, out int lastNumber))
            {
                nextNumber = lastNumber + 1;
            }

            return nextNumber.ToString("D3"); // Format 3 digit: 001, 002, dst
        }


        [HttpPost("CreateBA")]
        public async Task<IActionResult> CreateBA(TrRAB_BAHdr rabBADetail)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage).ToList();
                NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", string.Join("|", errors));
                // NotificationHelper.SetNotification(TempData, "error", "Validasi Gagal", "Harap lengkapi data BA RAB dengan benar.");
                return RedirectToAction("DetailRAB", "Rancangan-Anggaran-Biaya", new { id = rabBADetail.No_RAB });
            }

            var Nama_proyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var date = DateTime.Now;
            var nama = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "System";
            var isactive = true;
            var status = "SMBT";
            string documentCode = "RABBA";
            var No_BA = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(documentCode, tanggal: DateTime.Now);
            var rab = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == rabBADetail.No_RAB);

            if (rab.Status == "NEW")
            {
                NotificationHelper.SetNotification(TempData, "error", "BA RAB tidak tersimpan ", "RAB belum disubmit Atau Di approve");
            }



            try
            {
                // Set data BA Header
                rabBADetail.Nama_proyek = Nama_proyek;
                rabBADetail.DibuatTanggal = date;
                rabBADetail.DibuatOleh = nama;
                rabBADetail.IsActive = isactive;
                rabBADetail.Status = status;
                rabBADetail.No_BA = No_BA;

                // Simpan ke tabel TrRAB_BAHdr
                _context.TrRAB_BAHdrs.Add(rabBADetail);

                if (rab != null)
                {
                    rab.Status = "NEW";
                    rab.Approval = null;
                    _context.Rabs.Update(rab);
                }

                await _context.SaveChangesAsync();

                return RedirectToAction("AddDetailRABBA", "Rancangan-Anggaran-Biaya", new { id = rabBADetail.Id });
            }
            catch (Exception ex)
            {
                NotificationHelper.SetNotification(TempData, "error", "Terjadi Kesalahan", ex.Message);
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                return RedirectToAction("DetailRAB", "Rancangan-Anggaran-Biaya", new { id = rabBADetail.No_RAB });
            }
        }

        [HttpGet("GetKategoriBAList")]
        public async Task<IActionResult> GetKategoriBAList()
        {

            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }
            var kategories = await _context.LookupDetails
                .Where(x => x.Kode == "BATP" && x.NilaiLookup == kodeProyek)
                .Select(x => new SelectListItem
                {
                    Value = x.Id.ToString(),
                    Text = x.DisplayLookup
                }).ToListAsync();

            return Json(kategories);
        }

        [HttpPost("AddKategoriBA")]
        public async Task<IActionResult> AddKategoriBA([FromBody] KategoriBAModel model)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            try
            {
                // Validate model
                if (string.IsNullOrWhiteSpace(model.NamaKategori))
                {
                    return Json(new { success = false, message = "Nama kategori tidak boleh kosong" });
                }


                var newKode = await GenerateNextKategoriBACode();

                var lookupDetail = new LookupDetail
                {
                    Kode = "BATP",
                    KodeLookup = newKode,
                    NilaiLookup = kodeProyek,
                    DisplayLookup = model.NamaKategori
                };

                // Save to database
                _context.LookupDetails.Add(lookupDetail);
                await _context.SaveChangesAsync();

                return Json(new
                {
                    success = true,
                    message = "Kategori berhasil ditambahkan",

                });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually("Terjadi kesalahan", HttpContext, ex);
                return Json(new { success = false, message = ex.Message });
            }
        }

        public class KategoriBAModel
        {
            public string NamaKategori { get; set; }
        }


        [HttpDelete("DeleteRABBA/{id}")]
        public async Task<IActionResult> DeleteBA(Guid id)
        {
            try
            {
                // Use Select to explicitly handle NULL values
                var RABBA = await _context.TrRAB_BAHdrs
                    .Where(x => x.Id == id)
                    .Select(x => new
                    {
                        Entity = x,
                        HasValue = x.No_BA != null && x.Nama_proyek != null // add other critical fields
                    })
                    .FirstOrDefaultAsync();

                if (RABBA == null || !RABBA.HasValue)
                {
                    return NotFound(new { message = "Data tidak ditemukan atau data tidak valid." });
                }

                RABBA.Entity.IsActive = false;
                _context.Update(RABBA.Entity);
                await _context.SaveChangesAsync();

                return Ok(new { message = "Data berhasil di delete." });
            }
            catch (Exception ex)
            {
                await _errorHandler.LogErrorManually($"Terjadi kesalahan saat menghapus BA dengan ID {id}", HttpContext, ex);
                return StatusCode(500, new { success = false, message = "Terjadi kesalahan internal saat memproses permintaan." });
            }
        }
        #endregion

        #region Detail Berita Acara

        [HttpGet("AddDetailRABBA/{id}")]
        public async Task<IActionResult> AddDataBA(Guid id)
        {
            var viewmodel = new BAViewModel
            {
                RABHDR = await _context.TrRAB_BAHdrs
                    .Include(x => x.Rab)
                    .Include(x => x.Proyek)
                    .Include(x => x.KeteranganBA)
                    .Where(x => x.Id == id)
                    .FirstOrDefaultAsync(),

                RABBA = await _context.TrRAB_BADtls
                    .Include(t => t.UraianMaterial)
                    .Where(t => t.IdBA == id)
                    .Select(t => new RABBADetailViewModel
                    {
                        Id = t.Id,
                        Volume = t.Volume,
                        Satuan = t.Satuan,
                        Harga_Satuan = t.Harga_Satuan,
                        Harga_Satuan_baru = t.Harga_Satuan_baru,
                        Untuk_Pekerjaan = t.Untuk_Pekerjaan,
                        NamaMaterial = t.UraianMaterial.NamaBarang,
                        Gambar_Satu = t.Gambar_Satu,
                        Gambar_Dua = t.Gambar_Dua
                    })
                    .ToListAsync()
            };

            return View(viewmodel);
        }

        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            var result = await _context.MSInfrastrukturs
      .Where(mi => _context.RabDetails
          .Where(t => t.Rabhdrid == id && t.Uraian_material != null && t.Jenis == "PO" )
          .Select(t => t.Uraian_material.Value)
          .Distinct()
          .Contains(mi.Id))
      .Select(mi => new
      {
          Id = mi.Id,
          kode = mi.KodeBarang,
          kodeCoa = mi.KodeCoa,
          NamaBarang = mi.NamaBarang,
          kuantitas = _context.RabDetails
              .Where(t => t.Rabhdrid == id && t.Uraian_material == mi.Id)
              .Sum(t => (decimal?)t.Volume) ?? 0,
          groupDisplay = _context.LookupDetails
              .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR")
              .Select(l => l.DisplayLookup)
              .FirstOrDefault(),
          TipeDisplay = _context.LookupDetails
              .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI")
              .Select(l => l.DisplayLookup)
              .FirstOrDefault(),
          merkDisplay = _context.LookupDetails
              .Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR")
              .Select(l => l.DisplayLookup)
              .FirstOrDefault(),
          satuanDisplay = _context.LookupDetails
              .Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN")
              .Select(l => l.DisplayLookup)
              .FirstOrDefault(),
          HargaSatuan = mi.HargaSatuan,
      })
      .ToListAsync();


            return Json(new { data = result });
        }

        [HttpPost("AddDetailRABBA/{id}")]
        public async Task<IActionResult> AddDetailRABBA(Guid id, [FromForm] TrRAB_BADtl model, [FromForm] IFormFile GambarSatu, [FromForm] IFormFile GambarDua)
        {
            try
            {
                model.IdBA = id;
                model.Id = Guid.NewGuid();

                var uploadPath = Path.Combine("uploads", "rab_ba", id.ToString());
                var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

                if (GambarSatu != null)
                {
                    var uploadResult = await FileUploadHelper.UploadFileAsync(GambarSatu, webRootPath, uploadPath);
                    if (!uploadResult.Success)
                        return Json(new { success = false, message = $"Gambar 1: {uploadResult.ErrorMessage}" });
                    model.Gambar_Satu = uploadResult.FilePath;
                }

                if (GambarDua != null)
                {
                    var uploadResult = await FileUploadHelper.UploadFileAsync(GambarDua, webRootPath, uploadPath);
                    if (!uploadResult.Success)
                        return Json(new { success = false, message = $"Gambar 2: {uploadResult.ErrorMessage}" });
                    model.Gambar_Dua = uploadResult.FilePath;
                }

                _context.TrRAB_BADtls.Add(model);
                await _context.SaveChangesAsync();

                // ✅ Jika AJAX, return JSON
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = true });
                }

                // ✅ Jika bukan AJAX, redirect biasa
                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction("AddDetailRABBA", "Rancangan-Anggaran-Biaya", new { id });
            }
            catch (Exception ex)
            {
                if (Request.Headers["X-Requested-With"] == "XMLHttpRequest")
                {
                    return Json(new { success = false, message = ex.Message });
                }

                NotificationHelper.SetNotification(TempData, "error", "Error!", "Terjadi kesalahan: " + ex.Message);
                return RedirectToAction("AddDetailRABBA", "Rancangan-Anggaran-Biaya", new { id });
            }
        }


        [HttpGet("GetListRabBADetail/{id}")]
        public async Task<IActionResult> GetListRabBADetail(Guid id)
        {
            var result = await _context.TrRAB_BADtls
                .Include(t => t.UraianMaterial)
                .Where(t => t.IdBA == id)
                .Select(t => new
                {
                    t.Id,
                    t.Volume,
                    t.Satuan,
                    t.Harga_Satuan,
                    t.Harga_Satuan_baru,
                    t.Untuk_Pekerjaan,
                    NamaMaterial = t.UraianMaterial.NamaBarang,
                    t.Gambar_Satu,
                    t.Gambar_Dua
                })
                .ToListAsync();

            return Json(new { data = result });
        }

        [HttpGet("GeneratePdf/{id}")]
        public async Task<IActionResult> GeneratePdf(Guid id)
        {
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");

            // Get data from database
            var rabHeader = await _context.TrRAB_BAHdrs
                 .Include(x => x.Proyek)
                .Include(x => x.KeteranganBA)
                .Include(x => x.Rab)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (rabHeader == null)
            {
                return NotFound("Berita Acara tidak ditemukan");
            }

            var rabDetails = await _context.TrRAB_BADtls
                .Include(t => t.UraianMaterial)
                .Where(t => t.IdBA == id)
                .ToListAsync();

            // Calculate total
            var totalHargaRaw = rabDetails.Sum(x => x.Harga_Satuan_baru * x.Volume);

            var totalHargaRounded = decimal.Round(totalHargaRaw, 0, MidpointRounding.AwayFromZero);
            var dibuatOleh = (await _employeeService.GetEmployeeByCodeAsync(rabHeader.DibuatOleh))?.AccountName ?? "";
            var mengetahui = (await _employeeService.GetEmployeeByCodeAsync(rabHeader.Rab.NamaApprovalDirector))?.AccountName ?? "";
            // Map to PDF ViewModel
            var pdfModel = new BeritaAcaraPdfViewModel
            {
                NomorBA = rabHeader.No_BA,
                KategoriBA = rabHeader.KeteranganBA?.DisplayLookup,
                NamaProyek = rabHeader.Proyek.NamaProyek,
                SiteManager = rabHeader.Site_Manager,
                Logistik = rabHeader.Logistik,
                Tanggal = rabHeader.Tgl_Ditemukan ?? DateTime.Now,
                Kronologi = rabHeader.Kronologi,
                TotalHarga = totalHargaRounded,
                Terbilang = ToTerbilang(totalHargaRounded) + " rupiah",
                DibuatOleh = dibuatOleh,
                Mengetahui = rabHeader.Rab.NamaApprovalDirector,
                Materials = rabDetails.Select(x => new MaterialPdfViewModel
                {
                    NamaMaterial = x.UraianMaterial?.NamaBarang ?? "Unknown",
                    Kuantitas = x.Volume,
                    Satuan = x.Satuan,
                    HargaSatuan = Convert.ToDecimal(x.Harga_Satuan),
                    HargaAktual = Convert.ToDecimal(x.Harga_Satuan_baru),
                    Total = Convert.ToDecimal(x.Harga_Satuan_baru * x.Volume),
                    Gambar1 = Path.Combine(webRootPath, x.Gambar_Satu ?? "Image/default-image.jpg"),
                    Gambar2 = Path.Combine(webRootPath, x.Gambar_Dua ?? "Image/default-image.jpg"),
                }).ToList()
            };

            // Generate PDF
            var pdfService = new PdfGeneratorService();
            var pdfBytes = pdfService.GenerateBeritaAcaraPdf(pdfModel);

            return File(pdfBytes, "application/pdf", $"BeritaAcara_{pdfModel.NomorBA}.pdf");
        }

        private static string ToTerbilang(decimal angka)
        {
            // Jika ingin jaga-jaga, pastikan dibulatkan lagi ke 0 desimal di sini.
            // (Boleh dihapus kalau selalu dibulatkan di pemanggil)
            angka = decimal.Round(angka, 0, MidpointRounding.AwayFromZero);

            // Handle nol & negatif
            if (angka == 0) return "nol";
            bool negatif = angka < 0;
            if (negatif) angka = Math.Abs(angka);

            long n = (long)angka;

            string[] satuan = { "", "satu", "dua", "tiga", "empat", "lima", "enam", "tujuh", "delapan", "sembilan", "sepuluh", "sebelas" };

            string Spell(long x)
            {
                if (x < 12) return satuan[x];
                if (x < 20) return Spell(x - 10) + " belas";
                if (x < 100) return Spell(x / 10) + " puluh " + Spell(x % 10);
                if (x < 200) return "seratus " + Spell(x - 100);
                if (x < 1000) return Spell(x / 100) + " ratus " + Spell(x % 100);
                if (x < 2000) return "seribu " + Spell(x - 1000);
                if (x < 1_000_000) return Spell(x / 1000) + " ribu " + Spell(x % 1000);
                if (x < 1_000_000_000) return Spell(x / 1_000_000) + " juta " + Spell(x % 1_000_000);
                if (x < 1_000_000_000_000) return Spell(x / 1_000_000_000) + " miliar " + Spell(x % 1_000_000_000);
                if (x < 1_000_000_000_000_000) return Spell(x / 1_000_000_000_000) + " triliun " + Spell(x % 1_000_000_000_000);
                return Spell(x / 1_000_000_000_000_000) + " kuadriliun " + Spell(x % 1_000_000_000_000_000);
            }

            var teks = System.Text.RegularExpressions.Regex.Replace(Spell(n), @"\s+", " ").Trim();
            return negatif ? "minus " + teks : teks;
        }

        #endregion

        #endregion

        #region Approval RAB

        #region Approval Index
        [HttpGet("ApprovalIndex")]
        public IActionResult ApprovalList()
        {
            return View("ApprovalList");
        }

        [HttpGet("GetApprovalRabData")]
        public async Task<IActionResult> GetApprovalRAB(DateTime? startDate, DateTime? endDate, string status)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
            var hasPermission = _permissionService.HasButtonAccess("7e0aefe3-bac3-40cd-b89e-9eb0d15a6b4a");

            if (string.IsNullOrEmpty(kodeProyek))
            {
                return Unauthorized(new { message = "Silahkan Pilih Proyek Dahulu" });
            }

            // Set default date range if not provided
            startDate ??= DateTime.Now.Date.AddMonths(-1);
            endDate ??= DateTime.Now.Date.AddDays(1);
            DateTime start = startDate.Value.Date;
            DateTime end = endDate.Value.Date.AddDays(1);

            var query = _context.Rabs
                .Where(r => r.KodeProyek == kodeProyek && r.DibuatTanggal >= start && r.DibuatTanggal < end);

            if (!string.IsNullOrEmpty(status))
            {
                // kalau ada status, pakai filter status saja
                query = query.Where(r => r.Status == status);
            }
            else
            {
                // kalau tidak ada status, pakai filter berdasarkan permission
                if (hasPermission)
                {
                    // Bisa lihat RAB yang sudah approval level 1 tapi belum director
                    query = query.Where(r => r.Approval == 4 && r.ApprovalDirector == 0);
                }
                else
                {
                    // Hanya lihat RAB yang belum di-approve sama sekali
                    query = query.Where(r => r.Approval == 0);
                }
            }

            var rabs = await query.Include(r => r.TipeLookup).Include(r => r.KategoriLookup).ToListAsync();

            var rabHdrIds = rabs.Select(r => r.Id).ToList();

            var rabDetailTotals = await _context.RabDetails
                .Where(rd => rd.Status == true && rabHdrIds.Contains(rd.Rabhdrid))
                .GroupBy(rd => rd.Rabhdrid)
                .Select(g => new
                {
                    RabHdrId = g.Key,
                    TotalBiayaActual = g.Sum(x => x.Volume * x.Harga_Satuan_Actual)
                })
                .ToDictionaryAsync(x => x.RabHdrId, x => x.TotalBiayaActual);

            // Dana Terpakai per RAB (dari BOPDtl untuk BOPHdr berstatus VERIF)
            var danaTerpakaiDict = await (from bop in _context.BOPHdrs
                                          join bopDtl in _context.BOPDtls on bop.Id equals bopDtl.BOPId
                                          where bop.RABId.HasValue
                                                && rabHdrIds.Contains(bop.RABId.Value)
                                                && bop.Status == "VERIF"
                                          group bopDtl by bop.RABId.Value into g
                                          select new
                                          {
                                              RabId = g.Key,
                                              TotalDanaTerpakai = g.Sum(x => (decimal)(x.Total ?? 0m))
                                          })
                                          .ToDictionaryAsync(x => x.RabId, x => x.TotalDanaTerpakai);

            // Mapping final
            var data = rabs.Select(rab =>
            {
                var totalActual = rabDetailTotals.GetValueOrDefault(rab.Id, 0m);
                var danaTerpakai = danaTerpakaiDict.GetValueOrDefault(rab.Id, 0m);

                return new
                {
                    rab.Id,
                    rab.NoRAB,
                    rab.Tahap,
                    rab.TipeUnit,
                    rab.Total_Unit,
                    Status = rab.Status,
                    Tipe = rab.TipeLookup?.DisplayLookup ?? "",
                    Kategori = rab.KategoriLookup?.DisplayLookup ?? "",
                    TotalBiayaActual = totalActual,
                    HargaTerpakai = danaTerpakai,
                    HargaSelisih = totalActual - danaTerpakai,
                    CanView = true
                };
            }).ToList();
            return Json(new { data });
        }


        [HttpGet("DetailApproalRAB/{id}")]
        public async Task<IActionResult> DetailApprovalRAB(Guid id)
        {
            var namaproyek = User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;

            // Data dummy untuk Site Manager
            var siteManagers = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Guntoro", Jabatan = "Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Budi Santoso", Jabatan = "Senior Site Manager" },
        new { Id = Guid.NewGuid(), Nama = "Agus Wijaya", Jabatan = "Project Manager" },
        new { Id = Guid.NewGuid(), Nama = "Dewi Lestari", Jabatan = "Assistant Site Manager" }
    };

            // Data dummy untuk Logistik
            var logistiks = new List<dynamic>
    {
        new { Id = Guid.NewGuid(), Nama = "Solihin", Jabatan = "Koordinator Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Rudi Hartono", Jabatan = "Staff Logistik" },
        new { Id = Guid.NewGuid(), Nama = "Siti Rahayu", Jabatan = "Admin Gudang" },
        new { Id = Guid.NewGuid(), Nama = "Ahmad Fauzi", Jabatan = "Supervisor Logistik" }
    };

            var detail = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.NoRAB,
                    r.TipeUnit,
                    r.Tahap,
                    r.Total_Unit,
                    Status = r.Status == "NEW" ? "New" :
                             r.Status == "SMBT" ? "Submitted" :
                             r.Status == "DRFT" ? "Draft" :
                             r.Status == "RVSD" ? "Revised" :
                             r.Status == "APPR" ? "Approved" :
                             r.Status == "REJT" ? "Rejected" :
 r.Status == "NAPD" ? "Nedd Approval Director" :

                             "Unknown",
                    Tipe = r.TipeLookup.DisplayLookup,
                    Kategori = r.KategoriLookup.DisplayLookup,
                    // Data untuk dropdown kategori BA

                })
                .FirstOrDefaultAsync();

            // Simpan data dummy di ViewBag untuk diakses di view
            ViewBag.PersonList = siteManagers;
            ViewBag.Logistiks = logistiks;
            ViewBag.NamaProyek = namaproyek;
            ViewBag.KategoriBAList = _context.LookupDetails
                .Where(x => x.Kode == "BATP") // Asumsi kode untuk kategori BA
                .Select(x => new { x.KodeLookup, x.DisplayLookup })
                .ToList();

            return View(detail);
        }

        [HttpGet("GetApprovalRabDetailData/{rabhdrid}")]
        public async Task<IActionResult> GetApprovalRABDetail(Guid rabhdrid)
        {
            var data = await GetRABDetailDataAsync(rabhdrid);
            return Json(new { data });
        }

        [HttpGet("ApprovalDetailRAB/{id}")]
        public async Task<IActionResult> ApprovalDetail(Guid id)
        {
            var culture = CultureInfo.GetCultureInfo("id-ID");

            var rabdtl = await _context.RabDetails
                .Include(r => r.UraianPekerjaan)
                .Where(r => r.Id == id)
                .Select(r => new
                {
                    r.Id,
                    r.Rabhdrid,
                    r.Jenis,
                    r.Catatan,
                    r.tipe_material,
                    UraianPekerjaan = r.UraianPekerjaan.NamaPekerjaan,
                    r.Uraian_material, // Ini adalah ID (Guid), bukan nama
                    r.Volume,
                    r.Satuan,
                    r.Harga_Satuan,
                    r.Total_Biaya,
                    r.Status
                })
                .FirstOrDefaultAsync();

            if (rabdtl == null)
                return NotFound();

            var rabData = await _context.Rabs
                .Include(r => r.TipeLookup)
                .Include(r => r.KategoriLookup)
                .Where(x => x.Id == rabdtl.Rabhdrid)
                .Select(r => new
                {
                    IdRAB = r.Id,
                    Tahap = r.Tahap,
                    TipeUnit = r.TipeUnit,
                    Tipe = r.TipeLookup.DisplayLookup,
                    Kategori = r.KategoriLookup.DisplayLookup
                })
                .FirstOrDefaultAsync();

            // Ambil nama UraianMaterial berdasarkan tipe_material
            string uraianMaterialNama = null;

            if (rabdtl.tipe_material?.ToLower() == "ops")
            {
                var sewa = await _context.MsSewas
                    .Where(s => s.Id == rabdtl.Uraian_material && s.IsActive == true)
                    .Select(s => s.namaItem)
                    .FirstOrDefaultAsync();

                uraianMaterialNama = sewa;
            }
            else if (rabdtl.tipe_material?.ToLower() == "bahan")
            {
                var infra = await _context.MSInfrastrukturs
                    .Where(m => m.Id == rabdtl.Uraian_material && m.IsActive == true)
                    .Select(m => m.NamaBarang)
                    .FirstOrDefaultAsync();

                uraianMaterialNama = infra;
            }
            else
            {
                uraianMaterialNama = rabdtl.Uraian_material.ToString(); // fallback
            }

            // Set ViewBag
            ViewBag.Jenis = rabdtl.Jenis;
            ViewBag.Catatan = rabdtl.Catatan;
            ViewBag.TipeMaterial = rabdtl.tipe_material;
            ViewBag.UraianPekerjaan = rabdtl.UraianPekerjaan;
            ViewBag.UraianMaterial = uraianMaterialNama; // 👈 sudah di-resolve namanya
            ViewBag.Volume = rabdtl.Volume;
            ViewBag.Satuan = rabdtl.Satuan;
            ViewBag.Harga_Satuan = rabdtl.Harga_Satuan.ToString("N0", culture);
            ViewBag.Total_Biaya = rabdtl.Total_Biaya.ToString("N0", culture);
            ViewBag.Status = rabdtl.Status;

            ViewBag.PekerjaanId = rabdtl.UraianPekerjaan;
            ViewBag.MaterialId = rabdtl.Uraian_material; // tetap simpan ID untuk referensi

            // Data list untuk modal
            ViewBag.pekerjaanList = await _context.MsUpahs
                .Where(x => x.IsActive == true)
                .Select(p => new {
                    Id = p.Id,
                    KodePekerjaan = p.KodePekerjaan,
                    NamaPekerjaan = p.NamaPekerjaan,
                    GroupId = p.GroupId,
                    SatuanId = p.SatuanId
                })
                .ToListAsync();

            ViewBag.materialList = await _context.MSInfrastrukturs
                .Where(x => x.IsActive == true)
                .Select(m => new {
                    Id = m.Id,
                    KodeBarang = m.KodeBarang,
                    NamaBarang = m.NamaBarang,
                    GroupId = m.GroupId,
                    SatuanId = m.SatuanId,
                    TipeId = m.TipeId,
                    MerkId = m.MerkId
                })
                .ToListAsync();

            ViewBag.sewalist = await _context.MsSewas
                .Where(x => x.IsActive == true)
                .Select(m => new {
                    Id = m.Id,
                    KodeItem = m.kodeItem,
                    namaItem = m.namaItem,
                    GroupId = m.GroupId,
                    SatuanId = m.SatuanId
                })
                .ToListAsync();

            ViewBag.Tipe = rabData?.Tipe;
            ViewBag.Kategori = rabData?.Kategori;
            ViewBag.Tahap = rabData?.Tahap;
            ViewBag.TipeUnit = rabData?.TipeUnit;
            ViewBag.IdRAB = rabData?.IdRAB;

            return View();
        }


        [HttpGet("GetPinModal")]
        public IActionResult GetPinModal(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action("ValidatePinRAB"),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePinRAB")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePinRAB([FromForm] PinModalViewModel model)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);
            var hasPermission = _permissionService.HasButtonAccess("f8b317e2-de16-49e7-95cc-f9524d60b4a8");

            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            bool isValidPin = await _employeeService.ValidatePinAsync(userId, model.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            if (!Guid.TryParse(model.ItemId, out var rabId))
                return Json(new { success = false, message = "ID tidak valid." });

            var rab = await _context.Rabs.FirstOrDefaultAsync(r => r.Id == rabId);
            if (rab == null)
                return Json(new { success = false, message = "Data tidak ditemukan." });

            var rabbaExists = await _context.TrRAB_BAHdrs
                .AsNoTracking()
                .AnyAsync(r => r.No_RAB == rab.Id);


            var updatedDetailExists = await _context.RabDetails
       .AsNoTracking()
       .AnyAsync(d => d.Rabhdrid == rab.Id && d.UpdateDetail == true);

            bool rabReadyForNextPhase = rabbaExists || updatedDetailExists;

      
            bool allowed =
                (rab.Status == "SMBT") ||
                (rab.Status == "NAPD" && model.NewStatus == "APPR" && hasPermission);

            if (!allowed)
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            // Jika NEW/DECL wajib isi keterangan
            if ((model.NewStatus == "NEW" || model.NewStatus == "DECL") && string.IsNullOrEmpty(model.Keterangan))
                return PartialView("_ApprovalReasonModal", model);

            bool notifApprTahapAwal = false;   // !rabbaExists -> ke dibuatoleh
            bool notifNaikNapd = false;        // rab.Approval=4; Status=NAPD -> ke dibuatoleh + PRPO_PM
            bool notifApproveDirector = false; // ApprovalDirector=1 -> hanya ke dibuatoleh

            // ----------------- UPDATE STATUS -----------------
            switch (model.NewStatus)
            {
                case "APPR":
                    if (!rabReadyForNextPhase)
                    {
                        // Approve tahap awal
                        rab.Approval = 1;
                        rab.NamaApproval = username;
                        rab.WaktuApproval = DateTime.Now;
                        rab.Status = "APPR";
                        notifApprTahapAwal = true;

                        await _context.SaveChangesAsync();
                    }
                    else
                    {
                        if (rab.Approval == 4)
                        {
                            var strategy = _context.Database.CreateExecutionStrategy();
                            await strategy.ExecuteAsync(async () =>
                            {
                                await using var tx = await _context.Database.BeginTransactionAsync();

                                rab.ApprovalDirector = 1;
                                rab.NamaApprovalDirector = username;
                                rab.WaktuApprovalDirector = DateTime.Now;
                                rab.Status = "APPR";
                                await _context.SaveChangesAsync();

                                await _context.RabDetails
    .Where(d => d.Rabhdrid == rab.Id && d.UpdateDetail == true)
    .ExecuteUpdateAsync(setters => setters
        .SetProperty(d => d.UpdateDetail, d => false) // atau 0 jika tipe BIT -> bool false juga oke
    );

                                var conn = (SqlConnection)_context.Database.GetDbConnection();
                                if (conn.State != ConnectionState.Open)
                                    await conn.OpenAsync();

                                await using (var cmd = new SqlCommand("dbo.usp_RAB_CopyBAItemsToRABDtl", conn))
                                {
                                    cmd.Transaction = (SqlTransaction)_context.Database.CurrentTransaction!.GetDbTransaction();
                                    cmd.CommandType = CommandType.StoredProcedure;

                                    cmd.Parameters.Add(new SqlParameter("@RabId", SqlDbType.UniqueIdentifier) { Value = rab.Id });

                                    var pOut = new SqlParameter("@AffectedRows", SqlDbType.Int)
                                    {
                                        Direction = ParameterDirection.Output
                                    };
                                    cmd.Parameters.Add(pOut);

                                    await cmd.ExecuteNonQueryAsync();
                                  
                                }

                                await tx.CommitAsync();
                            });

                            notifApproveDirector = true;
                        }
                        else
                        {
                            rab.Approval = 4;
                            rab.ApprovalDirector = 0;
                            rab.NamaApproval = username;
                            rab.WaktuApproval = DateTime.Now;
                            rab.Status = "NAPD";
                            notifNaikNapd = true;

                            await _context.SaveChangesAsync();
                        }
                    }
                    break;

                case "NEW":
                    rab.Approval = 2;
                    rab.WaktuRevision = DateTime.Now;
                    rab.NamaRevision = username;
                    rab.KeteranganRevision = model.Keterangan;
                    rab.Status = "NEW";
                    if (hasPermission)
                    {
                        rab.ApprovalDirector = 2;
                        rab.NamaApprovalDirector = username;
                        rab.WaktuApprovalDirector = DateTime.Now;
                    }
                    await _context.SaveChangesAsync();
                    break;

                case "DECL":
                    rab.Approval = 3;
                    rab.WaktuReject = DateTime.Now;
                    rab.NamaReject = username;
                    rab.KeteranganReject = model.Keterangan;
                    rab.Status = "DECL";
                    if (hasPermission)
                    {
                        rab.ApprovalDirector = 3;
                        rab.NamaApprovalDirector = username;
                        rab.WaktuApprovalDirector = DateTime.Now;
                    }
                    await _context.SaveChangesAsync();
                    break;

                default:
                    return Json(new { success = false, message = "Status aksi tidak dikenal." });
            }

            // ----------------- NOTIFIKASI (NON-BLOK) -----------------
            try
            {
                string noRab =
                    (rab.GetType().GetProperty("NoRAB")?.GetValue(rab) as string) ??
                    (rab.GetType().GetProperty("NomorRAB")?.GetValue(rab) as string) ??
                    (rab.GetType().GetProperty("Nomor")?.GetValue(rab) as string) ??
                    rab.Id.ToString();

                string? dibuatOleh =
                    (rab.GetType().GetProperty("DibuatOleh")?.GetValue(rab) as string) ??
                    (rab.GetType().GetProperty("CreatedByUserId")?.GetValue(rab) as string) ??
                    (rab.GetType().GetProperty("CreatedBy")?.GetValue(rab) as string);

                var detailUrl = Url.Action("Detail", "RAB", new { id = rab.Id })
                                ?? Url.Action("ApprovalList", "RAB");

                void EnqueueToUser(string targetUserId, string title, string message, byte severity, string type = "RAB.StatusChanged")
                {
                    var payload = new NotificationPayload(
                        UserId: targetUserId,
                        Title: title,
                        Message: message,
                        Url: null,
                        Severity: severity
                    );

                    _context.NotificationOutboxes.Add(new NotificationOutbox
                    {
                        Type = type,
                        Payload = System.Text.Json.JsonSerializer.Serialize(payload),
                        Status = 0
                    });
                }

                async Task EnqueueToRoleAsync(string roleId, string title, string message, byte severity)
                {
                    const string sql = @"
SELECT e.NIK
FROM UM_DB.dbo.UM_Employee e
JOIN UM_DB.dbo.UM_User u ON e.NIK = u.UserID
WHERE u.RoleID = @roleId";

                    using var conn = new SqlConnection(_configuration.GetConnectionString("DefaultConnection"));
                    using var cmd = new SqlCommand(sql, conn);
                    cmd.Parameters.AddWithValue("@roleId", roleId);
                    await conn.OpenAsync();
                    using var rd = await cmd.ExecuteReaderAsync();
                    while (await rd.ReadAsync())
                    {
                        var nik = rd.GetString(0);

                        var payload = new NotificationPayload(
                            UserId: nik,
                            Title: title,
                            Message: message,
                            Url: null,
                            Severity: severity
                        );

                        _context.NotificationOutboxes.Add(new NotificationOutbox
                        {
                            Type = $"RAB.StatusChanged.{roleId}",
                            Payload = System.Text.Json.JsonSerializer.Serialize(payload),
                            Status = 0
                        });
                    }
                }

                // a) APPR tahap awal (!rabbaExists) → ke dibuatoleh
                if (notifApprTahapAwal && !string.IsNullOrWhiteSpace(dibuatOleh))
                {
                    EnqueueToUser(dibuatOleh, "RAB Disetujui", $"RAB dengan Nomor {noRab} telah di Approve.", 1);
                }

                // b) NAPD → ke dibuatoleh + PRPO_PM
                if (notifNaikNapd)
                {
                    if (!string.IsNullOrWhiteSpace(dibuatOleh))
                        EnqueueToUser(dibuatOleh, "RAB Meminta Persetujuan", $"RAB dengan Nomor {noRab} membutuhkan persetujuan (NAPD).", 2);

                    await EnqueueToRoleAsync("PRPO_PM", "Permintaan Persetujuan RAB", $"RAB dengan Nomor {noRab} membutuhkan persetujuan (NAPD).", 2);
                }

                // c) Approve Director → hanya ke dibuatoleh
                if (notifApproveDirector && !string.IsNullOrWhiteSpace(dibuatOleh))
                {
                    EnqueueToUser(dibuatOleh, "RAB Disetujui (Direktur)", $"RAB dengan Nomor {noRab} telah di Approve oleh Direktur.", 1);
                }

                // d) NEW (revisi) → ke dibuatoleh
                if (model.NewStatus == "NEW" && !string.IsNullOrWhiteSpace(dibuatOleh))
                {
                    EnqueueToUser(dibuatOleh, "RAB Direvisi", $"RAB dengan Nomor {noRab} telah di Revisi.", 2);
                }

                // e) DECL (tolak) → ke dibuatoleh
                if (model.NewStatus == "DECL" && !string.IsNullOrWhiteSpace(dibuatOleh))
                {
                    EnqueueToUser(dibuatOleh, "RAB Ditolak", $"RAB dengan Nomor {noRab} telah di Decline.", 3);
                }

                await _context.SaveChangesAsync();
            }
            catch
            {
                // Jangan blokir alur utama kalau enqueue notif gagal (opsional: log)
            }
            // ----------------- /NOTIFIKASI -----------------

            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return Json(new { success = true, redirectUrl = Url.Action("ApprovalList") });
        }

        [HttpGet("DetailRABBA/{id}")]
        public async Task<IActionResult> PreviewDataBA(Guid id)
        {
            var viewmodel = new BAViewModel
            {
                RABHDR = await _context.TrRAB_BAHdrs
                    .Include(x => x.Rab)
                    .Include(x => x.Proyek)
                    .Include(x => x.KeteranganBA)
                    .Where(x => x.Id == id)
                    .FirstOrDefaultAsync(),

                RABBA = await _context.TrRAB_BADtls
                    .Include(t => t.UraianMaterial)
                    .Where(t => t.IdBA == id)
                    .Select(t => new RABBADetailViewModel
                    {
                        Id = t.Id,
                        Volume = t.Volume,
                        Satuan = t.Satuan,
                        Harga_Satuan = t.Harga_Satuan,
                        Harga_Satuan_baru = t.Harga_Satuan_baru,
                        Untuk_Pekerjaan = t.Untuk_Pekerjaan,
                        NamaMaterial = t.UraianMaterial.NamaBarang,
                        Gambar_Satu = t.Gambar_Satu,
                        Gambar_Dua = t.Gambar_Dua
                    })
                    .ToListAsync()
            };

            return View(viewmodel);
        }


        [HttpGet("PreviewDetailRAB/{id}")]
        public async Task<IActionResult> PreviewDataRAB(Guid id)
        {
            var detail = await _context.RabDetails
                .Include(x => x.Rab)
                .Include(x => x.UraianPekerjaan)
                .Where(x => x.Id == id)
                .FirstOrDefaultAsync();

            if (detail == null)
            {
                return NotFound();
            }

            // Ambil lookup Kategori dan TipeUnit (di luar expression tree)
            var kategori = await _context.LookupDetails
                .Where(y => y.Id == detail.Rab.Kategori)
                .Select(y => y.DisplayLookup)
                .FirstOrDefaultAsync() ?? "-";

            var tipeUnit = await _context.LookupDetails
                .Where(y => y.Id == detail.Rab.Tipe)
                .Select(y => y.DisplayLookup)
                .FirstOrDefaultAsync() ?? "-";

            var viewModel = new RABDetailViewModel
            {
                Tipe = detail.Rab.TipeUnit ?? "-",
                Tahap = detail.Rab.Tahap.ToString(),
                Kategori = kategori,
                TipeUnit = tipeUnit,
                Jenis = detail.Jenis,
                Catatan = detail.Catatan,
                TipeMaterial = detail.tipe_material,
                UraianPekerjaan = detail.UraianPekerjaan.NamaPekerjaan,
                Volume = detail.Volume,
                Satuan = detail.Satuan,
                HargaSatuan = detail.Harga_Satuan,
                Total = detail.Volume * detail.Harga_Satuan,
                Status = detail.Status
            };

            return View(viewModel);
        }

        #endregion

        #endregion

        #region Anggaran
        [HttpGet("Anggaran")]
        public IActionResult AnggaranIndex()
        {
            return View();
        }


        [HttpGet("GetAnggaranContent")]
        public async Task<IActionResult> GetAnggaranContent(DateTime? startDate, DateTime? endDate)
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            // Set default date range if not provided
            startDate ??= DateTime.Now.Date.AddMonths(-1);
            endDate ??= DateTime.Now.Date.AddDays(1);
            DateTime start = startDate.Value.Date;
            DateTime end = endDate.Value.Date.AddDays(1);

            var raw = await _context.Rabs
                .Include(rab => rab.TipeLookup)
                .Include(rab => rab.KategoriLookup)
                .Where(rab => rab.KodeProyek == kodeProyek && rab.DibuatTanggal >= start && rab.DibuatTanggal < end)
                .Select(rab => new
                {
                    rab.Id,
                    Tipe = rab.TipeLookup.DisplayLookup ?? "-",
                    Kategori = rab.KategoriLookup.DisplayLookup ?? "-",
                    Tahap = rab.Tahap,
                    TotalUnit = rab.Total_Unit,

                    // Ambil Total Biaya Upah dari RabDetail dengan Tipe_Material = "Upah"
                    TotalBiayaUpah = _context.RabDetails
                        .Where(d => d.Rabhdrid == rab.Id && d.tipe_material == "Upah")
                        .Sum(d => d.Total_Biaya),

                    // Ambil Total Biaya Material dari RabDetail dengan Tipe_Material = "Bahan" atau "Ops"
                    TotalBiayaMaterial = _context.RabDetails
                        .Where(d => d.Rabhdrid == rab.Id && (d.tipe_material == "Bahan"))
                        .Sum(d => d.Total_Biaya)
                })
                .Select(rab => new
                {
                    rab.Id,
                    rab.Tipe,
                    rab.Kategori,
                    rab.Tahap,
                    rab.TotalUnit,
                    rab.TotalBiayaUpah,
                    rab.TotalBiayaMaterial,
                    TotalBiayaKeseluruhan = rab.TotalBiayaUpah + rab.TotalBiayaMaterial,
                    BiayaPerUnit = rab.TotalUnit != 0
                        ? (rab.TotalBiayaUpah + rab.TotalBiayaMaterial) / rab.TotalUnit
                        : 0
                }).ToListAsync();

            // Tentukan key grouping yang seragam
            var grouped = raw
                .GroupBy(r =>
                {
                    bool kategoriNull = string.IsNullOrEmpty(r.Kategori) || r.Kategori == "-";

                    if (kategoriNull)               // Kategori kosong
                        return (r.Tipe, r.Tahap.ToString(), "Tahap");   // Pakai string Tahap sebagai Item2

                    if (r.Tahap == 0)               // Kategori ada & Tahap = 0
                        return (r.Tipe, r.Kategori, "Kategori");        // Pakai Kategori sebagai Item2

                    // Sisanya → tidak digrouping, pakai Id sebagai Item3
                    return (r.Id.ToString(), "", "Id");
                })
                .Select(g =>
                {
                    var sample = g.First();
                    return new
                    {
                        sample.Id,
                        sample.Tipe,
                        sample.Kategori,
                        sample.Tahap,

                        TotalUnit = g.Sum(x => x.TotalUnit),
                        TotalBiayaUpah = g.Sum(x => x.TotalBiayaUpah),
                        TotalBiayaMaterial = g.Sum(x => x.TotalBiayaMaterial),
                        TotalBiayaKeseluruhan = g.Sum(x => x.TotalBiayaKeseluruhan),
                        BiayaPerUnit = g.Sum(x => x.TotalUnit) != 0
                            ? g.Sum(x => x.TotalBiayaKeseluruhan) / g.Sum(x => x.TotalUnit)
                            : 0
                    };
                })
                .ToList();

            return Json(new { data = grouped });
        }


        #endregion


    }
}