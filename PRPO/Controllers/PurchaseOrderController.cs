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

        public PurchaseOrderController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper, IHostEnvironment env)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
            _documentNumberHelper = documentNumberHelper;
            _env = env;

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
                timeSend = h.WaktuApproval ?? h.WaktuApproval2
            })
            .ToListAsync();

            // Hitung nilai tagihan akhir: totalDetail + PPN + ongkir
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
                    timeSend = x.timeSend,
                    userInput = x.userInput,
                    timeInput = x.timeInput,
                    userEdit = x.userEdit,
                    timeEdit = x.timeEdit
                };
            });

            return Json(new { data });
        }

        // SEND: ubah status ke SMBT (hanya jika masih NEW)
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
            ViewBag.ongkir = dto.ongkir;
            ViewBag.NowaVendor = dto.NowaVendor;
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

        // Picker Material
        [HttpGet("GetMaterialListRABBA/{id}")]
        public async Task<IActionResult> GetMaterialListRABBA(Guid id)
        {
            var rows = await (
                from rd in _context.RabDetails
                where rd.Rabhdrid == id
                      && rd.Uraian_material != null
                      && rd.Jenis == "PO"
                // ⬇️ UBAH: akumulasi kuantitas dari TrPODtls (bukan trPRDtls)
                let totalPO = _context.TrPODtls
                    .Where(po => po.Uraian_Material == rd.Id)
                    .Sum(po => (decimal?)po.Kuantitas) ?? 0m

                // sisa = volume RAB - total di PO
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
            // Cek header PO & status
            var hdr = await _context.TrPOHdrs
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == d);

            if (hdr == null)
                return NotFound("PO tidak ditemukan.");

            if (!string.Equals(hdr.Status, "NEW", StringComparison.OrdinalIgnoreCase))
                return BadRequest($"Tidak bisa menambah detail. Status saat ini '{hdr.Status ?? "-"}'.");

            // Validasi basic
            if (model.Uraian_Material == null ||
                (model.Kuantitas ?? 0) <= 0 ||
                (model.HargaSatuanActual ?? 0) <= 0)
                return BadRequest("Data tidak valid.");

            // Guard duplikasi (opsional: sesuaikan field bisnis)
            bool exists = await _context.TrPODtls
                .AsNoTracking()
                .AnyAsync(x => x.PODhrId == d && x.Uraian_Material == model.Uraian_Material);
            if (exists)
                return BadRequest("Material yang sama sudah ada pada PO ini.");

            // Set relasi & defaults
            model.Id = Guid.NewGuid();
            model.PODhrId = d;
            model.Diskon ??= 0;

            _context.TrPODtls.Add(model);
            await _context.SaveChangesAsync();

            return Json(new { ok = true, id = model.Id });
        }


        // DataTable detail
        [HttpGet("GetPODetails/{id:guid}")]
        public async Task<IActionResult> GetPODetails(Guid id)
        {
            var q =
                from d in _context.TrPODtls.AsNoTracking()
                where d.PODhrId == id

                // join ke RAB detail & filter Bahan
                join rd in _context.RabDetails.AsNoTracking()
                    on d.Uraian_Material equals rd.Id
                where rd.tipe_material == "Bahan"

                // join RAB header (NoRAB)
                join rh0 in _context.Rabs.AsNoTracking()
                    on rd.Rabhdrid equals rh0.Id into rhj
                from rh in rhj.DefaultIfEmpty()

                    // join master material Bahan
                join mi0 in _context.MSInfrastrukturs.AsNoTracking()
                    on rd.Uraian_material equals mi0.Id into mij
                from mi in mij.DefaultIfEmpty()

                    // join satuan (lookup kode "ISTUAN")
                join l0 in _context.LookupDetails.AsNoTracking()
                    on new { KodeLookup = mi.SatuanId, Kode = "ISTUAN" }
                    equals new { l0.KodeLookup, l0.Kode } into lj
                from l in lj.DefaultIfEmpty()

                select new
                {
                    aksi = "",
                    noRAB = rh != null ? rh.NoRAB : "",
                    uraianPekerjaan = rd.UraianPekerjaan != null
                        ? rd.UraianPekerjaan.NamaPekerjaan : "",
                    uraianMaterial = mi != null ? mi.NamaBarang : "",
                    satuan = l != null ? l.DisplayLookup : "",
                    kuantitas = d.Kuantitas,
                    kuantitasTTB = 0,
                    selisih = 0,
                    hargaSatuan = d.HargaSatuanActual,
                    diskon = d.Diskon,
                    hargaDiskon = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0))
                                  * (decimal)(d.Diskon ?? 0) / 100m,
                    total = ((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0))
                            - (((d.HargaSatuanActual ?? 0m) * (d.Kuantitas ?? 0))
                               * (decimal)(d.Diskon ?? 0) / 100m)
                };

            var list = await q.ToListAsync();
            return Json(new { data = list });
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
                .Where(h => string.IsNullOrEmpty(kodeProyek) || h.KodeProyek == kodeProyek && h.Approval == 0 && h.Status == "SMBT");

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
                timeSend = h.WaktuApproval ?? h.WaktuApproval2
            })
            .ToListAsync();

            // Hitung nilai tagihan akhir: totalDetail + PPN + ongkir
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
                    timeSend = x.timeSend,
                    userInput = x.userInput,
                    timeInput = x.timeInput,
                    userEdit = x.userEdit,
                    timeEdit = x.timeEdit
                };
            });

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
            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
            NotificationHelper.SetNotification(TempData, "error", "error!", "PIN salah");


            // 2) Jika butuh keterangan & belum diisi → kembalikan PARTIAL HTML modal keterangan
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            // 3) Update domain
            var pr = await _context.TrPOHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });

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
            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return RedirectToAction("Approval", "PurchaseOrder");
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
                .Where(h => string.IsNullOrEmpty(kodeProyek) || h.KodeProyek == kodeProyek && h.Approval == 1 && h.Approval2 == 0 && h.Status == "NAPPR");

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
                timeSend = h.WaktuApproval ?? h.WaktuApproval2
            })
            .ToListAsync();

            // Hitung nilai tagihan akhir: totalDetail + PPN + ongkir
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
                    timeSend = x.timeSend,
                    userInput = x.userInput,
                    timeInput = x.timeInput,
                    userEdit = x.userEdit,
                    timeEdit = x.timeEdit
                };
            });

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
            var username = User.FindFirstValue(ClaimTypes.Name);
            if (string.IsNullOrEmpty(userId))
                return Json(new { success = false, message = "User tidak dikenali." });

            // 1) Validasi PIN
            if (!await _employeeService.ValidatePinAsync(userId, req.PIN ?? ""))
                NotificationHelper.SetNotification(TempData, "error", "error!", "PIN salah");


            // 2) Jika butuh keterangan & belum diisi → kembalikan PARTIAL HTML modal keterangan
            var needReason = req.NewStatus == "NEW" || req.NewStatus == "DECL";
            if (needReason && string.IsNullOrWhiteSpace(req.Keterangan))
            {
                return PartialView("_ApprovalReasonModal", req);
            }

            // 3) Update domain
            var pr = await _context.TrPOHdrs.FindAsync(Guid.Parse(req.ItemId));
            if (pr == null) return Json(new { success = false, message = "Data tidak ditemukan." });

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

            // 4) Kembalikan JSON (biar JS yang redirect/toast)
            NotificationHelper.SetNotification(TempData, "success", "Berhasil!", "Status berhasil diubah.");
            return RedirectToAction("Approval", "PurchaseOrder");
        }
        #endregion

        #region report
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

            // ===== Summary =====
            var jumlahBiaya = items.Sum(x => x.Total);
            var ppnPersen = raw.PPN ?? 0m;
            var biayaPPN = Math.Round(jumlahBiaya * ppnPersen / 100m, 0);
            var ongkir = raw.Ongkir ?? 0m;
            var subTotal = jumlahBiaya + biayaPPN + ongkir;

            // ===== Bangun VM PDF =====
            var vm = new PRPO.Web.Documents.PurchaseOrder.PoPdfVM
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

                VendorPenerima = "Logistik Bintaro Park",
                AlamatPengirim = raw.Vendors?.Alamat ?? "-"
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

            // ===== Helper lokal =====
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

                VendorPenerima = "Logistik Bintaro Park",
                AlamatPengirim = raw.Vendors?.Alamat ?? "-"
            };

            // wwwroot & logo
            var webRootPath = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot");
            var logoPath = Path.Combine(webRootPath, "Image", "Logo-Prisma.png");
            byte[]? logoBytes = System.IO.File.Exists(logoPath) ? await System.IO.File.ReadAllBytesAsync(logoPath) : null;

            // QR URL (pakai endpoint Preview PO)
            var ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            var unsigned = $"{id}|{ts}";
            var sig = Sign(unsigned);
            var previewUrl = Url.Action("Preview", "PO", new { id, ts, sig }, Request.Scheme);

            var qrData = new QRCoder.QRCodeGenerator().CreateQrCode(previewUrl, QRCoder.QRCodeGenerator.ECCLevel.Q);
            var qrPng = new QRCoder.PngByteQRCode(qrData).GetGraphic(5);

            // Render
            var doc = new PRPO.Web.Documents.PurchaseOrder.PoDocument(vm, logoBytes, qrPng);
            var bytes = doc.GeneratePdf();

            return new BuiltPdf(vm.NomorPO, bytes);
        }


        #endregion



    }
}
