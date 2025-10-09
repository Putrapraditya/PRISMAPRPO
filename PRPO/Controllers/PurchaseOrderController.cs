using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Core.Entities;
using System.Security.Claims;
using System.ComponentModel.DataAnnotations;
using PRPO.Services;
using static PRPO.Controllers.BiayaOperasionalController;
using PRPO.Core.Entities.ViewModel;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Authorization;
using System.Globalization;
using System.Data;
using PRPO.Web.Documents.PurchaseOrder;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using QRCoder;
using PRPO.Web.Documents.PurchaseOrder;
using System.Security.Cryptography;
using System.Text;
using System.Data.SqlTypes;
using System.Text.RegularExpressions;

namespace PRPO.Controllers
{
    [Authorize]
    [Route("purchaseOrder")]
    public class PurchaseOrderController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmployeeService _employeeService;
        private readonly DocumentNumberHelper _documentNumberHelper;
        private readonly IHostEnvironment _env;
        private readonly IHttpClientFactory _httpClientFactory;


        public PurchaseOrderController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper, IHostEnvironment env, IHttpClientFactory httpClientFactory)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
            _documentNumberHelper = documentNumberHelper;
            _env = env;
            _httpClientFactory = httpClientFactory;

        }

        private string GetKodeProyek() => User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
        private string GetNamaProyek() => User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;
        private string getUser() => User.FindFirstValue(ClaimTypes.NameIdentifier);

        #region Purchase Order
        public IActionResult Index() => View();

        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {
            var kodeProyek = GetKodeProyek();
            var rabQuery = from r in _context.Rabs
                           where r.Status == "APPR" && r.KodeProyek == kodeProyek
                           select new
                           {
                               r.Id,
                               r.NoRAB,
                               TipeLookup = r.TipeLookup.DisplayLookup,
                               KategoriLookup = r.KategoriLookup.DisplayLookup,
                               r.Tahap,
                               r.TipeUnit,
                               r.Total_Unit,
                               r.DibuatOleh,
                               TotalBiayaActual = (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status select rd.Volume * rd.Harga_Satuan_Actual).Sum(),
                               UraianPekerjaan = string.Join(", ", (from rd in _context.RabDetails where rd.Rabhdrid == r.Id && rd.Status && rd.UraianPekerjaan != null select rd.UraianPekerjaan.NamaPekerjaan).Distinct())
                           };
            var rabData = await rabQuery.ToListAsync();

            var employeeCodes = rabData.Select(r => r.DibuatOleh).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            var employeeData = new Dictionary<string, EmployeeViewModel>();
            if (employeeCodes.Any())
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
                foreach (var emp in employees)
                {
                    var empDetails = await _employeeService.GetEmployeeByCodeAsync(emp.Key);
                    if (empDetails != null) employeeData[emp.Key] = empDetails;
                }
            }

            var result = rabData.Select(r =>
            {
                var empInfo = employeeData.GetValueOrDefault(r.DibuatOleh);
                return new
                {
                    r.Id,
                    r.NoRAB,
                    Tipe = r.TipeLookup,
                    Kategori = r.KategoriLookup ?? "-",
                    Tahap = r.Tahap == 0 ? "-" : r.Tahap.ToString(),
                    TipeUnit = r.TipeUnit ?? "-",
                    Total_Unit = r.Total_Unit == 0 ? "-" : r.Total_Unit.ToString(),
                    r.TotalBiayaActual,
                    UraianPekerjaan = string.IsNullOrEmpty(r.UraianPekerjaan) ? "-" : r.UraianPekerjaan,
                    DibuatOleh = r.DibuatOleh ?? "-",
                    AccountNumber = empInfo?.AccountNumber ?? "-",
                    AccountName = empInfo?.AccountName ?? "-"
                };
            }).ToList();

            return Json(new { data = result });
        }

        [HttpGet("GetdataVendor")]
        public async Task<IActionResult> GetDataVendor()
        {
            var data = await _context.MSVendors.Where(x => x.IsActive).ToListAsync();
            return Json(data);
        }

        [HttpGet("GetPOList")]
        public async Task<IActionResult> GetPOList(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            // filter by proyek (jika multi-proyek)
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            var q = _context.TrPOHdrs
     .AsNoTracking()
     .Include(h => h.Rab).ThenInclude(r => r.TipeLookup)
     .Include(h => h.Rab).ThenInclude(r => r.KategoriLookup)
     .Include(h => h.Vendors)
     .Where(h =>
         (string.IsNullOrEmpty(kodeProyek) || h.KodeProyek == kodeProyek) &&
         (h.Status == null || h.Status != "DEL"));

            if (start.HasValue)
            {
                var s = start.Value.Date;
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) >= s);
            }
            if (end.HasValue)
            {
                var e = end.Value.Date; // end-exclusive
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) < e);
            }

            // Kategori (DisplayLookup dari RAB)
            if (!string.IsNullOrWhiteSpace(kategori))
            {
                q = q.Where(h => h.Rab != null && h.Rab.KategoriLookup != null
                                 && h.Rab.KategoriLookup.DisplayLookup == kategori);
            }

            // Status
            if (!string.IsNullOrWhiteSpace(status))
            {
                q = q.Where(h => (h.Status ?? "") == status);
            }

            // Project + hitung total detail (setelah diskon)
            var rows = await q.Select(h => new
            {
                id = h.Id,
                status = h.Status ?? "-",
                noPO = h.NoPO ?? "-",
                noRAB = h.Rab != null ? (h.Rab.NoRAB ?? "-") : "-",
                kategori = h.Rab != null && h.Rab.KategoriLookup != null ? (h.Rab.KategoriLookup.DisplayLookup ?? "-") : "-",
                tahap = h.Rab != null ? (h.Rab.Tahap == 0 ? "-" : h.Rab.Tahap.ToString()) : "-",
                tipe = h.Rab != null && h.Rab.TipeLookup != null ? (h.Rab.TipeLookup.DisplayLookup ?? "-") : "-",
                vendor = h.Vendors != null ? (h.Vendors.NameVendor ?? "-") : "-",

                // Σ((qty * harga) - diskon%)
                totalDetail = _context.TrPODtls
                    .Where(d => d.PODhrId == h.Id)
                    .Select(d =>
                        ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) -
                        (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) * (decimal)(d.Diskon ?? 0) / 100m)
                    )
                    .Sum(),

                ppn = h.PPN ?? 0,
                ongkir = h.Ongkir ?? 0m,

                userInput = h.DibuatOleh ?? "-",
                timeInput = h.DibuatTanggal,
                userEdit = h.DieditOleh ?? "-",
                timeEdit = h.DieditTanggal,
                timeSend = h.WaktuApproval ?? h.WaktuApproval2,
                    // --- Revisi Level 1
                userapproval = h.NamaApproval ?? "-",
                timeapproval = h.WaktuApproval,
                userRevisi1 = h.NamaRevision ?? "-",
                timeRevisi1 = h.WaktuRevision,
                alasanRevisi1 = h.KeteranganRevision ?? "-",

                // --- Revisi Level 2
                userapproval2 = h.NamaApproval2 ?? "-",
                timeapproval2 = h.WaktuApproval2,
                userRevisi2 = h.NamaRevision2 ?? "-",
                timeRevisi2 = h.WaktuRevision2,
                alasanRevisi2 = h.KeteranganRevision2 ?? "-",

                // --- Decline Level 1
                userDecline1 = h.NamaReject ?? "-",
                timeDecline1 = h.WaktuReject,
                alasanDecline1 = h.KeteranganReject ?? "-",

                // --- Decline Level 2
                userDecline2 = h.NamaReject2 ?? "-",
                timeDecline2 = h.WaktuReject2,
                alasanDecline2 = h.KeteranganReject2 ?? "-"
            })
            .ToListAsync();

            // Hitung nilai tagihan akhir: totalDetail + PPN + ongkir
            var employeeCodes = rows
     .SelectMany(x => new[]
     {
        x.userInput, x.userEdit,
        x.userapproval, x.userRevisi1, x.userapproval2, x.userRevisi2,
        x.userDecline1, x.userDecline2
     })
     .Where(c => !string.IsNullOrWhiteSpace(c) && c != "-")
     .Distinct()
     .ToList();

            // Ambil mapping kode → nama
            var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);

            // Helper format
            string fmtDate(DateTime? dt) => dt.HasValue ? dt.Value.ToString("dd-MMM-yyyy HH:mm") : "-";
            string fmtUser(string? kode) =>
                (!string.IsNullOrWhiteSpace(kode) && employees.TryGetValue(kode, out var name)) ? name : "-";

            // Hitung nilai tagihan akhir + mapping nama & tanggal
            var data = rows.Select(x =>
            {
                var ppnAmt = Math.Round(x.totalDetail * (x.ppn / 100m), MidpointRounding.AwayFromZero);
                var grand = x.totalDetail + ppnAmt + x.ongkir;

                return new
                {
                    x.id,
                    x.status,
                    x.noPO,
                    x.noRAB,
                    x.kategori,
                    x.tahap,
                    x.tipe,
                    x.vendor,
                    nilaiTagihan = grand,

                    timeSend = fmtDate(x.timeSend),

                    userInput = fmtUser(x.userInput),
                    timeInput = fmtDate(x.timeInput),
                    userEdit = fmtUser(x.userEdit),
                    timeEdit = fmtDate(x.timeEdit),

                    userapproval = fmtUser(x.userapproval),
                    timeapproval = fmtDate(x.timeapproval),
                    userRevisi1 = fmtUser(x.userRevisi1),
                    timeRevisi1 = fmtDate(x.timeRevisi1),
                    alasanRevisi1 = x.alasanRevisi1,

                    userapproval2 = fmtUser(x.userapproval2),
                    timeapproval2 = fmtDate(x.timeapproval2),
                    userRevisi2 = fmtUser(x.userRevisi2),
                    timeRevisi2 = fmtDate(x.timeRevisi2),
                    alasanRevisi2 = x.alasanRevisi2,

                    userDecline1 = fmtUser(x.userDecline1),
                    timeDecline1 = fmtDate(x.timeDecline1),
                    alasanDecline1 = x.alasanDecline1,

                    userDecline2 = fmtUser(x.userDecline2),
                    timeDecline2 = fmtDate(x.timeDecline2),
                    alasanDecline2 = x.alasanDecline2
                };
            });

            return Json(new { data });
        }

        [HttpPut("Send/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Send(Guid id)
        {
            var po = await _context.TrPOHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (po == null) return NotFound(new { ok = false, message = "PO tidak ditemukan." });

            var current = (po.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah SMBT, anggap sukses
            if (current == "SMBT")
                return Ok(new { ok = true, already = true, message = "PO sudah dikirim sebelumnya." });

            // hanya NEW yang bisa di-send
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya PO berstatus NEW yang dapat dikirim." });

            po.Status = "SMBT";
            po.Approval = 0;
            po.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            po.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();

            return Ok(new
            {
                success = true,
                message = "Status berhasil diperbarui dan data telah dikirim.",
                type = "success"
            });
        }

        [HttpPut("Delete/{id:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SoftDelete(Guid id)
        {
            var po = await _context.TrPOHdrs.FirstOrDefaultAsync(x => x.Id == id);
            if (po == null) return NotFound(new { ok = false, message = "PO tidak ditemukan." });

            var current = (po.Status ?? "").ToUpperInvariant();

            // idempoten: kalau sudah DEL, anggap sukses
            if (current == "DEL")
                return Ok(new { ok = true, already = true, message = "PO sudah dihapus (DEL) sebelumnya." });

            // hanya NEW yang bisa dihapus
            if (current != "NEW")
                return Ok(new { ok = false, message = "Hanya PO berstatus NEW yang dapat dihapus." });

            po.Status = "DEL";
            po.DieditOleh = User.FindFirstValue(ClaimTypes.NameIdentifier);
            po.DieditTanggal = DateTime.Now;
            await _context.SaveChangesAsync();
            return Ok(new
            {
                success = true,
                message = "PO berhasil dihapus.",
                type = "success"
            });
        }

        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([FromForm] POCreateVM vm)
        {
            if (!ModelState.IsValid)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Periksa kembali input Anda.");
                return RedirectToAction("Index");
            }
            if (!Guid.TryParse(vm.NoRabId, out var noRabId))
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "No RAB tidak valid.");
                return RedirectToAction("Index");
            }
            if (!Guid.TryParse(vm.VendorSelect, out var vendorId))
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Vendor tidak valid.");
                return RedirectToAction("Index");
            }

            try
            {
                var kodeDivisi = GetKodeProyek();
                var noPO = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync("PO", tanggal: DateTime.Now, kodeDivisi: kodeDivisi);

                var model = new TrPOHdr
                {
                    Id = Guid.NewGuid(),
                    KodeProyek = kodeDivisi,
                    NoPO = noPO,
                    DibuatOleh = User.FindFirstValue(ClaimTypes.NameIdentifier),
                    NoRab = noRabId,
                    Vendor = vendorId,
                    PPN = vm.PPN,
                    Ongkir = vm.Ongkir,
                    Status = "NEW",
                    Sendcount = 0,
                    DibuatTanggal = DateTime.Now
                };

                _context.TrPOHdrs.Add(model);
                await _context.SaveChangesAsync();

                NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Data berhasil disimpan.");
                return RedirectToAction(nameof(AddDetail), new { id = model.Id });
            }
            catch
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Terjadi kesalahan saat menyimpan data.");
                return RedirectToAction("Index");
            }
        }

        public class POCreateVM
        {
            [Required(ErrorMessage = "No RAB wajib dipilih.")]
            public string NoRabId { get; set; } = default!;
            [Required(ErrorMessage = "Vendor wajib dipilih.")]
            public string VendorSelect { get; set; } = default!;
            [Range(0, 100, ErrorMessage = "PPN tidak valid.")]
            public int? PPN { get; set; }
            [Range(0, double.MaxValue, ErrorMessage = "Ongkos kirim tidak valid.")]
            public decimal? Ongkir { get; set; }
        }

        // Render halaman AddDetail
        [HttpGet("AddDetail/{id}")]
        public async Task<IActionResult> AddDetail(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            // Cek status: hanya boleh akses jika status == "NEW"
            if (!string.Equals(dto.status, "NEW", StringComparison.OrdinalIgnoreCase))
            {
                NotificationHelper.SetNotification(
                    TempData,
                    "error",
                    "Tidak Bisa Dibuka",
                    "PO hanya dapat diedit ketika status masih NEW."
                );
                return RedirectToAction("Index");
            }

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;                  // POHdr Id (dipakai asp-route-d)
            ViewBag.Rabid = dto.Rabhdrid;         // RAB Id (untuk modal material)
            ViewBag.ppn = dto.ppn;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.ongkir = dto.ongkir.HasValue
                ? dto.ongkir.Value.ToString("N0", CultureInfo.GetCultureInfo("id-ID")) // -> "62.000"
                : "0"; ViewBag.NowaVendor = dto.NowaVendor;
            ViewBag.NoPO = dto.NoPO;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            return View(); // => AddDetail.cshtml
        }

        private async Task<PRDetailDto?> GetPRDetailAsync(Guid id)
        {
            var raw = await _context.TrPOHdrs
                .Include(x => x.Rab)
                .Include(x => x.Vendors)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (raw == null) return null;

            var uraian = string.Join(", ",
                _context.RabDetails
                    .Where(rd => rd.Rabhdrid == raw.Rab.Id && rd.Status && rd.UraianPekerjaan != null)
                    .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                    .Distinct());

            return new PRDetailDto
            {
                Id = raw.Id,
                Rabhdrid = raw.Rab.Id,
                ppn = (raw.PPN ?? 0) + "%",
                ongkir = raw.Ongkir,
                dibuatOleh = raw.DibuatOleh,
                Vendor = raw.Vendors?.NameVendor ?? "-",
                NoPO = raw.NoPO,
                status = raw.Status,
                NowaVendor = raw.Vendors?.NoTelp ?? "-",
                NoRAB = raw.Rab.NoRAB,
                Tahap = raw.Rab?.Tahap == 0 ? "-" : raw.Rab?.Tahap.ToString() ?? "-",
                TipeUnit = raw.Rab?.TipeUnit ?? "-",
                TipeLookup = raw.Rab?.TipeLookup?.DisplayLookup ?? "-",
                KategoriLookup = raw.Rab?.KategoriLookup?.DisplayLookup ?? "-",
                UraianPekerjaan = uraian
            };
        }

        public class PRDetailDto
        {
            public Guid Id { get; init; }
            public Guid Rabhdrid { get; init; }
            public string Vendor { get; init; } = string.Empty;
            public string NoPO { get; init; } = string.Empty;
            public string NoRAB { get; init; } = string.Empty;
            public string Tahap { get; init; } = "-";
            public string ppn { get; init; } = "0";
            public decimal? ongkir { get; init; } = 0;
            public string TipeUnit { get; init; } = "-";
            public string NowaVendor { get; init; } = "-";
            public string TipeLookup { get; init; } = "-";
            public string KategoriLookup { get; init; } = "-";
            public string UraianPekerjaan { get; init; } = string.Empty;
            public string? dibuatOleh { get; init; } 

            public string? status { get; init; }
        }

        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            var rows = await (
                from rd in _context.RabDetails
                where rd.Rabhdrid == id
                      && rd.Uraian_material != null
                      && rd.Jenis == "PO"
                      && rd.Status == true

                // ⬇️ totalPO hanya dihitung kalau status APPR/CMPL dan NoRAB sama
                let totalPO = _context.TrPODtls
                    .Where(po =>
                        po.Uraian_Material == rd.Id &&
                        (po.POHdr.Status == "APPR" || po.POHdr.Status == "CMPL") &&
                        po.POHdr.NoRab == id
                    )
                    .Sum(po => (decimal?)po.Kuantitas) ?? 0m

                where totalPO < ((decimal?)rd.Volume ?? 0m)
                select new
                {
                    RabDetailId = rd.Id,
                    UraianMaterialId = rd.Uraian_material!.Value,
                    JenisMaterial = rd.tipe_material,
                    HargaSatuan = rd.Harga_Satuan,
                    Kuantitas = ((decimal?)rd.Volume ?? 0m) - totalPO
                }
            ).ToListAsync();

            var result = rows.SelectMany(x => x.JenisMaterial switch
            {
                "Ops" => _context.MsSewas.Where(ms => ms.Id == x.UraianMaterialId).Select(ms => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = ms.kodeItem,
                    NamaBarang = ms.namaItem,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == ms.GroupId && l.Kode == "SPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == ms.SatuanId && l.Kode == "SSTUAN").Select(l => l.DisplayLookup).FirstOrDefault(),
                    TipeDisplay = "-",
                    MerkDisplay = "-",
                    Kuantitas = x.Kuantitas,
                    HargaSatuan = ms.HargaSatuan
                }),
                "Bahan" => _context.MSInfrastrukturs.Where(mi => mi.Id == x.UraianMaterialId).Select(mi => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = mi.KodeBarang,
                    NamaBarang = mi.NamaBarang,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.SatuanId && l.Kode == "ISTUAN").Select(l => l.DisplayLookup).FirstOrDefault(),
                    TipeDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "TPRDTI").Select(l => l.DisplayLookup).FirstOrDefault(),
                    MerkDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mi.GroupId && l.Kode == "IPRDMR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    Kuantitas = x.Kuantitas,
                    HargaSatuan = mi.HargaSatuan
                }),
                "Upah" => _context.MsUpahs.Where(mu => mu.Id == x.UraianMaterialId).Select(mu => new
                {
                    rabDetailId = x.RabDetailId,
                    Kode = mu.KodePekerjaan,
                    NamaBarang = mu.NamaPekerjaan,
                    GroupDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mu.GroupId && l.Kode == "UPRDGR").Select(l => l.DisplayLookup).FirstOrDefault(),
                    SatuanDisplay = _context.LookupDetails.Where(l => l.KodeLookup == mu.SatuanId && l.Kode == "USTRAN").Select(l => l.DisplayLookup).FirstOrDefault(),
                    TipeDisplay = "-",
                    MerkDisplay = "-",
                    Kuantitas = x.Kuantitas,
                    HargaSatuan = mu.HargaSatuan
                }),
                _ => Enumerable.Empty<object>().AsQueryable()
            }).ToList();

            return Json(new { data = result });
        }


        [HttpGet("GetPOSummary/{id:guid}")]
        public async Task<IActionResult> GetPOSummary(Guid id)
        {
            var hdr = await _context.TrPOHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
            if (hdr == null) return NotFound();

            var items = await _context.TrPODtls.AsNoTracking()
                .Where(x => x.PODhrId == id)
                .Select(x => new { qty = (decimal)(x.Kuantitas ?? 0), price = x.HargaSatuanActual ?? 0m, disc = (decimal)(x.Diskon ?? 0) })
                .ToListAsync();

            decimal sumDetail = 0m;
            foreach (var it in items)
            {
                var sub = it.qty * it.price;
                var discAmt = sub * (it.disc / 100m);
                sumDetail += (sub - discAmt);
            }

            var ppnPercent = (decimal)(hdr.PPN ?? 0);
            var ongkir = hdr.Ongkir ?? 0m;
            var ppnAmount = Math.Round(sumDetail * (ppnPercent / 100m), MidpointRounding.AwayFromZero);
            var grand = sumDetail + ppnAmount + ongkir;

            return Json(new { sumDetail, ppnPercent = (int)ppnPercent, ppnAmount, ongkir, grand });
        }

        [HttpPost("AddDetail/{d:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddDetail(
     Guid d,
     [Bind("PODhrId,Uraian_Material,Kuantitas,HargaSatuanActual,Diskon")] TrPODtl model)
        {
            // --- Cek header PO & status ---
            var hdr = await _context.TrPOHdrs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == d);

            if (hdr == null)
                return NotFound("PO tidak ditemukan.");

            if (!string.Equals(hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return BadRequest($"Tidak bisa menambah detail. Status saat ini '{hdr.Status ?? "-"}'.");

            // --- Validasi basic ---
            if (model.Uraian_Material == null ||
                (model.Kuantitas ?? 0) <= 0 ||
                (model.HargaSatuanActual ?? 0) <= 0)
                return BadRequest("Data tidak valid.");

            // --- Parse RabDetailId dari Uraian_Material (hidden input picker) ---
            if (!Guid.TryParse(model.Uraian_Material?.ToString(), out var rabDetailId))
                return BadRequest("Material tidak valid.");

            // --- Guard duplikasi (opsional) ---
            bool exists = await _context.TrPODtls
                .AsNoTracking()
                .AnyAsync(x => x.PODhrId == d && x.Uraian_Material == model.Uraian_Material);
            if (exists)
                return BadRequest("Material yang sama sudah ada pada PO ini.");

            // --- VALIDASI KUANTITAS vs SISA RAB (SERVER-SIDE) ---
            // Ambil kuantitas RAB detail (planned)
            var rabDtl = await _context.RabDetails
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == rabDetailId);

            if (rabDtl == null)
                return BadRequest("RAB detail tidak ditemukan untuk material yang dipilih.");

            var plannedQty = (decimal?)rabDtl.Volume ?? 0m;

            // Hitung total qty yang sudah di-PO untuk RabDetailId yang sama pada RAB yang sama (kecuali PO yang dibatalkan/dihapus).
            // Sesuaikan filter status sesuai bisnis Anda.
            var qtySudahDiPO = await (from dtl in _context.TrPODtls.AsNoTracking()
                                      join h in _context.TrPOHdrs.AsNoTracking() on dtl.PODhrId equals h.Id
                                      where dtl.Uraian_Material == model.Uraian_Material
                                         && h.NoRab == hdr.Id
                                         && h.Status != "DEL" && h.Status != "CANC"
                                      select (decimal?)(dtl.Kuantitas ?? 0))
                                     .SumAsync() ?? 0m;

            var sisa = plannedQty - qtySudahDiPO;
            var qtyBaru = (decimal)(model.Kuantitas ?? 0);

            if (sisa <= 0)
                return BadRequest("Kuantitas RAB sudah habis. Tidak bisa menambah detail.");

            if (qtyBaru > sisa)
                return BadRequest($"Kuantitas melebihi sisa RAB. Sisa: {sisa:N0}.");

            // --- Validasi diskon 0..100 (opsional tapi baik) ---
            if ((model.Diskon ?? 0) < 0 || (model.Diskon ?? 0) > 100)
                return BadRequest("Diskon harus di antara 0 sampai 100.");

            // --- Set relasi & defaults ---
            model.Id = Guid.NewGuid();
            model.PODhrId = d;
            model.Diskon ??= 0;

            _context.TrPODtls.Add(model);
            await _context.SaveChangesAsync();

            return Json(new { ok = true, id = model.Id, sisaSebelum = sisa, sisaSesudah = sisa - qtyBaru });
        }


        // DataTable detail
        [HttpGet("GetPODetails/{id:guid}")]
        public async Task<IActionResult> GetPODetails(Guid id)
        {
            var q =
                from d in _context.TrPODtls.AsNoTracking()
                where d.PODhrId == id // pastikan nama FK sesuai: d.POHdrId bila itu yang benar

                // join PO Header (untuk cek Status)
                join h in _context.TrPOHdrs.AsNoTracking() on d.PODhrId equals h.Id

                // join ke RAB detail & filter Bahan
                join rd in _context.RabDetails.AsNoTracking() on d.Uraian_Material equals rd.Id
                where rd.tipe_material == "Bahan"

                // join RAB header (NoRAB)
                join rh0 in _context.Rabs.AsNoTracking() on rd.Rabhdrid equals rh0.Id into rhj
                from rh in rhj.DefaultIfEmpty()

                    // join master material Bahan
                join mi0 in _context.MSInfrastrukturs.AsNoTracking() on rd.Uraian_material equals mi0.Id into mij
                from mi in mij.DefaultIfEmpty()

                    // join satuan (lookup kode "ISTUAN")
                join l0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.SatuanId, Kode = "ISTUAN" }
                    equals new { l0.KodeLookup, l0.Kode } into lj
                from l in lj.DefaultIfEmpty()

                    // LEFT GROUP JOIN ke TrTTBDtls untuk agregasi jumlah terima per detail PO
                join ttb0 in _context.TrTTBDtls.AsNoTracking()
                    on d.Id equals ttb0.PODtlId into ttbgrp

                select new
                {
                    id = d.Id,
                    aksi = "",
                    noRAB = rh != null ? rh.NoRAB : "",
                    uraianPekerjaan = rd.UraianPekerjaan != null ? rd.UraianPekerjaan.NamaPekerjaan : "",
                    uraianMaterial = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    kuantitas = d.Kuantitas,

                    // Jika tidak ada baris di TrTTBDtls -> 0
                    kuantitasTTB = ttbgrp.Select(x => (decimal?)x.JumlahDiterima).Sum() ?? 0m,

                    // Selisih = kuantitas - kuantitasTTB
                    selisih =
                        (((decimal?)d.Kuantitas) ?? 0m) -
                        (ttbgrp.Select(x => (decimal?)x.JumlahDiterima).Sum() ?? 0m),

                    hargaSatuan = d.HargaSatuanActual,
                    diskon = d.Diskon,
                    hargaDiskon =
                        ((d.HargaSatuanActual ?? 0m) * (((decimal?)d.Kuantitas) ?? 0m)) *
                        (decimal)(d.Diskon ?? 0) / 100m,
                    total =
                        ((d.HargaSatuanActual ?? 0m) * (((decimal?)d.Kuantitas) ?? 0m)) -
                        (
                            ((d.HargaSatuanActual ?? 0m) * (((decimal?)d.Kuantitas) ?? 0m)) *
                            (decimal)(d.Diskon ?? 0) / 100m
                        ),
                    statusHeader = h.Status,
                    canDelete = (h.Status ?? "").ToUpper() == "NEW"
                };

            var list = await q.ToListAsync();
            return Json(new { data = list });
        }


        [HttpPost("DeleteDetail/{detailId:guid}")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteDetail(Guid detailId)
        {
            // Ambil detail
            var detail = await _context.TrPODtls.FirstOrDefaultAsync(x => x.Id == detailId);
            if (detail == null) return NotFound(new { message = "Detail tidak ditemukan." });

            // Ambil header & validasi status
            var header = await _context.TrPOHdrs.AsNoTracking().FirstOrDefaultAsync(x => x.Id == detail.PODhrId);
            if (header == null) return BadRequest(new { message = "Header PO tidak ditemukan." });

            if (!string.Equals(header.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Tidak bisa menghapus: status PO bukan NEW." });

            // (opsional) Validasi lain jika ada relasi (mis. sudah ada TTB) — tambahkan di sini

            _context.TrPODtls.Remove(detail); // HARD DELETE
            await _context.SaveChangesAsync();

            return Ok(new { message = "Detail berhasil dihapus." });
        }


        [HttpGet("detail/{id:guid}")]
        public async Task<IActionResult> Detail(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid = dto.Rabhdrid;
            ViewBag.ppn = dto.ppn;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.NowaVendor = dto.NowaVendor;

            ViewBag.ongkir = dto.ongkir.HasValue
    ? dto.ongkir.Value.ToString("N0", CultureInfo.GetCultureInfo("id-ID")) // -> "62.000"
    : "0";
            ViewBag.NoPO = dto.NoPO;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            // Ambil data bank & akun dari DibuatOleh
            if (!string.IsNullOrEmpty(dto.dibuatOleh))
            {
                using var conn = new SqlConnection(_configuration.GetConnectionString("PrismaConnection"));
                {
                    await conn.OpenAsync();
                    var sql = @"
                SELECT 
                    e.BankCode,
                    b.BankName,
                    e.AccountNumber,
                    e.AccountName
                FROM DA..HRD_Employee e
                LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
                    ON e.BankCode = b.BankCode
                WHERE e.EmployeeCode = @EmployeeCode";

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = sql;
                        var param = cmd.CreateParameter();
                        param.ParameterName = "@EmployeeCode";
                        param.Value = dto.dibuatOleh; // Ambil dari field DibuatOleh
                        cmd.Parameters.Add(param);

                        using (var reader = await cmd.ExecuteReaderAsync())
                        {
                            string GetValueOrDash(object val) => val == DBNull.Value ? "-" : val?.ToString();

                            if (await reader.ReadAsync())
                            {
                                ViewBag.BankCode = GetValueOrDash(reader["BankCode"]);
                                ViewBag.BankName = GetValueOrDash(reader["BankName"]);
                                ViewBag.AccountNumber = GetValueOrDash(reader["AccountNumber"]);
                                ViewBag.AccountName = GetValueOrDash(reader["AccountName"]);
                            }
                        }
                    }
                }
            }

            return View();
        }
            #endregion

        #region Approval

            [HttpGet("approval")]
        public IActionResult Approval()
        {
            return View();
        }

        [HttpGet("GetPOListapproval")]
        public async Task<IActionResult> GetPOListApproval(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            // filter by proyek (jika multi-proyek)
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            var q = _context.TrPOHdrs
                .AsNoTracking()
                .Include(h => h.Rab).ThenInclude(r => r.TipeLookup)
                .Include(h => h.Rab).ThenInclude(r => r.KategoriLookup)
                .Include(h => h.Vendors)
                .Where(h => string.IsNullOrEmpty(kodeProyek) || h.KodeProyek == kodeProyek);

            // Periode: start inclusive, end exclusive
            if (start.HasValue)
            {
                var s = start.Value.Date;
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) >= s);
            }
            if (end.HasValue)
            {
                var e = end.Value.Date; // end-exclusive
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) < e);
            }

            // Kategori (DisplayLookup dari RAB)
            if (!string.IsNullOrWhiteSpace(kategori))
            {
                q = q.Where(h => h.Rab != null && h.Rab.KategoriLookup != null
                                 && h.Rab.KategoriLookup.DisplayLookup == kategori);
            }

            // Status
            if (!string.IsNullOrWhiteSpace(status))
            {
                q = q.Where(h => (h.Status ?? "") == status);
            }
            else
            {
                q = q.Where(h => string.IsNullOrEmpty(h.Status)
                                 || (h.Approval == 0 && h.Status == "SMBT"));
            }

            // Project + hitung total detail (setelah diskon)
            var rows = await q.Select(h => new
            {
                id = h.Id,
                status = h.Status ?? "-",
                noPO = h.NoPO ?? "-",
                noRAB = h.Rab != null ? (h.Rab.NoRAB ?? "-") : "-",
                kategori = h.Rab != null && h.Rab.KategoriLookup != null ? (h.Rab.KategoriLookup.DisplayLookup ?? "-") : "-",
                tahap = h.Rab != null ? (h.Rab.Tahap == 0 ? "-" : h.Rab.Tahap.ToString()) : "-",
                tipe = h.Rab != null && h.Rab.TipeLookup != null ? (h.Rab.TipeLookup.DisplayLookup ?? "-") : "-",
                vendor = h.Vendors != null ? (h.Vendors.NameVendor ?? "-") : "-",

                // Σ((qty * harga) - diskon%)
                totalDetail = _context.TrPODtls
                    .Where(d => d.PODhrId == h.Id)
                    .Select(d =>
                        ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) -
                        (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) * (decimal)(d.Diskon ?? 0) / 100m)
                    )
                    .Sum(),

                ppn = h.PPN ?? 0,
                ongkir = h.Ongkir ?? 0m,

                // Kode user (akan di-resolve ke nama)
                userInput = h.DibuatOleh ?? "-",
                timeInput = h.DibuatTanggal,
                userEdit = h.DieditOleh ?? "-",
                timeEdit = h.DieditTanggal,
                timeSend = h.WaktuApproval ?? h.WaktuApproval2
            })
            .ToListAsync();

            // ==== Resolve nama karyawan dari kode (DibuatOleh & DieditOleh) ====
            var codeSet = rows
                .SelectMany(x => new[] { x.userInput, x.userEdit })
                .Where(c => !string.IsNullOrWhiteSpace(c) && c != "-")
                .Select(c => c!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var employees = codeSet.Count > 0
                ? await _employeeService.GetEmployeeNamesByCodesAsync(codeSet) // Dictionary<string, string>
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string ResolveName(string? code)
                => string.IsNullOrWhiteSpace(code) || code == "-"
                    ? "-"
                    : (employees.TryGetValue(code.Trim(), out var name) ? name : code);

            // Hitung nilai tagihan akhir + ganti kode user ke nama
            var data = rows.Select(x =>
            {
                var ppnAmt = Math.Round(x.totalDetail * (x.ppn / 100m), MidpointRounding.AwayFromZero);
                var grand = x.totalDetail + ppnAmt + x.ongkir;
                const string DateTimeFmt = "dd-MMM-yyyy HH:mm";
                const string DateFmt = "dd-MMM-yyyy";
                return new
                {
                    x.id,
                    x.status,
                    x.noPO,
                    x.noRAB,
                    x.kategori,
                    x.tahap,
                    x.tipe,
                    x.vendor,
                    nilaiTagihan = grand,
                    timeSend = x.timeSend.HasValue ? x.timeSend.Value.ToString(DateTimeFmt) : string.Empty,

                    // tampilkan nama karyawan hasil resolve
                    userInput = ResolveName(x.userInput),
                    timeInput = x.timeInput.HasValue ? x.timeInput.Value.ToString(DateTimeFmt) : string.Empty,
                    userEdit = ResolveName(x.userEdit),
                    timeEdit = x.timeEdit.HasValue ? x.timeInput.Value.ToString(DateTimeFmt) : string.Empty
                };
            }).ToList();

            return Json(new { data });
        }

        [HttpGet("approvaldetail/{id:guid}")]
        public async Task<IActionResult> ApprovalDetail(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid = dto.Rabhdrid;
            ViewBag.ppn = dto.ppn;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.ongkir = dto.ongkir;
            ViewBag.NowaVendor = dto.NowaVendor;
            ViewBag.NoPO = dto.NoPO;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            // Ambil data bank & akun dari DibuatOleh
            if (!string.IsNullOrEmpty(dto.dibuatOleh))
            {
                using (var conn = _context.Database.GetDbConnection())
                {
                    await conn.OpenAsync();
                    var sql = @"
                SELECT 
                    e.BankCode,
                    b.BankName,
                    e.AccountNumber,
                    e.AccountName
                FROM DA..HRD_Employee e
                LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
                    ON e.BankCode = b.BankCode
                WHERE e.EmployeeCode = @EmployeeCode";

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = sql;
                        var param = cmd.CreateParameter();
                        param.ParameterName = "@EmployeeCode";
                        param.Value = dto.dibuatOleh; // Ambil dari field DibuatOleh
                        cmd.Parameters.Add(param);

                        using (var reader = await cmd.ExecuteReaderAsync())
                        {
                            string GetValueOrDash(object val) => val == DBNull.Value ? "-" : val?.ToString();

                            if (await reader.ReadAsync())
                            {
                                ViewBag.BankCode = GetValueOrDash(reader["BankCode"]);
                                ViewBag.BankName = GetValueOrDash(reader["BankName"]);
                                ViewBag.AccountNumber = GetValueOrDash(reader["AccountNumber"]);
                                ViewBag.AccountName = GetValueOrDash(reader["AccountName"]);
                            }
                        }
                    }
                }
            }

            return View();
        }



        [HttpGet("GetPinModal")]
        public IActionResult GetPinModal(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(nameof(ValidatePin)),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var username = User.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            // 1) Validasi PIN
            bool isValidPin = await _employeeService.ValidatePinAsync(userId, req.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            // 2) Jika butuh keterangan & belum diisi → kembalikan PARTIAL HTML modal keterangan
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            // 3) Update domain
            var pr = await _context.TrPOHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });
            if (pr.Status != "SMBT")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            switch (req.NewStatus)
            {
                case "NAPPR":
                    pr.Approval = 1;
                    pr.Approval2 = 0;
                    pr.NamaApproval = userId;
                    pr.WaktuApproval = DateTime.Now; 
                    pr.Status = "NAPPR";
                    break;
                case "NEW":
                    pr.Approval = 2;
                    pr.NamaRevision = userId; 
                    pr.WaktuRevision = DateTime.Now;
                    pr.KeteranganRevision = req.Keterangan;
                    pr.Status = "NEW";
                    break;
                case "DECL":
                    pr.Approval = 3;
                    pr.NamaReject = userId;
                    pr.WaktuReject = DateTime.Now;
                    pr.KeteranganReject = req.Keterangan;
                    pr.Status = "DECL";
                    break;
                default:
                    return Json(new { success = false, message = "Status tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            // 4) Kembalikan JSON (biar JS yang redirect/toast)
            return Json(new { success = true, message = "Status berhasil diubah.", redirectUrl = Url.Action("Approval", "PurchaseOrder") });
        }

        #endregion

        #region Approval2

        [HttpGet("approval2")]
        public IActionResult Approval2()
        {
            return View();

        }
        [HttpGet("GetPOListapproval2")]
        public async Task<IActionResult> GetPOListApproval2(DateTime? start, DateTime? end, string? kategori, string? status)
        {
            // filter by proyek (jika multi-proyek)
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            var q = _context.TrPOHdrs
                .AsNoTracking()
                .Include(h => h.Rab).ThenInclude(r => r.TipeLookup)
                .Include(h => h.Rab).ThenInclude(r => r.KategoriLookup)
                .Include(h => h.Vendors)
                .Where(h => string.IsNullOrEmpty(kodeProyek) || h.KodeProyek == kodeProyek);

            // Periode: start inclusive, end exclusive
            if (start.HasValue)
            {
                var s = start.Value.Date;
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) >= s);
            }
            if (end.HasValue)
            {
                var e = end.Value.Date; // end-exclusive
                q = q.Where(h => (h.DibuatTanggal ?? DateTime.MinValue) < e);
            }

            // Kategori (DisplayLookup dari RAB)
            if (!string.IsNullOrWhiteSpace(kategori))
            {
                q = q.Where(h => h.Rab != null && h.Rab.KategoriLookup != null
                                 && h.Rab.KategoriLookup.DisplayLookup == kategori);
            }

            // Status
            if (!string.IsNullOrWhiteSpace(status))
            {
                q = q.Where(h => (h.Status ?? "") == status);
            }
            else
            {
                // Approval1 sudah, Approval2 belum, dan status NAPPR
                q = q.Where(h => (h.Approval == 1) && (h.Approval2 == 0) && (h.Status == "NAPPR"));
            }

            // Project + hitung total detail (setelah diskon)
            var rows = await q.Select(h => new
            {
                id = h.Id,
                status = h.Status ?? "-",
                noPO = h.NoPO ?? "-",
                noRAB = h.Rab != null ? (h.Rab.NoRAB ?? "-") : "-",
                kategori = h.Rab != null && h.Rab.KategoriLookup != null ? (h.Rab.KategoriLookup.DisplayLookup ?? "-") : "-",
                tahap = h.Rab != null ? (h.Rab.Tahap == 0 ? "-" : h.Rab.Tahap.ToString()) : "-",
                tipe = h.Rab != null && h.Rab.TipeLookup != null ? (h.Rab.TipeLookup.DisplayLookup ?? "-") : "-",
                vendor = h.Vendors != null ? (h.Vendors.NameVendor ?? "-") : "-",

                // Σ((qty * harga) - diskon%)
                totalDetail = _context.TrPODtls
                    .Where(d => d.PODhrId == h.Id)
                    .Select(d =>
                        ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) -
                        (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0)) * (decimal)(d.Diskon ?? 0) / 100m)
                    )
                    .Sum(),

                ppn = h.PPN ?? 0,
                ongkir = h.Ongkir ?? 0m,

                // Kode user (nanti di-resolve ke nama)
                userInput = h.DibuatOleh ?? "-",
                timeInput = h.DibuatTanggal,
                userEdit = h.DieditOleh ?? "-",
                timeEdit = h.DieditTanggal,
                timeSend = h.WaktuApproval ?? h.WaktuApproval2
            })
            .ToListAsync();

            // ==== Resolve nama karyawan dari kode (DibuatOleh & DieditOleh) ====
            var codeSet = rows
                .SelectMany(x => new[] { x.userInput, x.userEdit })
                .Where(c => !string.IsNullOrWhiteSpace(c) && c != "-")
                .Select(c => c!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var employees = codeSet.Count > 0
                ? await _employeeService.GetEmployeeNamesByCodesAsync(codeSet) // Dictionary<string, string>
                : new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            string ResolveName(string? code)
                => string.IsNullOrWhiteSpace(code) || code == "-"
                    ? "-"
                    : (employees.TryGetValue(code.Trim(), out var name) ? name : code);

            // Hitung nilai tagihan akhir + ganti kode user ke nama + format tanggal (dd-MMM-yyyy HH:mm)
            var culture = CultureInfo.InvariantCulture; // ganti ke new CultureInfo("id-ID") jika mau nama bulan lokal
            var data = rows.Select(x =>
            {
                var ppnAmt = Math.Round(x.totalDetail * (x.ppn / 100m), MidpointRounding.AwayFromZero);
                var grand = x.totalDetail + ppnAmt + x.ongkir;

                return new
                {
                    x.id,
                    x.status,
                    x.noPO,
                    x.noRAB,
                    x.kategori,
                    x.tahap,
                    x.tipe,
                    x.vendor,
                    nilaiTagihan = grand,

                    timeSend = x.timeSend?.ToString("dd-MMM-yyyy HH:mm") ?? "-",
                    userInput = ResolveName(x.userInput),
                    timeInput = x.timeInput?.ToString("dd-MMM-yyyy HH:mm" ) ?? "-",
                    userEdit = ResolveName(x.userEdit),
                    timeEdit = x.timeEdit?.ToString("dd-MMM-yyyy HH:mm") ?? "-"
                };
            }).ToList();

            return Json(new { data });
        }



        [HttpGet("approval2detail/{id:guid}")]
        public async Task<IActionResult> ApprovalDetail2(Guid id)
        {
            var dto = await GetPRDetailAsync(id);
            if (dto == null) return NotFound();

            ViewBag.kodeproyek = GetNamaProyek();
            ViewBag.Id = dto.Id;
            ViewBag.Rabid = dto.Rabhdrid;
            ViewBag.ppn = dto.ppn;
            ViewBag.Vendor = dto.Vendor;
            ViewBag.ongkir = dto.ongkir;
            ViewBag.NowaVendor = dto.NowaVendor;
            ViewBag.NoPO = dto.NoPO;
            ViewBag.NoRAB = dto.NoRAB;
            ViewBag.Tahap = dto.Tahap;
            ViewBag.TipeUnit = dto.TipeUnit;
            ViewBag.TipeLookup = dto.TipeLookup;
            ViewBag.KategoriLookup = dto.KategoriLookup;
            ViewBag.UraianPekerjaan = dto.UraianPekerjaan;

            // Ambil data bank & akun dari DibuatOleh
            if (!string.IsNullOrEmpty(dto.dibuatOleh))
            {
                using (var conn = _context.Database.GetDbConnection())
                {
                    await conn.OpenAsync();
                    var sql = @"
                SELECT 
                    e.BankCode,
                    b.BankName,
                    e.AccountNumber,
                    e.AccountName
                FROM DA..HRD_Employee e
                LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
                    ON e.BankCode = b.BankCode
                WHERE e.EmployeeCode = @EmployeeCode";

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = sql;
                        var param = cmd.CreateParameter();
                        param.ParameterName = "@EmployeeCode";
                        param.Value = dto.dibuatOleh; // Ambil dari field DibuatOleh
                        cmd.Parameters.Add(param);

                        using (var reader = await cmd.ExecuteReaderAsync())
                        {
                            string GetValueOrDash(object val) => val == DBNull.Value ? "-" : val?.ToString();

                            if (await reader.ReadAsync())
                            {
                                ViewBag.BankCode = GetValueOrDash(reader["BankCode"]);
                                ViewBag.BankName = GetValueOrDash(reader["BankName"]);
                                ViewBag.AccountNumber = GetValueOrDash(reader["AccountNumber"]);
                                ViewBag.AccountName = GetValueOrDash(reader["AccountName"]);
                            }
                        }
                    }
                }
            }

            return View();
        }


        [HttpGet("GetPinModal2")]
        public IActionResult GetPinModal2(string itemId, string newStatus)
        {
            var vm = new PinModalViewModel
            {
                ActionUrl = Url.Action(nameof(ValidatePin2)),
                ItemId = itemId,
                NewStatus = newStatus,
            };
            return ViewComponent("PinModal", vm);
        }

        [HttpPost("ValidatePin2")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ValidatePin2([FromForm] PinModalViewModel req)
        {
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            // 1) Validasi PIN
            bool isValidPin = await _employeeService.ValidatePinAsync(userId, req.PIN);
            if (!isValidPin)
                return Json(new { success = false, message = "PIN salah." });

            // 2) Keterangan wajib untuk NEW/DECL
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
                return PartialView("_ApprovalReasonModal", req);

            // 3) Update domain
            if (!Guid.TryParse(req.ItemId, out var poId))
                return Json(new { success = false, message = "ID tidak valid." });

            var pr = await _context.TrPOHdrs.FindAsync(poId);
            if (pr == null)
                return Json(new { success = false, message = "Data tidak ditemukan." });

            if (pr.Status != "NAPPR")
                return Json(new { success = false, message = "Status tidak bisa diubah." });

            switch (req.NewStatus)
            {
                case "APPR":
                    pr.Approval2 = 1;
                    pr.NamaApproval2 = userId;
                    pr.WaktuApproval2 = DateTime.Now;
                    pr.Status = "APPR";
                    break;
                case "NEW":
                    pr.Approval2 = 2;
                    pr.NamaRevision2 = userId;
                    pr.WaktuRevision2 = DateTime.Now;
                    pr.KeteranganRevision2 = req.Keterangan;
                    pr.Status = "NEW";
                    break;
                case "DECL":
                    pr.Approval2 = 3;
                    pr.NamaReject2 = userId;
                    pr.WaktuReject2 = DateTime.Now;
                    pr.KeteranganReject2 = req.Keterangan;
                    pr.Status = "DECL";
                    break;
                default:
                    return Json(new { success = false, message = "Status tidak dikenal." });
            }

            await _context.SaveChangesAsync();

            // 4) SP wrapper PO
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"EXEC [PRISMAPRPO].[dbo].[BPAY_SP_TransactionAddWrapper_PO] @HdrId = {poId}, @DateTransaction = {(DateTime?)null}"
            );

            // 5) Download PDF Preview → simpan ke folder target → catat ke PRISMAFIN
            try
            {
                var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                var unsigned = $"{poId}|{ts}";
                var sig = Sign(unsigned);

                var pdfUrl = Url.Action("PreviewPdf", "PurchaseOrder",
                    new { id = poId, ts, sig }, Request.Scheme);

                string safeNoPO = SanitizeFileName(pr.NoPO ?? "");
                string fileName = !string.IsNullOrWhiteSpace(safeNoPO) ? $"{safeNoPO}.pdf" : $"{poId:N}.pdf";

                string webRoot = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
                string targetRoot = _configuration["FileMirror:TargetRoot"] ?? Path.Combine(webRoot, "bpay_mirror");

                string destPath = Path.Combine(targetRoot, fileName);

                await DownloadDirectPdfAsync(_httpClientFactory, Request, new Uri(pdfUrl!), destPath);

                // === Ambil BpayNoTransaksi lewat SELECT baru ===
                string? noTransaction = await _context.TrPOHdrs
                    .AsNoTracking()
                    .Where(x => x.Id == poId)
                    .Select(x => x.BpayNotransaksi)   // pastikan nama kolom entity benar
                    .FirstOrDefaultAsync();

                string fileNameForSp = fileName;
                string? userMaker = pr.DibuatOleh;

                var prismaFinConn = _configuration.GetConnectionString("PrismaConnection");
                if (!string.IsNullOrWhiteSpace(noTransaction))
                {
                    using var conn = new SqlConnection(prismaFinConn);
                    await conn.OpenAsync();

                    using var cmd = new SqlCommand("[PRISMAFIN].[dbo].[BPAY_SP_TransactionFileUpdate]", conn)
                    {
                        CommandType = CommandType.StoredProcedure,
                        CommandTimeout = 60
                    };

                    cmd.Parameters.Add(new SqlParameter("@SeqNo", SqlDbType.BigInt) { Value = 0L });
                    cmd.Parameters.Add(new SqlParameter("@NoTransaction", SqlDbType.VarChar, 20) { Value = Fit(noTransaction, 20) });
                    cmd.Parameters.Add(new SqlParameter("@FileName", SqlDbType.VarChar, 200) { Value = Fit(fileNameForSp, 200) });
                    cmd.Parameters.Add(new SqlParameter("@User", SqlDbType.VarChar, 20) { Value = (object?)Fit(userMaker, 20) ?? DBNull.Value });
                    cmd.Parameters.Add(new SqlParameter("@Act", SqlDbType.VarChar, 10) { Value = "UPLOAD" });

                    await cmd.ExecuteNonQueryAsync();
                }
            }
            catch (Exception ex)
            {
                // log error pakai ILogger sebaiknya
                Console.WriteLine("Error SP PRISMAFIN: " + ex.Message);
            }

            return Json(new
            {
                success = true,
                message = "Status berhasil diubah.",
                redirectUrl = Url.Action("Approval2", "PurchaseOrder")
            });
        }

        /* ============ Helpers ============ */

        private static string SanitizeFileName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "UNKNOWN";
            foreach (var c in Path.GetInvalidFileNameChars())
                input = input.Replace(c, '_');
            return input.Trim();
        }

        private static string Fit(string? s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return s ?? "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen);
        }

        /// <summary>
        /// Download PDF dari URL (dengan dukungan auth cookie) dan simpan ke destPath.
        /// Mengharapkan Content-Type: application/pdf.
        /// </summary>
        private static async Task DownloadDirectPdfAsync(
            IHttpClientFactory httpClientFactory,
            HttpRequest currentRequest,
            Uri url,
            string destPath)
        {
            var client = httpClientFactory.CreateClient();

            using var reqMsg = new HttpRequestMessage(HttpMethod.Get, url);

            // Jika endpoint perlu auth cookie, bawa cookie dari request aktif
            if (currentRequest.Headers.TryGetValue("Cookie", out var cookie))
                reqMsg.Headers.Add("Cookie", (IEnumerable<string>)cookie);

            using var resp = await client.SendAsync(reqMsg, HttpCompletionOption.ResponseHeadersRead);
            resp.EnsureSuccessStatusCode();

            var media = resp.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
            if (media != "application/pdf")
                throw new InvalidOperationException($"PreviewPdf tidak mengembalikan PDF. Content-Type: {media}");

            await using var fs = System.IO.File.Create(destPath);
            await resp.Content.CopyToAsync(fs);
        }


        #endregion

        #region report
        [AllowAnonymous]
        [HttpGet("pdf/{id:guid}")]
        public async Task<IActionResult> Pdf(Guid id)
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            // ===== Ambil data utama =====
            var raw = await _context.TrPOHdrs
                .Include(x => x.Rab).ThenInclude(r => r.TipeLookup)
                .Include(x => x.Rab).ThenInclude(r => r.KategoriLookup)
                .Include(x => x.Vendors)
                .Include(x => x.Proyek)
                .FirstOrDefaultAsync(x => x.Id == id);

            if (raw == null)
                return NotFound("PO tidak ditemukan.");

            // ===== Uraian pekerjaan (distinct) =====
            var rabhdrId = raw.Rab?.Id;
            var uraianList = rabhdrId == null
                ? new List<string>()
                : await _context.RabDetails
                    .Where(rd => rd.Rabhdrid == rabhdrId && rd.Status && rd.UraianPekerjaan != null)
                    .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                    .Distinct()
                    .ToListAsync();

            // ===== Tahap =====
            var tahapStr = raw.Rab?.Tahap is int t && t != 0 ? t.ToString() : "-";

            // ===== Bank info =====
            var bankInfo = await GetEmployeeBankAsyncLocal(raw.DibuatOleh);

            // ===== Detail items =====
            var detailRows =
                from d in _context.TrPODtls.AsNoTracking()
                where d.PODhrId == id

                join rd in _context.RabDetails.AsNoTracking()
                    on d.Uraian_Material equals rd.Id
                where rd.tipe_material == "Bahan"

                join mi0 in _context.MSInfrastrukturs.AsNoTracking()
                    on rd.Uraian_material equals mi0.Id into mij
                from mi in mij.DefaultIfEmpty()

                join l0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.SatuanId, Kode = "ISTUAN" }
                    equals new { KodeLookup = l0.KodeLookup, Kode = l0.Kode } into lj
                from l in lj.DefaultIfEmpty()

                select new
                {
                    material = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    qty = d.Kuantitas ?? 0m,
                    hargaSatuan = d.HargaSatuanActual ?? 0m,
                    diskonPersen = (decimal)(d.Diskon ?? 0m),
                    hargaDiskon = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m)) * (decimal)(d.Diskon ?? 0m) / 100m,
                    total = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m))
                            - (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m)) * (decimal)(d.Diskon ?? 0m) / 100m)
                };

            var rows = await detailRows.ToListAsync();

            var items = rows.Select((r, i) => new PoItemVM
            {
                No = i + 1,
                Material = r.material,
                Satuan = r.satuan,
                Qty = r.qty,
                HargaSatuan = r.hargaSatuan,
                DiskonPersen = r.diskonPersen,
                HargaDiskon = r.hargaDiskon,
                Total = r.total
            }).ToList();

            // ===== Summary =====
            var jumlahBiaya = items.Sum(x => x.Total);
            var ppnPersen = raw.PPN ?? 0m;
            var biayaPPN = Math.Round(jumlahBiaya * ppnPersen / 100m, 0);
            var ongkir = raw.Ongkir ?? 0m;
            var subTotal = jumlahBiaya + biayaPPN + ongkir;

            // ===== Bangun VM PDF =====
            var vm = new PoPdfVM
            {
                NomorPO = raw.NoPO ?? "-",
                NamaProyek = raw.Proyek?.NamaProyek ?? "-",
                NomorRAB = raw.Rab?.NoRAB ?? "-",
                Tanggal = raw.DibuatTanggal ?? DateTime.Now,

                AccountNumber = bankInfo?.AccountNumber ?? "-",
                AccountName = bankInfo?.AccountName ?? "-",
                BankCode = bankInfo?.BankCode ?? "-",
                BankName = bankInfo?.BankName ?? "-",

                TipeRAB = raw.Rab?.TipeLookup?.DisplayLookup ?? "-",
                KategoriRab = raw.Rab?.KategoriLookup?.DisplayLookup ?? "-",
                Tahap = tahapStr,
                TipeUnit = raw.Rab?.TipeUnit ?? "-",
                UraianPekerjaan = string.Join(", ", uraianList),

                Items = items,
                PpnPersen = ppnPersen,
                JumlahBiaya = jumlahBiaya,
                BiayaPPN = biayaPPN,
                Ongkir = ongkir,
                SubTotal = subTotal,
                Terbilang = TerbilangLocal((long)subTotal) + " Rupiah",

                VendorPenerima = raw.Proyek?.NamaGudang ?? "-",
                AlamatPengirim = raw.Proyek.Alamat + " " + raw.Proyek.Kecamatan + " " + raw.Proyek.Kota + " " + raw.Proyek.Provinsi + " " + raw.Proyek.KodePos,
            };

            // ===== Path wwwroot + Logo =====
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var logoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png");
            byte[]? logoBytes = System.IO.File.Exists(logoPath)
                ? await System.IO.File.ReadAllBytesAsync(logoPath)
                : null;

            // ===== QR Code: URL Preview (controller PO) =====
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var unsigned = $"{id}|{ts}";
            var sig = Sign(unsigned);

            // arahkan ke Preview (POController)
            var previewUrl = Url.Action("Preview", "PurchaseOrder", new { id, ts, sig }, Request.Scheme);

            var qrData = new QRCoder.QRCodeGenerator().CreateQrCode(previewUrl, QRCoder.QRCodeGenerator.ECCLevel.Q);
            var qrPng = new QRCoder.PngByteQRCode(qrData).GetGraphic(5);

            // opsional: simpan QR
            var qrDir = Path.Combine(webRootPath, "Image", "qrs");
            Directory.CreateDirectory(qrDir);
            var qrPath = Path.Combine(qrDir, $"po-{id}.png");
            System.IO.File.WriteAllBytes(qrPath, qrPng);

            // ===== Render PDF =====
            var document = new PRPO.Web.Documents.PurchaseOrder.PoDocument(vm, logoBytes, qrPng);
            var pdf = document.GeneratePdf();

            return File(pdf, "application/pdf", $"PO_{vm.NomorPO}.pdf");

        }

       private string Sign(string input)
        {
            // ambil secret dari appsettings.json:  "App": { "PdfSignSecret": "..." }
            var secret = _configuration["App:PdfSignSecret"] ?? "CHANGE_ME_SECRET";
            using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
            var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(input));
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        // Query info bank karyawan berdasarkan EmployeeCode (DibuatOleh)
        private async Task<EmployeeBankInfo?> GetEmployeeBankAsyncLocal(string? employeeCode)
        {
            try
            {
                var cnnStr = _configuration.GetConnectionString("PrismaConnection");
                using var cnn = new SqlConnection(cnnStr);
                await cnn.OpenAsync();

                const string sql = @"
SELECT 
    e.BankCode,
    b.BankName,
    e.AccountNumber,
    e.AccountName
FROM DA..HRD_Employee e
LEFT JOIN ADVHRIS.dbo.HRD_MsBank b 
    ON e.BankCode = b.BankCode
WHERE e.EmployeeCode = @EmployeeCode";

                using var cmd = new SqlCommand(sql, cnn);
                cmd.Parameters.Add(new SqlParameter("@EmployeeCode", SqlDbType.VarChar) { Value = (object?)employeeCode ?? DBNull.Value });

                using var rd = await cmd.ExecuteReaderAsync();
                if (await rd.ReadAsync())
                {
                    return new EmployeeBankInfo
                    {
                        BankCode = rd["BankCode"] as string,
                        BankName = rd["BankName"] as string,
                        AccountNumber = rd["AccountNumber"] as string,
                        AccountName = rd["AccountName"] as string
                    };
                }
            }
            catch
            {
                // TODO: log jika perlu
            }
            return null;
        }

        // Konversi angka ke terbilang Bahasa Indonesia
        private string TerbilangLocal(long angka)
        {
            if (angka == 0) return "Nol";
            if (angka < 0) return "Minus " + TerbilangLocal(-angka);

            string[] satuan = { "", "Satu", "Dua", "Tiga", "Empat", "Lima", "Enam", "Tujuh", "Delapan", "Sembilan", "Sepuluh", "Sebelas" };

            string Inner(long n)
            {
                if (n < 12) return satuan[n];
                if (n < 20) return Inner(n - 10) + " Belas";
                if (n < 100) return Inner(n / 10) + " Puluh " + Inner(n % 10);
                if (n < 200) return "Seratus " + Inner(n - 100);
                if (n < 1000) return Inner(n / 100) + " Ratus " + Inner(n % 100);
                if (n < 2000) return "Seribu " + Inner(n - 1000);
                if (n < 1_000_000) return Inner(n / 1000) + " Ribu " + Inner(n % 1000);
                if (n < 1_000_000_000) return Inner(n / 1_000_000) + " Juta " + Inner(n % 1_000_000);
                if (n < 1_000_000_000_000) return Inner(n / 1_000_000_000) + " Miliar " + Inner(n % 1_000_000_000);
                return Inner(n / 1_000_000_000_000) + " Triliun " + Inner(n % 1_000_000_000_000);
            }

            return string.Join(" ", Inner(angka).Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }


        [AllowAnonymous]
        [HttpGet("Preview")]
        public IActionResult Preview(Guid id, long ts, string sig)
        {
            // 1) Validasi signature
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Content("<h2>QR tidak valid / URL tidak asli</h2>", "text/html");

            // 2) (opsional) expiry 24 jam
            var issued = DateTimeOffset.FromUnixTimeSeconds(ts);
            if (DateTimeOffset.UtcNow - issued > TimeSpan.FromHours(24))
                return Content("<h2>Link kedaluwarsa</h2>", "text/html");

            // 3) Tautkan ke endpoint PDF anonymous
            var pdfUrl = Url.Action(nameof(PreviewPdf), "PurchaseOrder", new { id, ts, sig }, Request.Scheme);

            var html = $@"<!doctype html>
<html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width,initial-scale=1'>
<title>Preview PO</title>
<style>
html,body,iframe {{ height:100%; width:100%; margin:0; padding:0; border:0 }}
.badge {{ position:fixed; top:10px; left:10px; background:#0ea5e9; color:#fff; padding:6px 10px; border-radius:6px;
         font:12px/1.2 sans-serif; z-index:2 }}
</style>
</head><body>
<div class='badge'>Dokumen valid • PRPO</div>
<iframe src=""{pdfUrl}#toolbar=1&navpanes=0&scrollbar=1"" allowfullscreen></iframe>
</body></html>";
            return Content(html, "text/html");
        }

        // ==== PREVIEW PDF (kirim PDF inline; anonymous) ====
        [AllowAnonymous]
        [HttpGet("PreviewPdf")]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> PreviewPdf(Guid id, long ts, string sig)
        {
            // 1) Validasi signature
            var unsigned = $"{id}|{ts}";
            var expected = Sign(unsigned);
            if (!string.Equals(expected, sig, StringComparison.OrdinalIgnoreCase))
                return Unauthorized("Signature tidak valid.");

            // 2) (opsional) expiry
            var issued = DateTimeOffset.FromUnixTimeSeconds(ts);
            if (DateTimeOffset.UtcNow - issued > TimeSpan.FromHours(24))
                return Unauthorized("Link kedaluwarsa.");

            // 3) Build PDF tanpa auth/claims
            var namaProyek = await ResolveNamaProyekFromPoAsync(id);
            var pdf = await BuildPoPdfAsync(id, namaProyek);

            // 4) Tampilkan inline
            var fileName = $"PO-{pdf.NomorPO}.pdf";
            Response.Headers["Content-Disposition"] = $"inline; filename={fileName}";
            return File(pdf.Bytes, "application/pdf");
        }

        // ================== Helper khusus PREVIEW ==================
        private sealed record BuiltPdf(string NomorPO, byte[] Bytes);

        // Nama proyek dari PO (untuk judul/VM bila perlu)
        private async Task<string?> ResolveNamaProyekFromPoAsync(Guid poId)
        {
            var name = await _context.TrPOHdrs
                .Include(h => h.Proyek)
                .Where(h => h.Id == poId)
                .Select(h => h.Proyek.NamaProyek)
                .FirstOrDefaultAsync();
            return string.IsNullOrWhiteSpace(name) ? "-" : name;
        }

        // Build PDF yang sama seperti action Pdf(), tapi jadi helper reusable
        private async Task<BuiltPdf> BuildPoPdfAsync(Guid id, string? namaProyekFromCaller)
        {
            QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

            // ===== Header =====
            var raw = await _context.TrPOHdrs
                .Include(x => x.Rab).ThenInclude(r => r.TipeLookup)
                .Include(x => x.Rab).ThenInclude(r => r.KategoriLookup)
                .Include(x => x.Vendors)
                .Include(x => x.Proyek)
                .FirstOrDefaultAsync(x => x.Id == id);
            if (raw == null) throw new InvalidOperationException("PO tidak ditemukan.");

            // Uraian pekerjaan
            var uraianList = raw.Rab?.Id == null
                ? new List<string>()
                : await _context.RabDetails
                    .Where(rd => rd.Rabhdrid == raw.Rab!.Id && rd.Status && rd.UraianPekerjaan != null)
                    .Select(rd => rd.UraianPekerjaan.NamaPekerjaan)
                    .Distinct()
                    .ToListAsync();

            // Tahap
            var tahapStr = raw.Rab?.Tahap is int t && t != 0 ? t.ToString() : "-";

            // Bank info
            var bankInfo = await GetEmployeeBankAsyncLocal(raw.DibuatOleh);

            // ===== Detail =====
            var detailRows =
                from d in _context.TrPODtls.AsNoTracking()
                where d.PODhrId == id

                join rd in _context.RabDetails.AsNoTracking()
                    on d.Uraian_Material equals rd.Id
                where rd.tipe_material == "Bahan"

                join mi0 in _context.MSInfrastrukturs.AsNoTracking()
                    on rd.Uraian_material equals mi0.Id into mij
                from mi in mij.DefaultIfEmpty()

                join l0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.SatuanId, Kode = "ISTUAN" }
                    equals new { KodeLookup = l0.KodeLookup, Kode = l0.Kode } into lj
                from l in lj.DefaultIfEmpty()

                select new
                {
                    material = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    qty = d.Kuantitas ?? 0m,
                    hargaSatuan = d.HargaSatuanActual ?? 0m,
                    diskonPersen = (decimal)(d.Diskon ?? 0m),
                    hargaDiskon = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m)) * (decimal)(d.Diskon ?? 0m) / 100m,
                    total = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m))
                            - (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0m)) * (decimal)(d.Diskon ?? 0m) / 100m)
                };

            var rows = await detailRows.ToListAsync();

            var items = rows.Select((r, i) => new PRPO.Web.Documents.PurchaseOrder.PoItemVM
            {
                No = i + 1,
                Material = r.material,
                Satuan = r.satuan,
                Qty = r.qty,
                HargaSatuan = r.hargaSatuan,
                DiskonPersen = r.diskonPersen,
                HargaDiskon = r.hargaDiskon,
                Total = r.total
            }).ToList();

            // Summary
            var jumlahBiaya = items.Sum(x => x.Total);
            var ppnPersen = raw.PPN ?? 0m;
            var biayaPPN = Math.Round(jumlahBiaya * ppnPersen / 100m, 0);
            var ongkir = raw.Ongkir ?? 0m;
            var subTotal = jumlahBiaya + biayaPPN + ongkir;

            // VM
            var vm = new PRPO.Web.Documents.PurchaseOrder.PoPdfVM
            {
                NomorPO = raw.NoPO ?? "-",
                NamaProyek = string.IsNullOrWhiteSpace(namaProyekFromCaller) ? (raw.Proyek?.NamaProyek ?? "-") : namaProyekFromCaller!,
                NomorRAB = raw.Rab?.NoRAB ?? "-",
                Tanggal = raw.DibuatTanggal ?? DateTime.Now,

                AccountNumber = bankInfo?.AccountNumber ?? "-",
                AccountName = bankInfo?.AccountName ?? "-",
                BankCode = bankInfo?.BankCode ?? "-",
                BankName = bankInfo?.BankName ?? "-",

                TipeRAB = raw.Rab?.TipeLookup?.DisplayLookup ?? "-",
                KategoriRab = raw.Rab?.KategoriLookup?.DisplayLookup ?? "-",
                Tahap = tahapStr,
                TipeUnit = raw.Rab?.TipeUnit ?? "-",
                UraianPekerjaan = string.Join(", ", uraianList),

                Items = items,
                PpnPersen = ppnPersen,
                JumlahBiaya = jumlahBiaya,
                BiayaPPN = biayaPPN,
                Ongkir = ongkir,
                SubTotal = subTotal,
                Terbilang = TerbilangLocal((long)subTotal) + " Rupiah",

                VendorPenerima = raw.Proyek?.NamaGudang ?? "-",
                AlamatPengirim = raw.Proyek.Alamat + " " + raw.Proyek.Kecamatan + " " + raw.Proyek.Kota + " " + raw.Proyek.Provinsi + " " + raw.Proyek.KodePos,
            };

            // wwwroot & logo
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var logoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png");
            byte[]? logoBytes = System.IO.File.Exists(logoPath) ? await System.IO.File.ReadAllBytesAsync(logoPath) : null;

            // QR URL (pakai endpoint Preview PO)
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var unsigned = $"{id}|{ts}";
            var sig = Sign(unsigned);
            var previewUrl = Url.Action("Preview", "purchaseOrder", new { id, ts, sig }, Request.Scheme);

            var qrData = new QRCoder.QRCodeGenerator().CreateQrCode(previewUrl, QRCoder.QRCodeGenerator.ECCLevel.Q);
            var qrPng = new QRCoder.PngByteQRCode(qrData).GetGraphic(5);

            // Render
            var doc = new PRPO.Web.Documents.PurchaseOrder.PoDocument(vm, logoBytes, qrPng);
            var bytes = doc.GeneratePdf();

            return new BuiltPdf(vm.NomorPO, bytes);
        }


        #endregion

            [HttpPost("send-message/{id:guid}")]
            [ValidateAntiForgeryToken]
            public async Task<IActionResult> SendMessage(Guid id, CancellationToken ct)
            {
                // Ambil header PO + vendor
                var po = await _context.TrPOHdrs
                    .AsNoTracking()
                    .Include(h => h.Vendors)
                    .FirstOrDefaultAsync(h => h.Id == id, ct);

                if (po == null)
                    return NotFound(new { ok = false, message = "PO tidak ditemukan." });

                if (po.Status != "APPR")
                    return BadRequest(new { ok = false, message = "Re Send PO hanya bisa dilakukan untuk PO yang sudah disetujui." });

                var noPo = po.NoPO ?? "(Tanpa Nomor)";
                var vendorPhoneRaw = po.Vendors?.NoTelp;
                var idClient = WaHelper.NormalizePhone(vendorPhoneRaw);

                if (string.IsNullOrWhiteSpace(idClient))
                    return BadRequest(new { ok = false, message = "Nomor telepon vendor belum diisi." });

                // Buat link preview/pdf → simpan hanya di Attachment

                var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
                var unsigned = $"{id}|{ts}";
                var sig = Sign(unsigned);

                // arahkan ke Preview (POController)
                var attachmentUrl = Url.Action("PreviewPdf", "PurchaseOrder", new { id, ts, sig }, Request.Scheme);
                // Body pesan tanpa attachment
                var body = WaHelper.BuildPoMessage(noPo);

                var msg = new TrxSendMessage
                {
                    NIK = noPo,
                    IdClient = idClient,
                    Pesan = body,   
                    TimeInput = DateTime.Now,
                    bSend = 0,
                    Mentions = null,
                    Attachment = attachmentUrl 
                };

                _context.Add(msg);
                await _context.SaveChangesAsync(ct);

                return Json(new { ok = true, message = "Pesan antrian WA berhasil dibuat.", id = msg.Id });
            }




    }
}
