using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PRPO.Infrastructure.Data;
using PRPO.Helpers;
using PRPO.Core.Entities;
using Newtonsoft.Json;
using System.Security.Claims;
using System.Data;
using PRPO.Services;
using PRPO.Core.Entities.ViewModel;
using System.ComponentModel.DataAnnotations;

namespace PRPO.Controllers
{
    [Route("purchaseOrder")]
    public class PurchaseOrderController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly IEmployeeService _employeeService;
        private readonly DocumentNumberHelper _documentNumberHelper;



        public PurchaseOrderController(AppDbContext context, IConfiguration configuration, IEmployeeService employeeService, DocumentNumberHelper documentNumberHelper)
        {
            _context = context;
            _configuration = configuration;
            _employeeService = employeeService;
            _documentNumberHelper = documentNumberHelper;
        }

        private string GetKodeProyek()
        {
            return User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;
        }
        private string GetNamaProyek()
        {
            return User.Claims.FirstOrDefault(c => c.Type == "NamaProyek")?.Value;
        }
        private string getUser()
        {
            return User.FindFirstValue(ClaimTypes.NameIdentifier);

        }

        public IActionResult Index()
        {
            return View();
        }

        [HttpGet("GetDatarabBiayaOperasional")]
        public async Task<IActionResult> getdatarab()
        {
            var kodeProyek = User.Claims.FirstOrDefault(c => c.Type == "KodeProyek")?.Value;

            // 1. Combine queries for RAB data, totals, and job descriptions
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

            // 2. Get all employee info in one go
            var employeeCodes = rabData.Select(r => r.DibuatOleh).Where(c => !string.IsNullOrEmpty(c)).Distinct().ToList();
            var employeeData = new Dictionary<string, EmployeeViewModel>();

            if (employeeCodes.Any())
            {
                var employees = await _employeeService.GetEmployeeNamesByCodesAsync(employeeCodes);
                foreach (var emp in employees)
                {
                    // This is a simplification. The service should be updated to return the view model.
                    // For now, we assume the dictionary holds the name.
                    var empDetails = await _employeeService.GetEmployeeByCodeAsync(emp.Key);
                    if (empDetails != null)
                    {
                        employeeData[emp.Key] = empDetails;
                    }
                }
            }


            // 3. Map to final result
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
            var data = await _context.MSVendors.Where(x => x.IsActive == true).ToListAsync();
            return Json(data);
        }

        [HttpPost("Create")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([FromForm] POCreateVM vm)
        {
            // Validasi awal by DataAnnotations
            if (!ModelState.IsValid)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Periksa kembali input Anda.");
                return RedirectToAction("Index");
            }

            // Validasi GUID yang dikirim dari hidden field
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
                var kodeDivisi = GetKodeProyek(); // sesuai kode kamu
                var noPO = await _documentNumberHelper.GenerateAndUpdateDocumentNumberAsync(
                     "PO",
                    tanggal: DateTime.Now,
                    kodeDivisi: kodeDivisi
                );

                var model = new TrPOHdr
                {
                    Id = Guid.NewGuid(),
                    KodeProyek = kodeDivisi,
                    NoPO = noPO,
                    DibuatOleh = getUser(),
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
            catch (DbUpdateException)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Terjadi kesalahan database saat menyimpan data.");
                return RedirectToAction("Index");
            }
            catch (Exception)
            {
                NotificationHelper.SetNotification(TempData, "error", "Gagal!", "Terjadi kesalahan tak terduga.");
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


        [HttpGet("AddDetail/{id}")]
        public async Task<IActionResult> AddDetail(Guid id)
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

            return View();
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
                ppn = raw.PPN + "%",
                ongkir = raw.Ongkir,
                Vendor =  raw.Vendors.NameVendor,
                NoPO = raw.NoPO,
                NowaVendor = raw.Vendors.NoTelp,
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
        }

    }
}
